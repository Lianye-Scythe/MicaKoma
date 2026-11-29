# <img src="docs/images/readme-portrait-cropped.png" width="42" height="40" alt=""> MicaKoma

[繁體中文](README.md) · [English](README.en.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md)

Windows 11 x64 用のローカル漫画ビューアーです。漫画をまとめたフォルダーを本棚に追加し、表紙をクリックして読み始められます。次回は前回の巻とページから再開できます。

**[Windows x64 ポータブル版をダウンロード](https://github.com/Lianye-Scythe/MicaKoma/releases/latest)** · [詳しい使い方（繁体字中国語）](SPEC.md) · [問題を報告](https://github.com/Lianye-Scythe/MicaKoma/issues/new/choose)

![サンプル作品の表紙と読書履歴が並ぶ本棚](docs/images/library.png)

## はじめに

1. 最新リリースの Assets から、名前に **win-x64** が付いた ZIP をダウンロードします。すべて展開して **MicaKoma.exe** を起動します。.NET ランタイムは同梱されています。
2. **フォルダーを追加** をクリックし、作品をまとめている親フォルダーを選びます。本棚の表紙をクリックすると作品が開きます。
3. **Esc** で本棚に戻ります。フォルダー名の右にある **−** を押すと本棚から外せます。元のファイルと読書履歴は保持されます。

## フォルダー構成の例

~~~text
漫画/
├── 海辺の手紙/
│   ├── cover.jpg
│   ├── 第2話/   （001.jpg、002.jpg…）
│   └── 第10話/  （001.png、002.png…）
├── 月面駅/
│   ├── 表紙.jpg
│   ├── 第1巻.pdf
│   └── 画像版/
└── 短編集.cbz
~~~

画像の章は第2話、第10話のように番号順に続けて読めます。表紙の右上にあるフォルダーボタンで巻を選べます。PDF と画像版のサブフォルダーが混在する作品では、初回に巻を選びます。読書位置は巻ごとに保存されます。

JPEG、PNG、WebP、BMP、パスワードなしの PDF に対応しています。単一ファイルでパスワードのない ZIP／CBZ、RAR／CBR、7z はそのまま本棚に並べられます。ファイルを追加・移動した後は **再スキャン** を押してください。

## 読書中の操作

初期設定は縦スクロールで、1ページの高さをウィンドウに合わせます。上部のツールバーから単ページや右開きの見開きに切り替えられます。**Ctrl＋ホイール** で拡大・縮小、**F11** で全画面表示を切り替えます。下部ではホイールの移動量を自動または1ページあたり1～12目盛りに設定できます。「高さに合わせる」で6目盛りに設定すると、ページの先頭から6目盛りで次のページの先頭に揃います。

## 言語とアップデート

初期設定ではシステムの表示言語を使用し、未対応の言語では英語で表示します。本棚の左下にある **このアプリについて → Language / 言語** で言語を選ぶと、次回起動時に反映されます。ここで作者、バージョン、同梱ライセンスの確認と更新チェックができます。起動時の自動確認は初期状態ではオフで、有効にすると1日1回まで確認します。

索引、表紙のキャッシュ、読書履歴は `%LOCALAPPDATA%\MicaKoma` に保存されます。

## ソースから実行する

Windows x64 に [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) をインストールし、リポジトリのルートで以下のコマンドを実行します。1行目で起動し、2行目でポータブル版を作成できます。

~~~powershell
dotnet run --project src/MicaKoma/MicaKoma.csproj -c Release
dotnet publish src/MicaKoma/MicaKoma.csproj -c Release -p:PublishProfile=Portable -o dist/MicaKoma-portable
~~~

## ライセンス

MicaKoma は [MIT ライセンス](LICENSE) で公開されています。同梱する各コンポーネントのライセンスは[サードパーティーの表記](third-party/README.md)をご覧ください。
