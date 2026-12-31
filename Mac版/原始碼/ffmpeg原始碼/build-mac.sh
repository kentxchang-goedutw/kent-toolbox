#!/bin/bash
# 在 Mac（Apple 晶片）上編譯「剛好全能工具箱」使用的 ffmpeg（單一執行檔，只依賴系統程式庫）。
# 需要：Xcode Command Line Tools，以及 meson、ninja、pkgconf（brew install meson pkgconf）。
set -euo pipefail
# 在暫存資料夾編譯：路徑只有英文，也不會把使用者的資料夾名稱寫進 ffmpeg。
cd "$(dirname "$0")"; ROOT="$PWD"; W="${TMPDIR:-/tmp}"; W="${W%/}/toolbox-ffmpeg"; P="$W/pre"; J=$(sysctl -n hw.ncpu)
export MACOSX_DEPLOYMENT_TARGET=14.0
rm -rf "$W"; mkdir -p "$P/lib/pkgconfig" "$P/include" "$ROOT/out/mac"; cd "$W"
for f in "$ROOT"/src/*.tar.*; do tar xf "$f"; done
export PKG_CONFIG_LIBDIR="$P/lib/pkgconfig" CFLAGS="-O2 -I$P/include" LDFLAGS="-L$P/lib"
run(){ local n=$1; shift; ( "$@" ) > "$W/$n.log" 2>&1 || { echo "失敗：$n"; tail -30 "$W/$n.log"; exit 1; }; echo "完成 $n"; }
auto(){ cd $1-*; shift; sed -i '' 's/-force_cpusubtype_ALL//g' configure; ./configure --prefix="$P" --enable-static --disable-shared "$@"; make -j$J && make install; }
x264(){ cd x264-*; AS="tools/gas-preprocessor.pl -arch aarch64 -- clang" ./configure --host=aarch64-apple-darwin --prefix="$P" --enable-static --enable-pic --disable-cli --disable-opencl; make -j$J && make install; }
vpx(){ cd libvpx-*; ./configure --target=arm64-darwin23-gcc --prefix="$P" --enable-static --disable-shared --enable-pic --disable-examples --disable-tools --disable-docs --disable-unit-tests; make -j$J && make install; }
dav1d(){ cd dav1d-*; env -u CFLAGS -u LDFLAGS meson setup b --prefix="$P" --libdir=lib --default-library=static --buildtype=release -Denable_tools=false -Denable_tests=false; ninja -C b install; }
ff(){ cd ffmpeg-*; ./configure --prefix="$W/ff" --pkg-config=pkg-config --pkg-config-flags=--static --enable-gpl --enable-version3 --disable-autodetect --enable-zlib --enable-libx264 --enable-libdav1d --enable-libmp3lame --enable-libopus --enable-libvorbis --enable-libvpx --disable-doc --disable-debug --disable-network --disable-ffplay --disable-ffprobe --disable-avdevice --extra-cflags="-I$P/include" --extra-ldflags="-L$P/lib"; make -j$J && make install; }
run lame auto lame --disable-frontend; run ogg auto libogg; run vorbis auto libvorbis --disable-oggtest; run opus auto opus --disable-doc --disable-extra-programs; run x264 x264; run dav1d dav1d; run vpx vpx; run ffmpeg ff
cp ff/bin/ffmpeg "$ROOT/out/mac/"; strip -x "$ROOT/out/mac/ffmpeg"
otool -L "$ROOT/out/mac/ffmpeg" | tail -n +2 | grep -vE '/usr/lib/|/System/' && { echo "用到系統以外的程式庫"; exit 1; }
ls -l "$ROOT/out/mac"
cd "$ROOT"; rm -rf "$W"
