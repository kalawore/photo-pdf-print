# Photo PDF Print

**图片版 PDF 虚拟打印机（Windows）** —— 在任意程序里打印时选择 `Photo PDF Print`，内容会先被逐页渲染成高清图片，再自动合成一份"纯图片版 PDF"保存。**默认保存在被打印文件所在的文件夹**；程序**不常驻后台**，打印完成时由系统按需拉起一次性转换进程，转完即退。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)
![UI](https://img.shields.io/badge/UI-WinUI%20style%20%2F%20Mica-2F6BFF)
![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4)
![license](https://img.shields.io/badge/license-MIT-green)

| 主界面（Win11 Mica 云母背景） | 安装完成界面 |
| --- | --- |
| <img src="docs/screenshot-main.png" width="400"/> | <img src="docs/screenshot-installer.png" width="400"/> |

## 功能特性

- **WinUI 风格界面**：Windows 11 同款 Fluent 设计 —— Mica 云母背景、圆角窗口与卡片、Segoe Fluent Icons 图标、Segoe UI Variable 字体、Windows 设置页式的"设置卡片"布局，跟随系统浅色/深色主题并采用系统强调色，支持高 DPI。
- **输出位置默认跟随源文件**：根据打印任务标题识别被打印的文件名，先在"最近使用"里找、再到桌面 / 文档 / 下载等常用位置查找同名文件，找到就把图片版 PDF 生成在**源文件旁边的同一个文件夹**；找不到（未保存的新文档、同名文件不唯一等）时回退到 `文档\Photo PDF Print`。也可以在界面里改成任意**固定文件夹**。
- **默认不挂在后台**：没有托盘图标、不开机自启、没有常驻进程。打印完成后由 Windows 计划任务（事件触发器）按需启动 `PhotoPdfPrint.exe --process`，转换完成弹出气泡提示后自动退出（全程几秒钟）。
- **点击 exe 即安装**：单个安装程序即可完成全部安装（内嵌压缩后的主程序，约 7.8 MB），自动添加打印机与端口、注册打印触发任务、创建开始菜单快捷方式与卸载入口，结束页可一键启动。再次运行即修复/重装，并自动清理旧版本残留。
- **开始菜单应有尽有**：安装后在开始菜单创建 **Photo PDF Print**（打开程序）与 **卸载 Photo PDF Print**（卸载程序）两个快捷方式，同时在"设置 → 应用"中登记卸载项。
- **质量可调、立即生效**：分辨率 96–600 DPI（默认 200）、JPEG 质量 30–100（默认 88）；点击"保存并应用"后下一个打印任务立即使用新参数。
- **纸张保真**：A4 打印出来仍是 A4，横向/纵向、其他纸张尺寸与原打印任务一致（按实际渲染像素与 DPI 计算页面尺寸，并做了渲染器像素比例校准）。
- **可靠的任务收取**：端口文件采用"完成即移走"的收割方式，连续打印多个任务会排队处理、互不覆盖；程序未运行时遗留的任务会在下次触发时自动补转。
- **纯本地处理**：不联网、不上传任何内容。

## 工作原理

```mermaid
flowchart LR
    A["任意程序打印<br/>Word / Excel / 浏览器 ..."] --> B["虚拟打印机<br/>Photo PDF Print<br/>(Microsoft Print To PDF 驱动)"]
    B -->|"本地端口写入固定文件"| C["incoming\job.pdf"]
    D["打印事件 307<br/>PrintService/Operational 日志"] -->|"计划任务按需拉起"| E["PhotoPdfPrint.exe --process<br/>(无界面, 转完自动退出)"]
    C --> E
    E --> F{"输出位置"}
    F -->|"默认 · 找到源文件"| G["源文件所在文件夹"]
    F -->|"默认 · 未找到源文件 / 固定文件夹"| H["文档\Photo PDF Print / 自定义文件夹"]
    E --> I["逐页渲染 → JPEG → 纯图片 PDF"]
```

1. 打印机 `Photo PDF Print` 使用 Windows 自带的 **Microsoft Print To PDF** 驱动，其"本地端口"指向固定文件 `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf`，打印时会安静地把矢量 PDF 写进该文件而不弹保存框。
2. 打印完成时，Windows 打印服务会在 `Microsoft-Windows-PrintService/Operational` 日志写入 **Event ID 307**（"文档已打印"）。安装程序预先注册了带**事件触发器**的计划任务 `PhotoPdfPrint Process`：事件一到，系统立刻以当前用户身份启动 `PhotoPdfPrint.exe --process`（实测触发延迟约 0.3 秒）。
3. 一次性进程把 `job.pdf` 重命名移入 `work` 目录（腾出端口文件给下一个任务），读取 PDF 的 `/Title` 得到文档标题；若本次触发的不是本打印机的任务（文件不存在），进程立即退出，开销可忽略。
4. 输出位置：固定文件夹 → 直接用；否则按标题定位源文件所在目录（见下），找不到则回退 `文档\Photo PDF Print`。随后用 `Windows.Data.Pdf` 按设置 DPI 渲染每一页，编码为 JPEG，写入只含页面图片的新 PDF。
5. 成品以 `清理后的标题_日期_时间.pdf` 保存，托盘气泡提示"已保存图片版 PDF"，进程再停留几秒让气泡显示后完全退出。`last-saved.json` 同步更新，主窗口打开时"最近保存"一栏会显示它。
6. 主窗口 `PhotoPdfPrint.exe`（无参数启动）只是设置界面，**不参与打印处理**；关闭窗口即退出进程。

### "跟随源文件"是怎么定位的

Windows 的打印流程不会把源文件的完整路径交给打印机驱动，因此这是基于任务标题的**尽力而为**查找：

1. 取 PDF `/Title`（例如 Word 打印出来是 `Microsoft Word - 报告.docx`，记事本为 `notes.txt - 记事本`），去掉常见程序前缀/后缀；若标题本身就是存在的完整路径则直接使用。
2. 组装候选文件名（标题没有扩展名时补充 `.docx/.doc/.xlsx/.pptx/.pdf/.txt…` 等常见类型）；"无标题 / 文档1 / Untitled" 这类通用名直接跳过。
3. 在 **最近使用**（`%APPDATA%\Microsoft\Windows\Recent` 的快捷方式，按最近时间倒序）中查找目标文件名相同的文件。
4. 再对桌面、文档、下载（含 OneDrive 桌面/文档）做有深度、时间和条目上限的广度优先搜索。
5. 找到即输出到该文件所在文件夹；找不到则回退到默认文件夹。日志 `app.log` 中 `Output folder decided: ... (source-folder / default-fallback / fixed-folder)` 会记录本次的判定结果。

> 典型场景如：在 Word 里打开 `D:\项目\方案.docx` 并打印，输出就是 `D:\项目\方案_20261224_183000.pdf`；直接用浏览器打印网页（标题不是文件名）则保存到 `文档\Photo PDF Print`。

## 系统要求

- Windows 10（64 位）或 Windows 11；**Mica 云母背景需要 Windows 11 22H2+ 且开启"透明效果"**，其他系统自动回退为纯色背景，布局与功能不变。
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows 11 一般已自带；若缺失，运行时会提示安装）
- 系统自带 `Microsoft Print To PDF` 驱动
- 安装 / 卸载需要管理员权限（UAC）；按需转换任务以**安装时的登录用户**身份运行，因此该用户处于登录状态时打印才会自动触发

## 安装

1. 打开 Releases 页面下载最新的 `PhotoPdfPrint-Setup-<版本>.exe`（或使用仓库 `dist\` 中构建好的同名文件）。
2. 双击运行，UAC 提示点"是"。安装程序会自动执行并显示"安装完成"：
   - 复制程序到 `C:\Program Files\Photo PDF Print\`（主程序 + 卸载程序）；
   - 添加打印机 `Photo PDF Print` 与本地端口；
   - 启用 `PrintService/Operational` 日志并注册计划任务 `PhotoPdfPrint Process`（打印事件触发）；
   - 在开始菜单创建 `Photo PDF Print` 与 `卸载 Photo PDF Print` 快捷方式，并登记"应用和功能"卸载项；
   - 清理 v1.x 旧版残留（开机启动项、旧程序目录、旧快捷方式）。
3. 勾选"立即启动 Photo PDF Print"后点"完成"即可看到主界面。重复运行安装程序等同于修复/更新安装。

## 使用

### 设置窗口

从开始菜单打开 **Photo PDF Print**（或再次运行 `PhotoPdfPrint.exe`，已打开的窗口会被带到前台）。

| 参数 | 范围 | 默认值 | 说明 |
| --- | --- | --- | --- |
| 输出位置 | 跟随源文件 / 固定文件夹 | 跟随源文件 | 跟随源文件：输出到被打印文件所在文件夹，找不到时保存到 `文档\Photo PDF Print`；点"更改…"选择其他文件夹即改为固定文件夹，点"恢复跟随源文件"切回默认策略 |
| 分辨率（DPI） | 96–600 | 200 | 下方实时显示当前 DPI 下 A4 的像素尺寸（200 DPI ≈ 1654 × 2339）；越高越清晰、文件越大 |
| JPEG 质量 | 30–100 | 88 | 页面图片压缩质量，建议 85–92 |

- **保存并应用**：写入 `config.json` 并立即生效，下一个打印任务使用新参数；成功/错误以顶部信息条提示（如固定文件夹不可写会给出红色错误）。
- **恢复默认**：把输出策略、DPI、JPEG 质量填回默认值（再点保存才生效）；**打开输出文件夹**：打开当前生效的输出目录（固定文件夹或默认回退目录）；**查看日志**：打开 `%LOCALAPPDATA%\PhotoPdfPrint\logs`。
- **状态**卡片：打印机是否已安装；最近一次保存的文件名、时间、页数、大小（可点"打开所在位置"定位文件）；窗口打开期间每 2 秒自动刷新。
- 窗口为固定大小（720×760 DIP，高 DPI 下按比例自动缩放），右上角关闭即退出程序，**不会缩到托盘或后台**。

### 打印

1. 任意程序按 `Ctrl+P`，打印机选择 **Photo PDF Print**，点击打印。
2. 没有保存对话框；打印任务完成后约 1–2 秒，托盘气泡提示"已保存图片版 PDF：文件名（N 页）"。
3. 在源文件所在文件夹（或默认/自定义输出文件夹）即可看到 `标题_日期_时间.pdf`。输出 PDF 每页是一整张 JPEG 图片，没有字体、链接或可选中文字。

程序窗口不必开着；**打印时临时出现的 `PhotoPdfPrint.exe`（--process）会在完成转换与提示后自动退出**。

### 命令行

| 命令 | 作用 |
| --- | --- |
| `PhotoPdfPrint.exe` | 打开设置窗口（单实例，重复运行会激活已有窗口） |
| `PhotoPdfPrint.exe --process` | 无界面执行一次转换并提示后退出；由计划任务自动调用，也可手动运行以处理积压任务 |
| `Uninstall.exe` 或 `PhotoPdfPrintSetup.exe --uninstall` | 启动卸载界面 |

## 文件位置

| 内容 | 路径 |
| --- | --- |
| 打印机 | `Photo PDF Print`（驱动：Microsoft Print To PDF） |
| 程序 | `C:\Program Files\Photo PDF Print\PhotoPdfPrint.exe` |
| 卸载程序 | `C:\Program Files\Photo PDF Print\Uninstall.exe` |
| 开始菜单快捷方式 | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Photo PDF Print.lnk`、`卸载 Photo PDF Print.lnk` |
| 计划任务 | `PhotoPdfPrint Process`（事件触发：`Microsoft-Windows-PrintService/Operational` EventID 307） |
| 端口缓冲文件 | `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf` |
| 待转换队列 | `%LOCALAPPDATA%\PhotoPdfPrint\work\` |
| 配置 / 日志 / 最近记录 | `%LOCALAPPDATA%\PhotoPdfPrint\config.json`、`logs\app.log`、`last-saved.json` |
| 默认输出文件夹 | `文档\Photo PDF Print`（跟随源文件失败时的回退位置） |

### 配置 `config.json`

```json
{
  "Dpi": 200,
  "JpegQuality": 88,
  "OutputDir": ""
}
```

- `Dpi`：渲染分辨率，96–600（默认 200）
- `JpegQuality`：JPEG 质量，30–100（默认 88）
- `OutputDir`：`""` 表示跟随源文件（找不到回退默认目录）；非空表示固定输出文件夹

每次打印触发的一次性转换进程都会重新读取 `config.json`，所以直接编辑该文件也会在**下一次打印**时生效，无需重启任何常驻程序。

## 项目结构

```
.
├─ .github/workflows/build.yml        # CI：构建单文件安装包并上传产物；推送 v* 标签时自动发布 Release
├─ docs/                              # 主界面 / 安装完成界面截图
├─ scripts/build.ps1                  # 一键打包：发布主程序 → gzip 负载 → 嵌入并发布安装程序 → dist\
├─ src/PhotoPdfPrint/                 # 主程序（C# / .NET 8 WPF，含无界面转换模式）
│  ├─ App.xaml / App.xaml.cs          # 入口：设置窗口模式 / --process 无界面模式、单实例
│  ├─ MainWindow.xaml / .xaml.cs      # WinUI 风格设置窗口
│  ├─ Styles.xaml / ThemeHelper.cs    # Fluent 控件样式、亮/暗色板、系统强调色、Mica 背景
│  ├─ Processor.cs                    # 一次性转换：收割端口文件 → 转换 → 记录 → 退出
│  ├─ OutputResolver.cs               # 输出位置决策（固定 / 跟随源文件 / 回退默认）
│  ├─ SourceFileLocator.cs            # 由任务标题反查源文件所在文件夹（最近使用 + 常用目录）
│  ├─ ImagePdfConverter.cs            # PDF → 逐页渲染 → JPEG → 新 PDF；写入失败自动回退默认目录
│  ├─ PdfImageWriter.cs               # 极简图片型 PDF 写入器（DCTDecode，无字体）
│  ├─ PdfTitleReader.cs               # 读取 PDF /Title（UTF-16BE）
│  ├─ AppConfig.cs / AppPaths.cs / LastSavedStore.cs / Notifier.cs / AppIcon.cs / PrinterHelper.cs / Logger.cs
│  └─ Assets/app.ico
├─ src/PhotoPdfPrint.Setup/           # 单文件安装 / 卸载程序（C# / .NET 8 WPF，requireAdministrator）
│  ├─ InstallerWindow.xaml / .xaml.cs # WinUI 风格安装向导（自动安装、完成页、卸载确认）
│  ├─ SetupEngine.cs                  # 安装 / 卸载步骤：文件、打印机、计划任务、事件日志、快捷方式、注册表、旧版清理
│  ├─ InstallerTheme.cs               # 安装程序使用的主题与 Mica 背景
│  ├─ App.xaml / App.xaml.cs          # 模式判断；卸载时复制自身到临时目录后运行
│  └─ Assets/app.ico
├─ LICENSE
└─ README.md
```

## 构建

需要 [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0) 与 Windows 环境：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Version 2.0.0
```

脚本依次完成：发布主程序单文件 exe（约 26.8 MB）→ GZip 压缩为 `src\PhotoPdfPrint.Setup\Payload\PhotoPdfPrint.exe.gz` → 作为嵌入资源发布安装程序单文件 → 在 `dist\` 输出 `PhotoPdfPrintSetup.exe` 与 `PhotoPdfPrint-Setup-2.0.0.exe`（约 7.8 MB）。`dist\`、`bin\`、`obj\`、`Payload\` 均已加入 `.gitignore`。

### 持续集成

`.github/workflows/build.yml` 在推送到 `main`、Pull Request 以及 `v*` 标签时自动执行 `scripts/build.ps1` 并上传安装包产物；推送 `v*` 标签会自动创建 GitHub Release 并附上 `PhotoPdfPrint-Setup-<版本>.exe`。

## 卸载

开始菜单点击 **卸载 Photo PDF Print**（或在"设置 → 应用 → 安装的应用"中找到 Photo PDF Print 卸载）。卸载程序会先把自身复制到临时目录再运行，确认后依次：

1. 停止相关进程；
2. 删除计划任务 `PhotoPdfPrint Process`，并把 `PrintService/Operational` 日志恢复为默认的关闭状态；
3. 移除打印机 `Photo PDF Print` 与本地端口；
4. 删除两个开始菜单快捷方式与卸载注册表项；
5. 删除 `C:\Program Files\Photo PDF Print` 与 `%LOCALAPPDATA%\PhotoPdfPrint` 数据目录，关闭后临时卸载程序自动删除自身。

**不会删除** `文档\Photo PDF Print` 或任意源文件夹里已经生成的 PDF。

## 常见问题

- **输出没有落在源文件旁边？** 常见原因：打印的是网页/未保存的新文档（标题不是文件名）、同名文件在多个位置不唯一、源文件只在其他磁盘目录。此时会回退到 `文档\Photo PDF Print`；查看 `app.log` 里的 `Output folder decided:` 可确认本次判定。也可以在设置里改用固定文件夹。
- **打印后多久生成文件？** 打印任务完成 → 事件触发约 0.3 秒 → 转换约 0.2–0.4 秒/页（200 DPI A4）→ 保存并提示，进程在提示后约 4 秒自动退出。
- **真的有后台进程吗？** 没有常驻进程、没有托盘图标、没有开机启动项。只有打印完成后的几秒内会出现 `PhotoPdfPrint.exe`（`--process`），用于转换和显示气泡提示，随后自动退出；打开设置窗口时也只有一个普通的窗口进程，关窗即退。
- **为什么安装时要改 Windows 事件日志设置？** "按需唤醒"依赖 `Microsoft-Windows-PrintService/Operational` 日志的 307 打印事件（该日志默认关闭）。安装时启用它并注册计划任务；卸载时会恢复为关闭。
- **多用户 / 未登录时打印？** 打印机与计划任务登记给运行安装程序的用户，转换任务在该用户登录状态下由打印事件触发。建议由实际使用打印机的那个账户运行安装程序。
- **暗色模式？** 跟随 Windows 的"应用模式"（浅色/深色）自动配色与切换标题栏暗色；Mica 背景跟随系统"透明效果"开关。
- **支持横向 / 非 A4 纸张吗？** 支持，页面尺寸完全跟随打印任务的纸张设置（例如横向 A4 输出 842×595 pt、2339×1654 像素）。
- **字体、超链接、书签为什么没了？** 图片版 PDF 的预期行为——每页就是一张位图，换来了版式绝对固定、文字不可复制。
- **为什么界面里的"最近保存"有时不更新？** 它读取 `last-saved.json` 并每 2 秒刷新一次；只有转换成功/失败时才会更新。

## 许可

[MIT](LICENSE)
