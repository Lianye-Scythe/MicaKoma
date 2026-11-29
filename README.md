# <img src="docs/images/readme-portrait-cropped.png" width="42" height="40" alt=""> MicaKoma

[繁體中文](README.md) · [English](README.en.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md)

Windows 11 x64 的本機漫畫閱讀器。把存放漫畫的上層資料夾加入書庫，點封面就能從上次的位置繼續讀。圖片、分冊與 PDF 可以留在原來的目錄裡。

**[下載 Windows x64 可攜版](https://github.com/Lianye-Scythe/MicaKoma/releases/latest)** · [使用手冊](SPEC.md) · [回報問題](https://github.com/Lianye-Scythe/MicaKoma/issues/new/choose)

![MicaKoma 書架，展示自製封面的範例作品與閱讀進度](docs/images/library.png)

## 開始閱讀

1. 在 Releases 的 **Assets** 下載名稱含有「win-x64」的 ZIP，完整解壓縮，開啟 **MicaKoma.exe**。可攜版將 .NET 與閱讀元件封裝在同一個 EXE。首次啟動會解開必要的原生元件。
2. 點 **新增資料夾**，選取作品的上層目錄，例如「全部漫畫」。MicaKoma 會替每部作品建立封面卡片。
3. 點封面開始閱讀。預設為直向瀑布流、整頁高度。移到畫面下緣，將滾輪選單設為 **6 格／頁**，從頁首滾六格就會對齊下一頁。也可以選自動或固定 1～12 格。
4. 按 **Esc** 返回書架。下次點同一張封面會回到上次讀的頁碼。

側欄每個資料夾右側的 **−** 可將該位置從書庫移除。硬碟上的漫畫與閱讀進度會保留，重新加入同一路徑即可續讀。

## 你的資料夾可以長這樣

~~~text
全部漫畫/
├── 海岸來信/
│   ├── cover.jpg
│   ├── 第 2 話/   （001.jpg、002.jpg…）
│   └── 第 10 話/  （001.png、002.png…）
├── 月面車站/
│   ├── 封面.jpg
│   └── 第一冊.pdf
└── 短篇集.pdf
~~~

點「海岸來信」可以按自然排序跨章節連讀；點卡片右上角的資料夾圖示可以單獨選冊。同一部作品若同時有 PDF 和裝著圖片的子資料夾，第一次點封面會先選冊，之後直接續讀上次選的冊。支援 JPEG、PNG、WebP、BMP 和免密碼 PDF。ZIP／CBZ、RAR／CBR 和 7z 也能直接當作品：把壓縮檔放入書庫根目錄，重新掃描後點封面即可閱讀。

## 閱讀操作

| 想做的事 | 操作 |
| --- | --- |
| 連續閱讀、單頁閱讀、雙頁右翻 | 在上方工具列切換模式 |
| 整格滾輪精準對頁 | 設定每頁格數；一般滾輪立即移到下一等分點，細微輸入按回報量移動 |
| 調整倍率 | Ctrl＋滾輪以游標為中心縮放，或使用下方滑桿 |
| 進入全螢幕／回書架 | F11／Esc |
| 更新書庫 | 新增或移動檔案後按書架的重新掃描 |

索引、封面快取與進度存在本機的 <code>%LOCALAPPDATA%\MicaKoma</code>。漫畫檔案留在原處。更完整的封面辨識規則、快捷鍵與效能說明見[使用手冊](SPEC.md)。

## 從原始碼執行

準備 Windows x64 與 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，在專案根目錄執行：

~~~powershell
dotnet run --project src/MicaKoma/MicaKoma.csproj -c Release
~~~

建置自含版：

~~~powershell
dotnet publish src/MicaKoma/MicaKoma.csproj -c Release -p:PublishProfile=Portable -o dist/MicaKoma-portable
~~~

## 關於與更新

介面預設跟隨系統語言。要切換，請在書架左下角「關於與更新」的 **Language / 語言** 選擇語言，下次啟動時生效。這裡也可查看版本、作者、GitHub 專案與離線授權文件。按「立即檢查更新」查詢最新正式版，也可開啟「啟動時檢查更新」。啟動檢查預設關閉，開啟後每天最多自動查詢一次，找到新版時會在側欄提示。

## 授權

MicaKoma 採用 [MIT](LICENSE)。隨程式散布的元件各自適用其原授權，詳見[第三方授權](third-party/README.md)。
