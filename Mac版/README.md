# 剛好全能工具箱（Mac 版）

給 Apple 晶片（M1 以後）的 Mac 使用，建議 macOS 15 以後。

> Mac 下載版目前是 **1.5.0**（71 個工具），還沒有「簡易試卷製圖工具」、「心智圖工具」、「期末評語助手」和「yt-dlp 圖形化程式」。1.8.0 的 Mac 版之後提供。

![剛好全能工具箱 Mac 版首頁](介面預覽.png)

Mac 版的操作差異見[使用說明_Mac版](使用說明_Mac版.md)，各工具的步驟見上一層的[使用說明](../使用說明.md)。

## 第一次開啟

1. 下載 [kent-toolbox-mac-apple-silicon.zip](https://github.com/kentxchang-goedutw/kent-toolbox/releases/download/v1.5.0/kent-toolbox-mac-apple-silicon.zip) 並解壓縮，把「剛好全能工具箱」拖到「應用程式」。
2. 點兩下開啟。出現「無法打開」時，到「系統設定 → 隱私權與安全性」，在下方按「仍要打開」。這是因為程式沒有向 Apple 公證。
3. 第一次錄音時，系統會詢問麥克風權限，請按「允許」。

## 和 Windows 版不同的地方

- 文字辨識、朗讀和 HEIC 照片使用 macOS 內建功能，可用的語音依系統安裝的聲音而定。
- 快速鍵用 ⌘ 代替 Ctrl。
- 錄音使用系統目前選的麥克風。
- 學期筆記本、試卷製圖和心智圖工具有安裝 Chrome 或 Edge 時開成獨立視窗，否則用預設瀏覽器。
- 不支援 Intel 晶片的 Mac（去背和找臉元件沒有 Intel 版）。

## 自己打包

原始碼已更新到 1.8.0，下載檔還沒有重新打包。

原始碼在 `原始碼/`，是完整獨立的一份，不需要 Windows 版的檔案。需要 .NET 10 SDK、Xcode Command Line Tools，以及 `brew install meson pkgconf`。

```bash
cd 原始碼
bash build.sh    # 成品在 dist/
```

第一次會先編譯 ffmpeg，需要幾分鐘。專案放在雲端硬碟時，請先複製到本機再打包。

自動測試：解壓縮 `測試素材.zip`、`影音測試素材.zip` 之後執行

```bash
dist/剛好全能工具箱.app/Contents/MacOS/ToolBox --selftest 素材資料夾 輸出資料夾
```

Windows 版改功能時，Mac 版要另外改。

授權和使用的元件見[授權資訊](授權資訊.md)。Made by 阿剛老師。
