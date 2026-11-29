# <img src="docs/images/readme-portrait-cropped.png" width="42" height="40" alt=""> MicaKoma

[繁體中文](README.md) · [English](README.en.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md)

A local manga reader for Windows 11 x64. Add the folder where you keep your comics, then click a cover to read. MicaKoma remembers your volume and page.

**[Download for Windows x64](https://github.com/Lianye-Scythe/MicaKoma/releases/latest)** · [Detailed guide (Traditional Chinese)](SPEC.md) · [Report an issue](https://github.com/Lianye-Scythe/MicaKoma/issues/new/choose)

![Library with sample covers and reading progress](docs/images/library.png)

## Get started

1. Download the ZIP marked **win-x64** from the latest release. Extract it and run **MicaKoma.exe**. The portable edition includes the .NET runtime.
2. Choose **Add folder** and select the parent folder containing your comics. Click a cover to start reading.
3. Press **Esc** to return to the library. Click the same cover to resume. The **−** next to a library folder removes it from the shelf and keeps its files and progress.

## Organize your library

~~~text
Comics/
├── Letters from the Coast/
│   ├── cover.jpg
│   ├── Chapter 2/   (001.jpg, 002.jpg…)
│   └── Chapter 10/  (001.png, 002.png…)
├── Moon Station/
│   ├── cover.jpg
│   ├── Volume 1.pdf
│   └── Image edition/
└── Short Stories.cbz
~~~

Image chapters play in natural order. Click the folder button on a cover to browse volumes. For a PDF alongside an image edition, choose a volume on first open. Each volume has its own bookmark.

Supported formats include JPEG, PNG, WebP, BMP and password-free PDF. Single-file ZIP/CBZ, RAR/CBR and 7z comics can be read directly. After adding or moving files, choose **Rescan**.

## Reading controls

The reader opens in continuous vertical mode, fitted to page height. Use the top toolbar for single-page or right-to-left two-page mode. **Ctrl + wheel** zooms and **F11** toggles full screen. In the bottom toolbar, choose automatic scrolling distance or 1–12 wheel steps per page. At page height, six full notches from the page top align with the next page when set to **6 / page**.

## Language and updates

The app follows your system language by default and uses English for other languages. In **About & updates → Language**, choose 繁體中文, English, 简体中文 or 日本語. Restart the app to apply. This panel also shows the author, version, offline licenses and update controls. Startup update checks are off by default. When enabled, they run at most once a day.

The index, thumbnails and reading progress are stored in `%LOCALAPPDATA%\MicaKoma`.

## Build from source

On Windows x64, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from the repository root to launch or publish the app.

~~~powershell
dotnet run --project src/MicaKoma/MicaKoma.csproj -c Release
dotnet publish src/MicaKoma/MicaKoma.csproj -c Release -p:PublishProfile=Portable -o dist/MicaKoma-portable
~~~

## License

MicaKoma uses the [MIT license](LICENSE). Bundled dependencies are listed in the [third-party notices](third-party/README.md).
