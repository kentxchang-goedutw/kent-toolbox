#!/bin/bash
# 在 Mac（Apple 晶片）上打包「剛好全能工具箱.app」。需要 .NET 10 SDK 和 Xcode Command Line Tools。
# 第一次會先編譯 ffmpeg（需要的工具見 ffmpeg原始碼/build-mac.sh），之後沿用 ffmpeg原始碼/out。
set -euo pipefail
cd "$(dirname "$0")"
NAME="剛好全能工具箱"; OUT=dist; SIGN="${SIGN:--}"
rm -rf "$OUT"; mkdir -p "$OUT/app.iconset"
for s in 16 32 128 256 512; do
  sips -z $s $s assets/icon.png --out "$OUT/app.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) assets/icon.png --out "$OUT/app.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$OUT/app.iconset" -o "$OUT/app.icns"
[ -x "ffmpeg原始碼/out/mac/ffmpeg" ] || bash ffmpeg原始碼/build-mac.sh
app="$OUT/$NAME.app"; bin="$app/Contents/MacOS"; res="$app/Contents/Resources"
# 打包成單一執行檔：dll 若散在 Contents/MacOS，簽章會記在檔案的附加屬性，壓成 zip 就遺失，使用者會看到「已損毀」
dotnet publish ToolBox.csproj -c Release -r osx-arm64 -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -o "$OUT/bin" --nologo -v q
mkdir -p "$bin" "$res"
# 語音辨識元件只留 Mac（Apple 晶片）的
find "$OUT/bin/runtimes" -mindepth 1 -maxdepth 1 ! -name macos-arm64 -exec rm -rf {} +
rm -f "$OUT"/bin/onnxruntime*.dll   # Windows 用的，Mac 用 libonnxruntime.dylib
rm -f "$OUT/bin/ggml-metal.metal"        # 已經內建在 libggml-metal-whisper.dylib；放在 MacOS 資料夾會讓簽章失效
cp -R "$OUT/bin/." "$bin/"
cp "ffmpeg原始碼/out/mac/ffmpeg" "$bin/"
swiftc -O -target arm64-apple-macos14 ocr.swift -o "$bin/ocr"
cp Info.plist "$app/Contents/"; cp "$OUT/app.icns" "$res/"
chmod +x "$bin/ToolBox" "$bin/ffmpeg" "$bin/ocr"
find "$bin" -type f \( -name '*.dylib' -o -name ffmpeg -o -name ocr \) -exec codesign --force --sign "$SIGN" {} \;
codesign --force --deep --sign "$SIGN" "$app"
zip="$OUT/${NAME}_Mac_Apple晶片.zip"
ditto -c -k --norsrc --keepParent "$app" "$zip"
# 驗證解壓縮之後的簽章，才是使用者拿到的樣子
mkdir "$OUT/check"; ditto -x -k "$zip" "$OUT/check"; codesign --verify --strict --deep "$OUT/check/$NAME.app"; rm -rf "$OUT/check"; echo "解壓縮後簽章正確"
ls -lh "$OUT"/*.zip
