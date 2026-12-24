# Photo PDF Print

**图片版 PDF 虚拟打印机（Windows）** —— 任何程序打印时选择 `Photo PDF Print`，打印内容会先被逐页渲染成高清图片，再自动合成一份"纯图片版 PDF"保存。输出的 PDF 每页都是一整张 JPEG 图片，不包含字体、矢量对象或可选中文字。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)
![license](https://img.shields.io/badge/license-MIT-green)

![设置界面](docs/screenshot-settings.png)

## 功能特性

- **像普通打印机一样使用**：在 Word、Excel、浏览器、记事本等任意程序里打印，打印机选 `Photo PDF Print` 即可，没有保存对话框，无需手动设置输出文件名。
- **先成图、再成 PDF**：调用 Windows 自带的 PDF 渲染器按设定 DPI 光栅化，每页嵌入一张 JPEG（`DCTDecode`），PDF 中不含 `/Font`，文字无法被选中或复制。
- **自动命名与通知**：读取打印任务的文档标题（PDF `/Title`）作为文件名前缀，保存到 `文档\Photo PDF Print` 并弹出气泡通知。
- **图形化设置界面**：随时调整分辨率（96–600 DPI）、JPEG 质量（30–100）和输出文件夹，点"保存并应用"后**下一个打印任务立即生效**，无需重启。
- **托盘常驻、开机自启**：关闭设置窗口后程序留在系统托盘；即使打印时程序没在运行（或电脑刚重启），打印数据也会留在端口文件里，下次启动自动补做转换。
- **纸张尺寸保真**：A4 打印出来仍是 A4，横向/纵向、不同纸张大小都与原打印任务一致（页面尺寸取自实际渲染像素与 DPI，并做了渲染器缩放校准）。
- **纯本地处理**：不联网、不上传任何内容。

## 工作原理

```mermaid
flowchart LR
    A["任意程序打印<br/>(Word / Excel / 浏览器 ...)"] --> B["虚拟打印机<br/>Photo PDF Print"]
    B -->|"Microsoft Print To PDF 驱动<br/>写入本地端口文件"| C["incoming\job.pdf"]
    C -->|"后台程序移走文件<br/>腾出端口给下一个任务"| D["Windows.Data.Pdf<br/>逐页渲染 (默认 200 DPI)"]
    D --> E["JPEG 编码<br/>DCTDecode"]
    E --> F["纯图片版 PDF"]
    F --> G["文档\Photo PDF Print"]
```

1. 打印机 `Photo PDF Print` 使用 Windows 自带的 **Microsoft Print To PDF** 驱动，其"本地端口"指向固定文件 `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf`，所以打印时会安静地把矢量 PDF 写进该文件而不弹保存框。
2. 托盘程序 `PhotoPdfPrint.exe` 实时监视该文件：打印完成后（Spooler 释放文件句柄）立即把 `job.pdf` 重命名移入 `work` 目录，并交给后台转换线程；新任务会重新生成 `job.pdf`，连续打印多个任务也不会互相覆盖。
3. 转换线程读取 PDF 的 `/Title`，用 `Windows.Data.Pdf` 按设置 DPI 渲染每一页，`System.Drawing` 编码为 JPEG，再由内置的 PDF 写入器生成只包含页面图片的新 PDF。
4. 成品以 `标题_日期_时间.pdf` 保存到输出文件夹，托盘弹出"已保存图片版 PDF"通知；设置窗口里的"最近保存"同步更新。

## 系统要求

- Windows 10 / 11（64 位）
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)（若未安装，运行时会提示）
- 系统自带 `Microsoft Print To PDF` 驱动（Windows 10/11 默认可用）

## 安装

1. 打开本仓库的 **Releases** 页面，下载最新的 `PhotoPdfPrint-<版本>-win-x64.zip`（或下载源码后按下方"构建"自行打包）。
2. 解压后双击 `install.cmd`，在 UAC 提示中点"是"。
3. 安装脚本会：添加打印机 `Photo PDF Print`（驱动 `Microsoft Print To PDF`）、创建本地端口、复制托盘程序到 `%LOCALAPPDATA%\Programs\PhotoPdfPrint\`、写入开机启动项、创建开始菜单快捷方式 **Photo PDF Print Settings**。
4. 首次安装完成后设置窗口会自动打开，托盘出现 `Photo PDF Print` 图标（Windows 11 新图标可能默认收在任务栏右下角 `^` 溢出区）。

> 安装包同时包含 `PhotoPdfPrintSetup.exe`（带 `requireAdministrator` 清单的 UAC 引导程序）、`install.ps1`、`uninstall.ps1` 及对应 `.cmd` 入口，方便审查与重复安装。

## 使用

1. 任意程序按 `Ctrl+P`，打印机选择 **Photo PDF Print**，点击打印。
2. 打印任务立刻结束，不会弹出保存框；数秒内托盘气泡提示"已保存图片版 PDF"。
3. 成品位于 `文档\Photo PDF Print`（可通过设置修改），文件名形如 `文档标题_20261224_183000.pdf`。
4. **双击托盘图标**或右键 → **设置…** 打开设置界面；右键菜单还提供"打开输出文件夹 / 打开日志文件夹 / 关于 / 退出"。

### 设置窗口

| 参数 | 范围 | 默认值 | 说明 |
| --- | --- | --- | --- |
| 分辨率（DPI） | 96–600 | 200 | 决定每页图片的像素尺寸（200 DPI 时 A4 约 1654×2339 像素）；越高越清晰、文件越大 |
| JPEG 质量 | 30–100 | 88 | 页面图片的压缩质量，建议 85–92 |
| 输出文件夹 | 文件夹路径 | `文档\Photo PDF Print` | 显示"文档\Photo PDF Print"或留空表示使用默认位置；点"浏览…"选择其他文件夹即改为自定义路径 |

- **保存并应用**：写入 `config.json` 并立即替换内存中的配置，**下一个打印任务**（包括已进入队列但尚未开始转换的任务）使用新参数；不接受相对路径，无法创建的文件夹会在窗口底部给出红色错误提示。
- **恢复默认**：把三项参数填回默认值（需再点"保存并应用"）。
- **打开输出文件夹 / 查看日志**：快捷入口。
- 底部状态卡实时显示打印机是否已安装以及最近一次保存的文件信息。

也可以直接编辑 `%LOCALAPPDATA%\PhotoPdfPrint\config.json`（修改后需退出并重新启动托盘程序）：

```json
{
  "Dpi": 200,
  "JpegQuality": 88,
  "OutputDir": ""
}
```

### 命令行参数

| 参数 | 作用 |
| --- | --- |
| `PhotoPdfPrint.exe` | 仅启动托盘程序（若已有实例在运行则静默退出） |
| `PhotoPdfPrint.exe --settings` | 启动并打开设置窗口；若已有实例运行，则通知它把设置窗口带到前台 |
| `PhotoPdfPrint.exe --first-run` | 同上，并额外弹出"已就绪"气泡（安装脚本使用） |

## 文件位置

| 内容 | 路径 |
| --- | --- |
| 打印机 | `Photo PDF Print` |
| 托盘程序 | `%LOCALAPPDATA%\Programs\PhotoPdfPrint\PhotoPdfPrint.exe` |
| 输出文件夹 | `文档\Photo PDF Print`（可自定义） |
| 端口缓冲文件 | `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf` |
| 待转换队列 | `%LOCALAPPDATA%\PhotoPdfPrint\work\` |
| 配置 | `%LOCALAPPDATA%\PhotoPdfPrint\config.json` |
| 日志 | `%LOCALAPPDATA%\PhotoPdfPrint\logs\app.log` |

## 项目结构

```
.
├─ .github/workflows/build.yml        # CI：构建、上传产物，打 v* 标签时自动发布 Release
├─ docs/screenshot-settings.png       # 设置界面截图
├─ installer/
│  ├─ install.cmd / uninstall.cmd     # 双击入口（解压后使用）
│  └─ install.ps1 / uninstall.ps1     # 实际安装/卸载脚本（以管理员身份执行）
├─ scripts/build.ps1                  # 本地/CI 一键打包脚本，输出 dist\ 与 zip
├─ src/PhotoPdfPrint/                 # 托盘小程序（C# / .NET 8 WinForms）
│  ├─ Program.cs                      # 入口、单实例、--settings 转发
│  ├─ TrayApplicationContext.cs       # 托盘图标、菜单、消息气泡、设置窗口调度
│  ├─ SettingsForm.cs                 # 设置界面（自绘高 DPI 缩放）
│  ├─ IntakeService.cs                # 监视并收割端口文件
│  ├─ ConversionQueue.cs              # 串行转换队列
│  ├─ ImagePdfConverter.cs            # PDF -> 逐页图片 -> 新 PDF
│  ├─ PdfImageWriter.cs               # 极简图片型 PDF 写入器（DCTDecode）
│  ├─ PdfTitleReader.cs               # 读取 PDF /Title 作为输出文件名
│  ├─ AppConfig.cs / AppPaths.cs / Logger.cs / PrinterHelper.cs / TrayIconFactory.cs
│  └─ PhotoPdfPrint.csproj / app.manifest
├─ src/PhotoPdfPrint.Setup/           # UAC 引导程序（requireAdministrator，运行 install/uninstall.ps1）
├─ LICENSE
└─ README.md
```

## 构建

需要 [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0) 与 Windows 环境：

```powershell
# 生成 dist\PhotoPdfPrint-<版本>-win-x64.zip 以及可直接使用的 dist\ 目录
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Version 1.1.0
```

脚本会分别发布托盘程序（单文件、框架依赖）与 UAC 引导程序，然后组装 `dist\app\PhotoPdfPrint.exe`、`dist\PhotoPdfPrintSetup.exe`、安装脚本、`README.md` 和 zip 包。`dist\`、`bin\`、`obj\` 均已加入 `.gitignore`。

### 持续集成

`.github/workflows/build.yml` 在推送到 `main`、Pull Request 以及 `v*` 标签时运行：自动执行 `scripts/build.ps1` 并上传 zip 产物；推送形如 `v1.1.0` 的标签时会自动创建 GitHub Release 并附带安装包。

## 卸载

双击安装包内的 `uninstall.cmd`（或管理员 PowerShell 运行 `installer\uninstall.ps1`）：删除打印机 `Photo PDF Print`、本地端口、开机启动项、开始菜单快捷方式、托盘程序及 `%LOCALAPPDATA%\PhotoPdfPrint` 数据目录。**不会删除** `文档\Photo PDF Print` 中已经生成的 PDF；想保留配置/日志可加 `-KeepData`。

## 常见问题

- **打印后没有反应？** 查看托盘图标是否存在（Win11 可能在 `^` 溢出区），或打开 `%LOCALAPPDATA%\PhotoPdfPrint\logs\app.log` 查看日志；确认"设置"窗口里打印机状态为"已安装"。
- **打印任务会卡住吗？** 不会。Spooler 把 PDF 写进端口文件后任务即结束，重命名与转换都在后台异步进行；连续打印多个任务会依次排队转换。
- **打印时托盘程序没运行怎么办？** 端口文件里的打印数据会保留，程序下次启动（开机自启或手动运行）时自动补做转换；不过两次打印之间程序都没运行的话，后一次会覆盖前一次，建议保持托盘程序常驻。
- **为什么多页文档转换需要一点时间？** A4 约 0.2–0.4 秒/页（200 DPI，取决于 CPU）；100 页文档约半分钟，期间会排队处理后续任务。
- **字体、超链接、书签为什么都没了？** 这是图片版 PDF 的预期行为——整页就是一张位图，不再有文字层、链接和书签；换来的是版式绝对固定、文字不可复制。
- **支持横向纸张 / 非 A4 纸张吗？** 支持。页面尺寸完全跟随打印任务的纸张设置，例如横向 A4 输出为 842×595 pt、2339×1654 像素。
- **支持哪些程序？** 任何走 Windows 打印系统的程序（Word、Excel、PowerPoint、记事本、浏览器、图片查看器等）都可以，凡是能打印到 `Microsoft Print to PDF` 的程序都能用。
- **为什么设置界面的缩放看起来和普通窗口不同？** 窗口按系统 DPI 手动整体缩放（96 DPI 逻辑坐标 × 缩放比例），在 125%–200% 显示缩放下保持同样的布局比例。

## 许可

[MIT](LICENSE)
