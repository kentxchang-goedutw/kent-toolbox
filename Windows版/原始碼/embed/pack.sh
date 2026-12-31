#!/bin/bash
# 產生 native.tar.br。先用 ../../../ffmpeg原始碼/build.sh 編好 ffmpeg.exe，
# 再從 NuGet 套件 Whisper.net.Runtime 1.9.1（runtimes/win-x64）和 VC++ 可轉散發套件取出 DLL，放進同一個資料夾。
# 用法：pack.sh 檔案所在的資料夾
set -e; out="$(cd "$(dirname "$0")" && pwd)/native.tar.br"; cd "${1:?請指定資料夾}"
tar cf - --owner=0 --group=0 ffmpeg.exe whisper.dll ggml-whisper.dll ggml-base-whisper.dll ggml-cpu-whisper.dll msvcp140.dll msvcp140_1.dll vcruntime140.dll vcruntime140_1.dll vcomp140.dll | brotli -q 11 --lgwin=24 -f -o "$out"
