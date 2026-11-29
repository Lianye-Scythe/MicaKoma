# <img src="docs/images/readme-portrait-cropped.png" width="42" height="40" alt=""> MicaKoma

[繁體中文](README.md) · [English](README.en.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md)

适用于 Windows 11 x64 的本地漫画阅读器。把存放漫画的上级文件夹添加到书库，点击封面即可阅读。下次打开时，会回到上次阅读的卷和页码。

**[下载 Windows x64 便携版](https://github.com/Lianye-Scythe/MicaKoma/releases/latest)** · [详细使用手册（繁体中文）](SPEC.md) · [反馈问题](https://github.com/Lianye-Scythe/MicaKoma/issues/new/choose)

![书架中的示例封面和阅读进度](docs/images/library.png)

## 开始阅读

1. 在最新版本的 Assets 中下载名称含 **win-x64** 的 ZIP，完整解压后运行 **MicaKoma.exe**。便携版已包含 .NET 运行时。
2. 点击 **添加文件夹**，选择存放多部漫画的上级文件夹。点击书架封面开始阅读。
3. 按 **Esc** 返回书架，再次点击封面即可续读。点击文件夹右侧的 **−** 可将其从书库移除，原始文件和阅读进度都会保留。

## 文件夹示例

~~~text
全部漫画/
├── 海岸来信/
│   ├── cover.jpg
│   ├── 第 2 话/   （001.jpg、002.jpg…）
│   └── 第 10 话/  （001.png、002.png…）
├── 月面车站/
│   ├── 封面.jpg
│   ├── 第一册.pdf
│   └── 图片版/
└── 短篇集.cbz
~~~

图片章节按自然顺序连读。点击封面右上角的文件夹按钮可以选册。如果作品里既有 PDF 又有图片子文件夹，首次打开会先选册，各册分别保存进度。

支持 JPEG、PNG、WebP、BMP 和无密码 PDF，也可以直接阅读单文件、无密码的 ZIP／CBZ、RAR／CBR 和 7z。添加或移动文件后，点击 **重新扫描**。

## 阅读操作

默认使用连续滚动并适合整页高度。顶部工具栏可切换单页或双页右翻。用 **Ctrl＋滚轮** 缩放，**F11** 切换全屏。底部工具栏可选择自动或每页 1～12 格；适合高度时设为 **6 格／页**，从页首滚动六格即可对齐下一页。

## 语言与更新

界面默认跟随系统；遇到未支持的语言时使用英文。在书架左下角的 **关于与更新 → Language / 语言** 中选择语言，重启后生效。这里也可以查看作者、版本、离线许可证并手动检查更新。启动检查默认关闭，启用后每天最多自动检查一次。

索引、封面缓存与阅读进度保存在 `%LOCALAPPDATA%\MicaKoma`。

## 从源代码运行

在 Windows x64 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，在仓库根目录执行以下命令运行或生成便携版。

~~~powershell
dotnet run --project src/MicaKoma/MicaKoma.csproj -c Release
dotnet publish src/MicaKoma/MicaKoma.csproj -c Release -p:PublishProfile=Portable -o dist/MicaKoma-portable
~~~

## 许可证

MicaKoma 使用 [MIT 许可证](LICENSE)。随附组件的许可证见[第三方声明](third-party/README.md)。
