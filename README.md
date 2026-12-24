# Photo PDF Print

**图片版 PDF 虚拟打印机（Windows）** —— 在任意程序里打印时选择 `Photo PDF Print`，内容会先被逐页渲染成高清图片，再合成一份"纯图片版 PDF"。点击打印后约 1.5 秒内就会**弹出保存窗口**，由你决定文件名和保存位置；**默认不常驻后台**，打印时由系统按需拉起一次性进程，保存或取消后即退出。设置里另有一个默认关闭的「快速弹窗」开关，可开启常驻预热进程把弹窗压到约 1 秒内。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)
![UI](https://img.shields.io/badge/UI-WinUI%20style%20%2F%20Mica-2F6BFF)
![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4)
![license](https://img.shields.io/badge/license-MIT-green)

| 打印后弹出的保存窗口 | 设置主界面（Win11 Mica 云母背景） | 安装完成界面 |
| --- | --- | --- |
| <img src="docs/screenshot-save.png" width="280"/> | <img src="docs/screenshot-main.png" width="280"/> | <img src="docs/screenshot-installer.png" width="280"/> |

## 功能特性

- **打印时立即弹出保存窗口**：计划任务监听了打印后台的早期事件（"正在缓冲 / 开始打印任务"），程序在 PDF 还没写完时就被唤起，**约 1.5 秒内**弹出 WinUI 风格的「保存图片版 PDF」窗口 —— 窗口先显示"正在读取打印内容…"，打印后台写完立刻补上 `标题_日期_时间.pdf` 文件名、第 1 页缩略图、页数 / DPI / 预计大小。可以改文件名、换保存位置（"更改…"调用系统文件夹选择器）；同名文件会先黄色提示，再点「覆盖保存」才会替换；点「取消」、右上角 × 或按 Esc 则丢弃本次打印内容，不产生任何文件。
- **记住上次保存的位置**：保存窗口默认打开上一次保存的文件夹（首次为 `文档\Photo PDF Print`）；也可以在设置里固定一个默认文件夹。
- **WinUI 风格界面**：Windows 11 同款 Fluent 设计 —— Mica 云母背景、圆角窗口与卡片、Segoe Fluent Icons 图标、Segoe UI Variable 字体、Windows 设置页式的"设置卡片"布局，跟随系统浅色/深色主题并采用系统强调色，支持高 DPI。
- **默认不挂在后台（可选提速）**：默认没有托盘图标、不开机自启、没有常驻进程，打印开始时由 Windows 计划任务（事件触发器：EventID 800 / 801 / 307）按需启动 `PhotoPdfPrint.exe --process`，弹出保存窗口后自动退出。若希望更快，可在设置里打开「快速弹窗（常驻预热进程）」：一个隐藏的轻量进程会预先加载窗口 XAML 并监听端口文件，把点击打印到弹窗的时间从约 1.5–2 秒压到约 1 秒内（实测端口文件出现后 13–131 ms 即弹窗）；该开关**默认关闭**，关闭时自动结束常驻进程并移除登录自启项。
- **点击 exe 即安装**：单个安装程序即可完成全部安装（内嵌压缩后的主程序，约 7.8 MB），自动添加打印机与端口、注册打印触发任务、创建开始菜单快捷方式与卸载入口，结束页可一键启动。再次运行即修复/重装，并自动清理旧版本残留。
- **开始菜单应有尽有**：安装后在开始菜单创建 **Photo PDF Print**（打开程序）与 **卸载 Photo PDF Print**（卸载程序）两个快捷方式，同时在"设置 → 应用"中登记卸载项。
- **质量可调、立即生效**：分辨率 96–600 DPI（默认 200）、JPEG 质量 30–100（默认 88）；点击"保存并应用"后下一个打印任务立即使用新参数。
- **纸张保真**：A4 打印出来仍是 A4，横向/纵向、其他纸张尺寸与原打印任务一致（按实际渲染像素与 DPI 计算页面尺寸，并做了渲染器像素比例校准）。
- **可靠的任务收取**：端口文件采用"完成即移走"的收割方式，连续打印多个任务会依次弹出保存窗口、互不覆盖；程序未运行时遗留的任务会在下次触发时自动补弹。
- **纯本地处理**：不联网、不上传任何内容。

## 工作原理

```mermaid
flowchart LR
    A["任意程序打印<br/>Word / Excel / 浏览器 ..."] --> B["虚拟打印机<br/>Photo PDF Print<br/>(Microsoft Print To PDF 驱动)"]
    B -->|"本地端口写入固定文件"| C["incoming\job.pdf"]
    D["打印早期事件 800 / 801<br/>(307 兜底)<br/>PrintService/Operational"] -->|"计划任务按需拉起"| E["PhotoPdfPrint.exe --process<br/>(一次性进程)"]
    E -->|"端口文件一出现<br/>立即弹窗"| F["「保存图片版 PDF」窗口<br/>读取中 → 文件名 · 预览 · 页数"]
    I["可选：快速弹窗开关<br/>常驻预热进程 --daemon<br/>(默认关闭)"] -->|"端口文件一出现<br/>约 50 ms 弹窗"| F
    C -->|"后台写完、释放文件后<br/>读标题并逐页渲染"| F
    F -->|"保存"| G["纯图片 PDF 写入所选路径"]
    F -->|"取消 / Esc"| H["丢弃本次打印内容<br/>进程直接退出"]
```

1. 打印机 `Photo PDF Print` 使用 Windows 自带的 **Microsoft Print To PDF** 驱动，其"本地端口"指向固定文件 `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf`，打印时会安静地把矢量 PDF 写进该文件而不弹保存框。
2. 打印启动时，Windows 打印服务会依次在 `Microsoft-Windows-PrintService/Operational` 日志写入 **Event ID 800**（"Spooling job"，刚开始缓冲）、**801**（"Printing job"）和 **307**（"文档已打印"）。安装程序预先注册了带**事件触发器**的计划任务 `PhotoPdfPrint Process`（订阅 `EventID=800 or 801 or 307`）：800 事件在点击打印约 0.2 秒后就到，系统立刻以当前用户身份启动 `PhotoPdfPrint.exe --process`，让"进程启动 + 窗口创建"与"打印后台生成 PDF"并行进行。若事件来自其他打印机（本打印机端口文件 `job.pdf` 始终不出现），进程等待约 3.5 秒后静默退出。
3. 端口文件 `job.pdf` 一出现（约点击后 0.85 秒，此时 PDF 通常还没写完），一次性进程立即弹出保存窗口（显示"正在读取打印内容…"）。打印后台写 PDF 期间会独占该文件，`File.Move` 的重命名操作会一直被拒绝，直到 PDF 写完释放（约点击后 1.2 秒）—— 因此"取走文件"这个动作天然保证了文件完整。
4. 取到文件后进程读取 PDF 的 `/Title` 得到文档标题，窗口随即补上 `清理后的标题_日期_时间.pdf` 文件名并开始后台逐页渲染（`Windows.Data.Pdf` → JPEG），渲染完成后显示首页缩略图与 `共 N 页 · DPI · 质量 · 约 X KB`；默认文件夹按"设置里固定的文件夹 → 上次保存的文件夹 → `文档\Photo PDF Print`"的顺序决定。
5. 点「保存」后，只含页面图片的新 PDF 以"先写临时文件再替换"的方式写入所选路径（不存在的文件夹会自动创建，同名文件需二次确认），随后气泡提示"已保存图片版 PDF：文件名（N 页）"，进程停留约 4 秒让气泡显示后完全退出。`last-saved.json` 与 `config.json` 里的 `LastSaveDir` 同步更新，主窗口"最近保存"一栏会显示它。
6. 点「取消」/ × / Esc：本次任务文件直接删除（若 PDF 还没写完，会等它释放后删掉端口文件），不写文件、不弹气泡，进程退出。
7. 主窗口 `PhotoPdfPrint.exe`（无参数启动）只是设置界面，**不参与打印处理**；关闭窗口即退出进程。
8. **可选快速模式**：在设置里打开「快速弹窗」后，会启动一个隐藏的 `PhotoPdfPrint.exe --daemon` 常驻进程（约 80 MB 内存、空闲时几乎不占 CPU），预先完成 XAML 加载与 JIT 预热，并直接监听 `incoming\job.pdf`。此时按需启动的 `--process` 实例检测到常驻进程后会立即退出，避免重复弹窗；关闭开关则通过事件通知常驻进程退出，恢复按需模式。常驻进程仅在开启该开关时写入 HKCU `Run` 项以随登录启动，关闭即删除。

## 系统要求

- Windows 10（64 位）或 Windows 11；**Mica 云母背景需要 Windows 11 22H2+ 且开启"透明效果"**，其他系统自动回退为纯色背景，布局与功能不变。
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows 11 一般已自带；若缺失，运行时会提示安装）
- 系统自带 `Microsoft Print To PDF` 驱动
- 安装 / 卸载需要管理员权限（UAC）；按需转换任务以**安装时的登录用户**身份在其交互式桌面会话中运行，因此保存窗口只会在该用户处于登录状态时弹出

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
| 保存位置 | 自动 / 固定文件夹 | 自动 | 每次打印后都会弹出保存窗口，此项只决定保存窗口**默认打开**哪个文件夹。自动：跟随上一次保存的文件夹，最初是 `文档\Photo PDF Print`；点"更改…"可固定一个默认文件夹，点"恢复默认"清除固定，重新跟随上次保存的位置 |
| 分辨率（DPI） | 96–600 | 200 | 下方实时显示当前 DPI 下 A4 的像素尺寸（200 DPI ≈ 1654 × 2339）；越高越清晰、文件越大 |
| JPEG 质量 | 30–100 | 88 | 页面图片压缩质量，建议 85–92 |
| 快速弹窗（常驻预热进程） | 关 / 开 | **关** | 开启后常驻一个隐藏预热进程（约 80 MB 内存，随登录自动启动），点击打印后约 1 秒内弹窗；关闭则完全不常驻后台 |

- **保存并应用**：写入 `config.json` 并立即生效，下一个打印任务使用新参数；成功/错误以顶部信息条提示。
- **恢复默认**：把保存位置、DPI、JPEG 质量、快速弹窗开关全部填回默认值（再点保存才生效）；**打开保存文件夹**：打开保存窗口下次默认打开的文件夹；**查看日志**：打开 `%LOCALAPPDATA%\PhotoPdfPrint\logs`。
- **状态**卡片：打印机是否已安装；最近一次保存的文件名、时间、页数、大小（可点"打开所在位置"定位文件；取消保存不会改变这里的记录）；窗口打开期间每 2 秒自动刷新。
- 窗口为固定大小（720×824 DIP，高 DPI 下按比例自动缩放），右上角关闭即退出设置窗口；快速弹窗开关关闭时**不会缩到托盘或后台**。

### 打印

1. 任意程序按 `Ctrl+P`，打印机选择 **Photo PDF Print**，点击打印。
2. 点击打印后约 1.5 秒内弹出 **「保存图片版 PDF」** 窗口（窗口可能先显示"正在读取打印内容…"，零点几秒内自动补全文件名、页数与预览）：
   - 左侧是第 1 页缩略图；右侧显示 `共 N 页 · 200 DPI · JPEG 质量 88 · 约 X KB`（文档较大时先显示"正在生成页面图片 2/5 页…"，渲染完自动更新）；
   - **文件名**：默认 `标题_日期_时间.pdf`，主文件名已选中，直接输入即可替换；不写 `.pdf` 会自动补上，非法字符（`\ / : * ? " < > |`）会被提示拦截；
   - **保存位置**：默认是上次保存的文件夹或 `文档\Photo PDF Print`；可直接编辑，或点"更改…"用系统文件夹选择器选其他文件夹。
3. 点「保存」（或按 Enter）：写入文件并关闭窗口，右下角气泡提示"已保存图片版 PDF：文件名（N 页）"。若目标已存在同名文件，会先出现黄色提示条、按钮变为**覆盖保存**，再点一次才替换；改动文件名或位置会取消覆盖确认。
4. 点「取消」、右上角 × 或按 Esc：本次打印内容直接丢弃，不产生文件、不弹任何提示。

连续打印多个任务时，保存窗口会按顺序一个接一个弹出。程序设置窗口不必开着；**打印时临时出现的 `PhotoPdfPrint.exe`（--process）会在保存（气泡提示后）或取消后自动退出**。

### 命令行

| 命令 | 作用 |
| --- | --- |
| `PhotoPdfPrint.exe` | 打开设置窗口（单实例，重复运行会激活已有窗口） |
| `PhotoPdfPrint.exe --process` | 处理待转换任务：每个任务弹出一次保存窗口，全部处理（保存或取消）后退出；由计划任务自动调用，也可手动运行以处理积压任务。若常驻预热进程正在运行则立即退出 |
| `PhotoPdfPrint.exe --daemon` | 启动隐藏的常驻预热进程（仅用于「快速弹窗」开关，勿手动常开；开关关闭时进程会自动退出） |
| `Uninstall.exe` 或 `PhotoPdfPrintSetup.exe --uninstall` | 启动卸载界面 |

## 文件位置

| 内容 | 路径 |
| --- | --- |
| 打印机 | `Photo PDF Print`（驱动：Microsoft Print To PDF） |
| 程序 | `C:\Program Files\Photo PDF Print\PhotoPdfPrint.exe` |
| 卸载程序 | `C:\Program Files\Photo PDF Print\Uninstall.exe` |
| 开始菜单快捷方式 | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Photo PDF Print.lnk`、`卸载 Photo PDF Print.lnk` |
| 计划任务 | `PhotoPdfPrint Process`（事件触发：`Microsoft-Windows-PrintService/Operational` EventID 800 / 801 / 307） |
| 端口缓冲文件 | `%LOCALAPPDATA%\PhotoPdfPrint\incoming\job.pdf` |
| 待转换队列 | `%LOCALAPPDATA%\PhotoPdfPrint\work\` |
| 配置 / 日志 / 最近记录 | `%LOCALAPPDATA%\PhotoPdfPrint\config.json`、`logs\app.log`、`last-saved.json` |
| 默认保存文件夹 | `文档\Photo PDF Print`（保存窗口首次打开的位置，可在窗口里改成任意文件夹） |

### 配置 `config.json`

```json
{
  "Dpi": 200,
  "JpegQuality": 88,
  "SaveDialogDir": "",
  "LastSaveDir": "C:\\Users\\你的名字\\Documents\\Photo PDF Print",
  "FastMode": false
}
```

- `Dpi`：渲染分辨率，96–600（默认 200）
- `JpegQuality`：JPEG 质量，30–100（默认 88）
- `SaveDialogDir`：`""` 表示自动（跟随上次保存的文件夹，最初为 `文档\Photo PDF Print`）；非空 = 设置里固定的默认文件夹
- `LastSaveDir`：每次在保存窗口里保存后自动记住的文件夹（自动维护）
- `FastMode`：可选常驻预热进程开关，`false`（默认）= 不常驻；`true` = 常驻预热进程加速弹窗（由设置界面开关维护，同时控制 HKCU `Run` 项）

每次打印触发的一次性进程都会重新读取 `config.json`，所以直接编辑该文件也会在**下一次打印**时生效，无需重启任何常驻程序。（从 2.0 升级时，旧配置里的 `OutputDir` 字段会被忽略。）

## 项目结构

```
.
├─ .github/workflows/build.yml        # CI：构建单文件安装包并上传产物；推送 v* 标签时自动发布 Release
├─ docs/                              # 保存窗口 / 主界面 / 安装完成界面截图
├─ scripts/build.ps1                  # 一键打包：发布主程序 → gzip 负载 → 嵌入并发布安装程序 → dist\
├─ src/PhotoPdfPrint/                 # 主程序（C# / .NET 8 WPF）
│  ├─ App.xaml / App.xaml.cs          # 入口：设置窗口 / --process 按需模式 / --daemon 常驻预热模式、单实例
│  ├─ MainWindow.xaml / .xaml.cs      # WinUI 风格设置窗口
│  ├─ SaveWindow.xaml / .xaml.cs      # 打印时弹出的「保存图片版 PDF」窗口（读取中→补全、预览、校验、覆盖确认、后台渲染联动）
│  ├─ Styles.xaml / ThemeHelper.cs    # Fluent 控件样式、亮/暗色板、系统强调色、Mica 背景
│  ├─ Processor.cs                    # 一次性转换：等端口文件出现（早期触发）→ 逐个任务弹出保存窗口 → 记录 → 退出
│  ├─ ImagePdfConverter.cs            # 逐页渲染（RenderAsync）→ JPEG → 写入所选路径（WritePdf，原子替换）
│  ├─ TitleCleaner.cs                 # 由打印任务标题生成默认文件名（去掉程序前缀/后缀与文档扩展名）
│  ├─ PdfImageWriter.cs               # 极简图片型 PDF 写入器（DCTDecode，无字体）
│  ├─ PdfTitleReader.cs               # 读取 PDF /Title（UTF-16BE）
│  ├─ ErrorText.cs                    # 异常 → 面向用户的短提示
│  ├─ FastModeController.cs           # 可选常驻预热进程：单实例锁、启停、登录自启项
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
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Version 2.3.0
```

脚本依次完成：发布主程序单文件 exe（约 26.8 MB）→ GZip 压缩为 `src\PhotoPdfPrint.Setup\Payload\PhotoPdfPrint.exe.gz` → 作为嵌入资源发布安装程序单文件 → 在 `dist\` 输出 `PhotoPdfPrintSetup.exe` 与 `PhotoPdfPrint-Setup-2.3.0.exe`（约 7.8 MB）。`dist\`、`bin\`、`obj\`、`Payload\` 均已加入 `.gitignore`。

### 持续集成

`.github/workflows/build.yml` 在推送到 `main`、Pull Request 以及 `v*` 标签时自动执行 `scripts/build.ps1` 并上传安装包产物；推送 `v*` 标签会自动创建 GitHub Release 并附上 `PhotoPdfPrint-Setup-<版本>.exe`。

## 卸载

开始菜单点击 **卸载 Photo PDF Print**（或在"设置 → 应用 → 安装的应用"中找到 Photo PDF Print 卸载）。卸载程序会先把自身复制到临时目录再运行，确认后依次：

1. 停止相关进程（包括快速弹窗常驻进程，并移除 HKCU `Run` 中的 `PhotoPdfPrintFastMode` 项）；
2. 删除计划任务 `PhotoPdfPrint Process`，并把 `PrintService/Operational` 日志恢复为默认的关闭状态；
3. 移除打印机 `Photo PDF Print` 与本地端口；
4. 删除两个开始菜单快捷方式与卸载注册表项；
5. 删除 `C:\Program Files\Photo PDF Print` 与 `%LOCALAPPDATA%\PhotoPdfPrint` 数据目录，关闭后临时卸载程序自动删除自身。

**不会删除** 你保存到任意文件夹的 PDF（包括 `文档\Photo PDF Print` 里已生成的文件）。

## 常见问题

- **打印后保存窗口没有弹出来？** 常见原因：计划任务 `PhotoPdfPrint Process` 被禁用或删除（重新运行安装程序可修复）、当前用户不在已登录的桌面会话（服务/其他会话里打印无法弹窗）、打印时选的不是 `Photo PDF Print`。可查看 `app.log` 是否有 `Processor started` 与 `-> save window`。
- **打印后多久弹出？** 默认（按需模式）实测点击打印到窗口出现约 1.5–2.0 秒（v2.1 曾平均约 2.2 秒、最慢 2.9 秒）：点击 → 约 0.2 秒打印后台发出 800 事件并创建端口文件 → 约 0.85 秒窗口已弹出（此时 PDF 还在写）→ 约 1.2 秒 PDF 写完、文件名与预览随后补齐。其中 Windows 打印后台生成 PDF 本身就要约 1 秒，这是系统驱动的固有开销。开启「快速弹窗」后，进程和 XAML 已预热，端口文件一出现约 13–131 ms 即弹窗，总耗时约 1 秒左右。
- **默认文件名里的时间戳是什么？** 形如 `标题_yyyyMMdd_HHmmss.pdf`，避免覆盖同名文件；标题取自打印任务文档名并去掉程序前后缀（`Microsoft Word - 报告.docx` → `报告`，`notes.txt - 记事本` → `notes`），可在窗口里直接改名。
- **取消或误关了保存窗口还能找回吗？** 不能，取消即丢弃本次打印的临时数据，重新打印一次即可。
- **真的有后台进程吗？** 默认没有：无常驻进程、无托盘图标、无开机启动项，只在打印时短暂出现 `PhotoPdfPrint.exe --process`，保存（气泡显示完）或取消后自动退出；打开设置窗口时关窗即退。只有主动在设置里打开「快速弹窗」开关，才会常驻一个隐藏的 `--daemon` 预热进程并随登录启动；随时关掉开关即可彻底退出。
- **为什么安装时要改 Windows 事件日志设置？** "按需唤醒"依赖 `Microsoft-Windows-PrintService/Operational` 日志的 800 / 801 / 307 打印事件（该日志默认关闭）。安装时启用它并注册计划任务；卸载时会恢复为关闭。
- **多用户 / 未登录时打印？** 打印机与计划任务登记给运行安装程序的用户，转换任务在该用户登录状态下由打印事件触发，保存窗口也出现在该用户的桌面上。建议由实际使用打印机的那个账户运行安装程序。
- **暗色模式？** 跟随 Windows 的"应用模式"（浅色/深色）自动配色与切换标题栏暗色；Mica 背景跟随系统"透明效果"开关。
- **支持横向 / 非 A4 纸张吗？** 支持，页面尺寸完全跟随打印任务的纸张设置（例如横向 A4 输出 842×595 pt、2339×1654 像素）。
- **字体、超链接、书签为什么没了？** 图片版 PDF 的预期行为——每页就是一张位图，换来了版式绝对固定、文字不可复制。
- **保存窗口里的"约 X KB"是精确大小吗？** 是按 JPEG 字节数估算的，实际文件会略大一点（PDF 结构开销很小，最终大小与 `last-saved.json` 里的记录为准）。

## 许可

[MIT](LICENSE)
