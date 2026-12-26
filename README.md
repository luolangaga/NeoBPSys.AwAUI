<div align="center">
  <img src="Brand/NeoBP.png" alt="Neo BP System Logo" width="128" />
  <h1>Neo BP System · AwAUI 原生版</h1>
  <p><strong>面向《第五人格》赛事与训练的 BP 流程管理、前台导播与智能识别桌面工具</strong></p>
  <p>基于 <b>AwAUI 0.3.6</b> + <b>AwA FluentUI</b> 与 <b>.NET 10 Native AOT</b> 构建，从原 WPF 项目独立迁移重构</p>

  <p>
    <a href="https://github.com/luolangaga/NeoBPSys.AwAUI/actions/workflows/release.yml"><img alt="Build and Release" src="https://github.com/luolangaga/NeoBPSys.AwAUI/actions/workflows/release.yml/badge.svg" /></a>
    <a href="https://github.com/luolangaga/NeoBPSys.AwAUI/releases"><img alt="Release" src="https://img.shields.io/github/v/release/luolangaga/NeoBPSys.AwAUI?style=flat-square" /></a>
    <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" />
    <img alt="Native AOT" src="https://img.shields.io/badge/Native%20AOT-Enabled-00A4EF?style=flat-square" />
    <img alt="AwAUI 0.3.6" src="https://img.shields.io/badge/AwAUI-0.3.6-2563EB?style=flat-square" />
    <a href="LICENSE"><img alt="License: GPL-3.0" src="https://img.shields.io/badge/License-GPL--3.0-blue?style=flat-square" /></a>
  </p>
</div>

---

## 目录

- [项目简介](#项目简介)
- [界面预览](#界面预览)
- [核心特性](#核心特性)
- [下载与运行](#下载与运行)
- [从源码构建](#从源码构建)
- [自检与隔离测试](#自检与隔离测试)
- [项目结构](#项目结构)
- [持续集成与自动发布](#持续集成与自动发布)
- [数据目录与原版隔离](#数据目录与原版隔离)
- [迁移状态与已知边界](#迁移状态与已知边界)
- [作者与鸣谢](#作者与鸣谢)
- [开源许可](#开源许可)

---

## 项目简介

**Neo BP System（AwAUI 原生版）** 是 `neo-bpsys-wpf` 的跨平台 UI 与 Native AOT 重构版本，将原有 WPF 桌面体验迁移到跨平台原生渲染框架 **AwAUI**，界面控件采用 **AwA FluentUI**（Fluent Design 风格），并直接编译为 **Native AOT** 原生机器码，无需在目标机器预装 .NET 运行时。

- **原项目**：[PLFJY/neo-bpsys-wpf](https://github.com/PLFJY/neo-bpsys-wpf/)（锁定参考提交：`27d200c337f938e8930b343eb35ee2c12aa6bc7f`）
- **软件作者**：**哈基毅力**（[@luolangaga](https://github.com/luolangaga)）—— 负责本版 AwAUI 原生移植、界面重构与持续维护
- **原软件主要作者**：[零风PLFJY](https://github.com/PLFJY)
- **原版使用文档**：[https://docs.bpsys.plfjy.top/](https://docs.bpsys.plfjy.top/)

本仓库是完全独立的工程，**不会修改原版 WPF 的安装目录、比赛记录或配置数据**；原版的 `GPL-3.0` 许可与原作者声明完整保留（见 [`LICENSE`](LICENSE) 与 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)）。

---

## 界面预览

| 队伍信息与 BP 后台（组件库 NavigationView 侧栏） | 前台窗口与布局方案管理 |
| :---: | :---: |
| ![队伍信息](docs/images/team-info.png) | ![前台窗口](docs/images/front-windows.png) |
| **独立前台布局设计器（单自定义标题栏）** | **设置与贡献者名单（哈基毅力第一）** |
| ![前台布局设计器](docs/images/layout-editor.png) | ![贡献者名单](docs/images/contributors.png) |
| **原生 Fluent 确认弹窗（ContentDialog）** | **前台行为图（深色原生节点图编辑器）** |
| ![原生确认弹窗](docs/images/native-content-dialog.png) | ![前台行为图](docs/images/behavior-graph.png) |

---

## 核心特性

- **完整 BP 流程管理**：队伍信息、阵营换边、地图禁选、监管者/求生者禁用与角色选择、天赋特质、Bo3 / Bo5 与自由对局赛制、本局显式空槽与下一局重置。
- **计分与赛后数据**：多局比分汇总、全局禁选、历史对局记录、天赋与赛后数据统计，支持导入 JSON 对局信息及保存当前对局状态。
- **导播计时与对局引导**：基于 `GameRule.json` 的规则步骤驱动导播计时，内置交互式新手教程与对局引导（含聚光圈定位、目标内输入框自动聚焦、失败原因卡片内红字即时反馈）。
- **多前台窗口与独立布局设计器**：
  - 内置 8 套 v3 前台窗口（BP 主窗口、过场窗口、求生者/监管者游戏内比分、全局比分、赛后数据、BP 总览、地图 BP v2）；
  - 独立布局包导入、导出与切换，支持 `bpui` / ZIP / 7z 包及 PNG、TTF 资源导入；
  - 独立前台编辑器窗口（扩展客户区单标题栏），提供控件列表、层级管理、单块缩放输入与预设菜单、属性面板与绑定编辑；画布支持触控板双指平移、捏合缩放与 `Ctrl + 滚轮` 缩放。
  - 一体化深色前台行为图窗口（单标题栏）：左侧控件/行为/触发器与内联新增，中央直接内嵌原生节点图（自动归一化坐标并按视口适配缩放，支持双指平移与捏合/Ctrl 滚轮缩放），右侧属性编辑与底部合成比赛预览。
- **WebRenderer 网页直播源**：内置 AOT 边车进程（`NeoBPSys.WebStream`）通过 Named Pipe 本地通信，提供 HTTP 页面供 OBS / 浏览器推流采集，支持实时状态同步与重连。Web 推流开关、端口与布局路由可在后台“前台管理 → Web 推流”中控制。
- **SmartBP 智慧 BP 与赛后识别（Windows）**：支持窗口捕获（WGC）+ RapidOCR / Tesseract 本地模型识别，仅在用户明确选择的目标窗口与区域内执行连续识别；识别结果先进入 `Pending` 待确认槽，不直接篡改正式比赛状态。
- **赛事计时与动效工具**：内置静态集成模块 `GameStopwatch`（导播计时器）、`MotionStudio`（动效工作室与动画编辑）、`Viewer3D`（3D 角色查看器）。
- **FluentUI 界面、原生弹窗与多语言**：采用组件库 `F.NavigationView` 左侧导航，汉堡按钮具备悬停/按下/松手的 `AnimatedIcon` Lottie 变形动画与侧栏开合动画；业务确认与提示统一使用组件库原生 `F.ContentDialog`（标题、正文与底部命令栏按钮）；支持跟随系统/深色/浅色主题，保留原版简体中文、English、日本語多语言 `.resx` 资源。

---

## 下载与运行

前往 [**Releases**](https://github.com/luolangaga/NeoBPSys.AwAUI/releases) 下载对应平台的预编译 Native AOT 压缩包（解压即用，无需安装 .NET）：

| 平台 | 芯片 / 架构 | 产物文件 | 运行方式 |
| --- | --- | --- | --- |
| **Windows** | x64 | `NeoBPSys.AwAUI-win-x64.zip` | 解压后双击 `NeoBPSys.AwAUI.exe`（含 WGC 与 RapidOCR 本地模型） |
| **macOS (Apple Silicon)** | arm64（M 系列） | `NeoBPSys.AwAUI-osx-arm64.tar.gz` | `tar -xzf NeoBPSys.AwAUI-osx-arm64.tar.gz` 后运行 `./NeoBPSys.AwAUI` |
| **macOS (Intel)** | x64（Intel 芯片） | `NeoBPSys.AwAUI-osx-x64.tar.gz` | `tar -xzf NeoBPSys.AwAUI-osx-x64.tar.gz` 后运行 `./NeoBPSys.AwAUI` |
| **Linux** | x64 | `NeoBPSys.AwAUI-linux-x64.tar.gz` | `tar -xzf NeoBPSys.AwAUI-linux-x64.tar.gz && chmod +x NeoBPSys.AwAUI` 后运行 `./NeoBPSys.AwAUI` |

> **平台运行提示（请如实留意）**
> - **未签名二进制提示**：CI 构建产物未配置 Apple Developer 或微软代码签名证书。macOS 首次打开若被 Gatekeeper 拦截，可在解压目录执行 `xattr -dr com.apple.quarantine ./NeoBPSys.AwAUI` 后再运行；Windows 若弹出 SmartScreen，可选择“仍要运行”（也可自行从源码构建）。macOS / Linux 请优先使用 `tar -xzf` 解压以保留可执行权限。
> - **OCR 平台差异**：WGC 窗口捕获与 RapidOCR 原生运行时依赖 Windows 平台，预编译包仅在 **Windows** 版本包含完整的本地 OCR 子进程与模型；macOS / Linux 包不附带 Windows 专用 OCR 子进程。
> - **WebRenderer 子进程**：各平台压缩包已内置对应 RID 编译的 `WebRenderer/NeoBPSys.WebStream` 边车程序与网页静态资源；公网/局域网 OBS 拉流稳定性仍建议在真实直播环境中先行测试。

---

## 从源码构建

### 1. 环境准备

- **.NET 10 SDK**（目标框架 `net10.0`；也可使用兼容的更高版本 SDK 编译 `net10.0`）
- **Native AOT 原生编译工具链**：
  - **Windows**：Visual Studio Build Tools（勾选“使用 C++ 的桌面开发”工作负载，含 MSVC 与 Windows SDK）；构建 OCR 子进程同样需要该工具链。
  - **macOS**：Xcode Command Line Tools（`xcode-select --install`）。
  - **Ubuntu / Debian Linux**（已关闭不变全球化 `InvariantGlobalization=false`，需安装 ICU）：
    ```bash
    sudo apt-get update
    sudo apt-get install -y clang zlib1g-dev libicu-dev libfontconfig1-dev pkg-config \
      libx11-dev libxext-dev libxi-dev libxcursor-dev libxrandr-dev libxinerama-dev libgl1-mesa-dev
    ```

### 2. 克隆与还原依赖

```bash
git clone https://github.com/luolangaga/NeoBPSys.AwAUI.git
cd NeoBPSys.AwAUI
dotnet restore NeoBPSys.AwAUI.csproj
```

本仓库已预置开箱即用的离线/本地构建输入，**克隆后不需要额外克隆 `reference/` 目录，也不需要改动任何组件库 `PackageReference` 版本**：

- 根目录 [`NuGet.Config`](NuGet.Config) 已配置 `nuget.org` 与仓库内本地源 `vendor/local-feed`（内含 `Luolan.AwA.FluentUI.0.1.0-preview.4-local.20261225.nupkg`）。
- 运行所需的字体、角色立绘、图标、多语言 `.resx`、`GameRule.json` 和 7-Zip 工具统一存放在 [`ReleaseAssets/`](ReleaseAssets/)，编译时自动链接到输出目录的 `Assets/`、`Resources/`、`Locales/`、`GameRule.json` 与 `Tools/7Zip/`。

### 3. 构建 WebRenderer 边车（可选但推荐）

主程序运行 Web 推流时会查找输出目录 `WebRenderer/` 下的 `NeoBPSys.WebStream`（Windows 为 `NeoBPSys.WebStream.exe`）。发布包含 WebRenderer 的完整包前，请先为对应平台编译边车：

```powershell
# 将 win-x64 替换为目标 RID（如 osx-arm64、osx-x64、linux-x64）
dotnet publish ./Plugins/WebRenderer/NeoBPSys.WebStream.csproj `
  -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none `
  -o ./Plugins/WebRenderer/artifacts/publish
```

网页前端静态文件 `Plugins/WebRenderer/Web/dist` 已随仓库提供；如需修改 React 网页前端源码后重建，可使用 Node.js 与 pnpm（`packageManager: pnpm@10.33.3`）：

```bash
corepack enable
cd Plugins/WebRenderer/Web
pnpm install --frozen-lockfile
pnpm build
```

### 4. 编译与发布主程序

开发期 IL 编译检查：

```bash
dotnet build NeoBPSys.AwAUI.csproj -c Release -p:PublishAot=false
```

发布 Native AOT 原生包（Native AOT 不支持跨操作系统交叉编译，请在对应操作系统的机器或 CI Runner 上执行）：

```bash
# Windows x64（主程序发布会自动构建/复用 WGC 与 RapidOCR 原生运行时）
dotnet publish NeoBPSys.AwAUI.csproj -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none -o artifacts/app

# macOS Apple Silicon
dotnet publish NeoBPSys.AwAUI.csproj -c Release -r osx-arm64 -p:PublishAot=true -p:DebugType=none -o artifacts/app

# Linux x64
dotnet publish NeoBPSys.AwAUI.csproj -c Release -r linux-x64 -p:PublishAot=true -p:DebugType=none -o artifacts/app
```

> **Windows OCR 运行时说明**：仓库锁定依赖了 `Ocr/RapidProbe/packages.lock.json` 与 `runtime-manifest.json`（带 SHA-256 校验）。如需手动校验并预置 RapidOCR 原生负载，可在发布前运行：
> ```powershell
> pwsh -NoProfile -ExecutionPolicy Bypass -File ./Ocr/RapidProbe/Build-RapidRuntime.ps1
> ```
> OCR 的 Tesseract / Leptonica 与 `chi_sim` / `eng` 模型存放在 `Ocr/Runtime`（随附各自许可证）。仅对用户明确选中的窗口句柄执行连续捕获，窗口最小化或句柄身份变化时拒绝继续采集。

---

## 自检与隔离测试

程序内置了不写真实用户配置目录的测试入口（启动时自动将数据与输出路径重定向到 `%TEMP%` 下的独立隔离目录）：

```bash
# 业务动作自检（完成后进程直接退出并返回退出码 0 表示通过）
./NeoBPSys.AwAUI --self-test

# 离屏/隔离窗口烟雾测试（不会连接外部比赛、OBS 或游戏）
./NeoBPSys.AwAUI --capture-test --page home
```

仓库内还包含针对本次界面与导览修复的隔离断言脚本（仅在显式传入指定 `--page` 时执行，正常双击启动完全不会触发）：

- 界面布局回归（侧栏开合、前台卡片、编辑器标题栏、贡献者顺序与对齐等 62 项断言）：
  `--capture-test --page shell-polish-proof`（环境变量 `NEOBP_SHELL_POLISH_ROOT` 指向全新输出目录）
- 导览点击回归（设置队名输入与确认、开始对局引导按钮真实指针点击共 13 项断言）：
  `--capture-test --page team-name-tour-proof`（环境变量 `NEOBP_TEAM_TOUR_ROOT` 指向全新输出目录）

详细的逐文件源码审计矩阵位于 [`design/core-migration-matrix.md`](design/core-migration-matrix.md)、[`design/core-migration-matrix.tsv`](design/core-migration-matrix.tsv)、[`design/ui-migration-matrix.tsv`](design/ui-migration-matrix.tsv) 与 [`design/smartbp-migration-matrix.tsv`](design/smartbp-migration-matrix.tsv)。

---

## 项目结构

```text
NeoBPSys.AwAUI/
├── NeoBPSys.AwAUI.csproj          # 主程序入口（Native AOT，net10.0）
├── Program.cs                     # 启动入口、命令行自检与隔离测试分发
├── NuGet.Config                   # 统一 NuGet 源（nuget.org + 仓库内 vendor/local-feed）
├── Core/                          # 领域模型、对局状态机、计分、导播规则、导览目录与本地化服务
├── UI/                            # AwAUI 原生页面、侧栏外壳、导览运行器、布局设计器与设置页
├── Frontend/                      # 前台窗口渲染、行为图解释器、V3 布局解析与包管理
├── Ocr/                           # SmartBP 识别核心、WGC 捕获子进程与 RapidOCR 探针
├── Plugins/
│   ├── GameStopwatch/             # 静态内置导播计时模块
│   ├── MotionStudio/              # 静态内置动效与动画编辑模块
│   ├── Viewer3D/                  # 3D 角色查看器与 Web 资源
│   └── WebRenderer/               # Web 推流边车（WebBridge IPC + ASP.NET Core AOT + React 前端）
├── ReleaseAssets/                 # 已纳入版本控制的运行必需素材（字体、立绘、Locales、GameRule.json、7Zip）
├── Brand/                         # 新标识 Logo（NeoBP.png/svg/ico）与作者头像资源
├── vendor/local-feed/             # 本地 FluentUI 预览版 NuGet 包源
├── docs/images/                   # README 预览截图
└── .github/workflows/release.yml  # 跨平台 Native AOT 构建与 Release 发布工作流
```

> **关于扩展模块的说明**：根据原迁移需求，旧版的第三方动态外部插件 ABI 与插件市场加载已剔除，不再兼容旧版动态插件包；WebRenderer、OCR、计时器与动效核心能力均以静态内置模块方式保留。

---

## 持续集成与自动发布

工作流文件：[`.github/workflows/release.yml`](.github/workflows/release.yml)

**触发方式**：
1. 推送匹配 `v*` 的 Git 标签（例如 `git tag v0.1.0 && git push origin v0.1.0`）自动触发；
2. 在 GitHub Actions 页面选择 **Cross-platform AOT Release → Run workflow** 手动触发，并填写目标 Release 标签名。

**构建矩阵与产物**：
- `windows-latest` → `win-x64`（`NeoBPSys.AwAUI-win-x64.zip`）：自动执行 RapidOCR SHA-256 负载校验脚本、编译 WGC 捕获宿主，并在打包前于干净云端环境运行 `--self-test` 冒烟测试，通过后上传产物。
- `macos-15` → `osx-arm64`（`NeoBPSys.AwAUI-osx-arm64.tar.gz`）
- `macos-15-intel` → `osx-x64`（`NeoBPSys.AwAUI-osx-x64.tar.gz`）
- `ubuntu-latest` → `linux-x64`（`NeoBPSys.AwAUI-linux-x64.tar.gz`）

四个平台全部编译成功后，`release` 任务会自动汇总并创建/更新对应标签的 **GitHub Release**（不使用 workflow artifacts 作为最终交付，而是直接发布 Release 附件）。手动触发时还支持通过 `platforms` 参数仅重跑指定平台（例如 `osx-arm64`），仅重新上传对应平台的 Release 附件，不影响其他平台已发布的产物。

---

## 数据目录与原版隔离

- 本版本使用独立的应用数据标识 `NeoBPSys.AwAUI`（例如 Windows 下为 `%APPDATA%\NeoBPSys.AwAUI`），与原版 `%APPDATA%\neo-bpsys-wpf` 完全隔离，**绝不覆盖或删除原版配置与比赛记录**。
- 首次启动时，若检测到本机存在原版旧数据，程序会按 `InitializeClassicStartup` 流程执行旧用户配置/布局导入迁移（详见 [`design/LegacyUserDataMigration.md`](design/LegacyUserDataMigration.md)）。该过程只读取原版数据作为来源，导入后的修改写入本软件自己的独立目录。
- 支持显式导入用户选定的 JSON 队伍/对局文件及前台布局包；临时提示、日志与前台输出目录可在“设置 → 快捷入口”中查看。
- 在未配置可信的独立更新源时，“检查更新”不会自动下载或安装任何外部包。

---

## 迁移状态与已知边界

本项目遵循诚实交付原则，区分“代码已迁移/隔离测试通过”与“全场景实机验收完成”：

- **已通过验证的部分**：核心业务逻辑单元/领域动作回归、原 V3 布局解析与包编辑测试、WebRenderer 本地 HTTP/WS/NamedPipe IPC 回归、SmartBP 窗口识别稳定性测试，以及本版修复的界面与导览交互回归（IL 与 Windows Native AOT 双重通过）。
- **仍需实机与场景验证的部分**：
  - 前台视觉的逐像素一致性、高分屏 DPI 极端缩放及真实直播链路（OBS / 局域网多客户端拉流与断线重连）未声明已全部像素级验收；
  - SmartBP OCR 在复杂游戏光照、非标准分辨率与极小字体样本下仍可能出现漏识别，所有自动识别结果均只填入 `Pending` 待确认槽，需人工核对；
  - macOS / Linux 为跨平台重构新增支持，窗口系统渲染、字体回退与原生窗口行为仍需各平台真机长期使用反馈；
  - 旧版动态第三方插件与原版 WPF 增量更新包不适用于本版本，请勿直接混用。

欢迎通过 GitHub Issues 提交问题反馈（建议附操作系统版本、芯片架构、复现步骤与日志）。

---

## 作者与鸣谢

### 软件作者（本版）
- **哈基毅力**（[@luolangaga](https://github.com/luolangaga)）—— 软件作者 · AwAUI 原生移植与维护

### 贡献者名单（与程序内“设置 → 贡献者名单”一致）
| 成员 | 贡献说明 |
| --- | --- |
| **哈基毅力** | 软件作者 · AwAUI 原生移植与维护 |
| **零风PLFJY** | 原作者 · 软件主要作者 |
| **Zack** | 测试 · 对局引导 · 多语言 · 使用文档 |
| **天启** | 插件系统 |
| **张之律** | 提供了 2025 秋季赛规则软件 1.3 版本的 UI |
| **tp** | 提供了 2.0 版本的默认 UI |

- **原版仓库与文档**：[PLFJY/neo-bpsys-wpf](https://github.com/PLFJY/neo-bpsys-wpf/) · [docs.bpsys.plfjy.top](https://docs.bpsys.plfjy.top/)
- **原作者公开联系方式**：QQ `3424127335` · 原版软件反馈群 `175741665`（涉及原版 WPF 的问题也可在原仓库反馈）
- **赞助说明**：本软件与原版均为开源免费软件。应用内“赞助渠道”页展示的是**原项目作者公开的原版赞助渠道**，完全自愿，用于支持原作者持续开发与维护。
- **底层技术栈**： [.NET 10](https://dotnet.microsoft.com/) · AwAUI · AwA FluentUI · SkiaSharp · RapidOCR · Tesseract / Leptonica · React（WebRenderer 前端）。第三方许可详见 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) 及 `Ocr/Runtime` 内的许可证文件。

---

## 开源许可

本项目遵循 **[GNU General Public License v3.0 (GPL-3.0)](LICENSE)** 开源许可发布，继承自原项目 `neo-bpsys-wpf`。

任何分发、修改或衍生作品均须遵守 GPL-3.0 条款（包括保留版权声明与许可证文本、向接收者提供对应源代码等义务）。详见 [`LICENSE`](LICENSE) 与 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。
