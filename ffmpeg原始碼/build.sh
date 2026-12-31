#!/bin/bash
# 編譯「剛好全能工具箱」使用的 ffmpeg.exe（在 Ubuntu 上交叉編譯 Windows 64 位元版）。
# 需要：apt install mingw-w64 nasm meson ninja-build pkg-config make
# 用法：把各原始碼壓縮檔放在 src/，執行 ./build.sh win（linux 是開發測試用）。結果在 out/<系統>/。
set -euo pipefail
cd "$(dirname "$0")"; ROOT="$PWD"; T=${1:-win}; W="$ROOT/work/$T"; P="$W/pre"; J=$(nproc)
rm -rf "$W"; mkdir -p "$P/lib/pkgconfig" "$P/include" "$ROOT/out/$T"; cd "$W"
for f in "$ROOT"/src/*.tar.*; do tar xf "$f"; done
if [ $T = win ]; then H=x86_64-w64-mingw32; X=$H-; HO=--host=$H; else H=x86_64-linux-gnu; X=; HO=; fi
export PKG_CONFIG_LIBDIR="$P/lib/pkgconfig" CFLAGS="-O2 -I$P/include" LDFLAGS="-L$P/lib"
run(){ local n=$1; shift; ( "$@" ) > "$W/$n.log" 2>&1 || { echo "失敗：$n"; tail -30 "$W/$n.log"; exit 1; }; echo "完成 $n"; }
zlib(){ cd zlib-*; CROSS_PREFIX= CC=${X}gcc AR=${X}ar RANLIB=${X}ranlib CHOST=$H ./configure --static --prefix="$P"; make -j$J libz.a; cp libz.a "$P/lib"; cp zlib.h zconf.h "$P/include"; sed "s|@prefix@|$P|;s|@exec_prefix@|$P|;s|@libdir@|$P/lib|;s|@sharedlibdir@|$P/lib|;s|@includedir@|$P/include|;s|@VERSION@|1.3.1|" zlib.pc.in > "$P/lib/pkgconfig/zlib.pc"; }
auto(){ cd $1-*; shift; ./configure $HO --prefix="$P" --enable-static --disable-shared "$@"; make -j$J; make install; }
x264(){ cd x264-*; if [ $T = win ]; then C="--host=$H --cross-prefix=$X"; else C=; fi; ./configure $C --prefix="$P" --enable-static --enable-pic --disable-cli --disable-opencl; make -j$J; make install; }
vpx(){ cd libvpx-*; if [ $T = win ]; then export CROSS=$X; TG=x86_64-win64-gcc; else TG=x86_64-linux-gcc; fi; ./configure --target=$TG --prefix="$P" --enable-static --disable-shared --enable-pic --disable-examples --disable-tools --disable-docs --disable-unit-tests --as=nasm; make -j$J; make install; }
dav1d(){ cd dav1d-*; C=; if [ $T = win ]; then printf "[binaries]\nc='${X}gcc'\nar='${X}ar'\nstrip='${X}strip'\nwindres='${X}windres'\n[properties]\nneeds_exe_wrapper=true\n[host_machine]\nsystem='windows'\ncpu_family='x86_64'\ncpu='x86_64'\nendian='little'\n" > cross.txt; C="--cross-file cross.txt"; fi; env -u CFLAGS -u LDFLAGS meson setup b $C --prefix="$P" --libdir=lib --default-library=static --buildtype=release -Denable_tools=false -Denable_tests=false; ninja -C b install; }
ff(){ cd ffmpeg-*; if [ $T = win ]; then C="--cross-prefix=$X --arch=x86_64 --target-os=mingw32 --enable-w32threads"; E="-static"; else C=; E=; fi
 ./configure $C --prefix="$W/ff" --pkg-config=pkg-config --pkg-config-flags=--static --enable-gpl --enable-version3 --disable-autodetect --enable-zlib --enable-libx264 --enable-libdav1d --enable-libmp3lame --enable-libopus --enable-libvorbis --enable-libvpx --disable-doc --disable-debug --disable-network --disable-ffplay --disable-ffprobe --disable-avdevice --extra-cflags="-I$P/include" --extra-ldflags="-L$P/lib $E" --extra-libs="-lm"
 make -j$J; make install; }
run zlib zlib; run lame auto lame --disable-frontend; run ogg auto libogg; run vorbis auto libvorbis --disable-oggtest; run opus auto opus --disable-doc --disable-extra-programs CFLAGS="-O2 -D_FORTIFY_SOURCE=0"; run x264 x264; run dav1d dav1d; run vpx vpx; run ffmpeg ff
E=; [ $T = win ] && E=.exe; cp ff/bin/ffmpeg$E "$ROOT/out/$T/"; ${X}strip "$ROOT/out/$T/ffmpeg$E"; ls -l "$ROOT/out/$T"
