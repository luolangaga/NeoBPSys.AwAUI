# Neo BP System · AwAUI Native AOT 迁移
这是独立的原版迁移开发工程，不会修改原版安装或比赛记录。原始项目：
https://github.com/PLFJY/neo-bpsys-wpf/ ，锁定提交 `27d200c337f938e8930b343eb35ee2c12aa6bc7f`，GPL-3.0 及原作者声明保留。请阅读 LICENSE 与 THIRD-PARTY-NOTICES.md。

## 开发构建
- Windows x64 / .NET 10 目标；已用本机 .NET SDK 11.0.101 生成 .NET 10 Native AOT。
- 本地组件库来源：`D:\AwA.FluentUI` 实际当前源码的只读快照 `vendor/AwA.FluentUI-source`，HEAD 1c0598d219a06909b938a96c8c9e7110258cb408，包含当时未提交的源代码改动。精确快照清单在 design/fluent-source-*.txt，独立本地 NuGet 包 `0.1.0-preview.4-local.20261225`，SHA256 `EC390CBF3E0F70EE3473DD7D0B51BAEF24D0734A548BC3DB5C7584A2DB11EF17`，不从网络替代本机库。
- `reference/` 是上述原版锁定克隆，未将其编入本迁移 Git；如果复制项目到新环境，需克隆相同提交到 reference 后构建。
- `dotnet build NeoBPSys.AwAUI.csproj -c Release -p:PublishAot=false` 编译检查。
- `dotnet publish NeoBPSys.AwAUI.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish` 发布独立 Native AOT。需先在 Plugins/WebRenderer 中构建原版 React 和 AOT 服务，完整 WebRenderer 发布输出复制到主程序；详细测试在该模块目录。
- OCR 原生 Tesseract/Leptonica 和 chi_sim/eng 模型在 Ocr/Runtime（另附许可）；仅用户明确选择的窗口可连续 OCR，不使用任意屏幕截图替代，最小化或句柄身份改变时拒绝继续。
- 动态外部插件加载/市场根据委托方明确要求删除，WebRenderer/OCR 核心功能保留为静态内置模块。

## 当前迁移状态
源代码优先迁移阶段；状态不能等同于全部功能已经实机验收。
| 原版功能 | 迁移模块 | 当前证明与限制 |
|---|---|---|
| 队伍、阵营换边、角色、地图BP、全局禁选、本局显式空槽 | Core、UI/BpPages.cs、MatchDataPages | 真实原版核心 Windows AOT 测试 38/38；UI 逐项实机、极端比赛边界仍待 |
| BO3/BO5 与自由局计分、历史文件、天赋及赛后数据 | Core/Services、MatchDataPages、ClassicModePages | 26/26 UI领域动作回归；经典窗口和真正完整流程仍待 |
| GameRule.json 导播计时与步骤 | PortableSharedDataService、PortableGameGuidanceService | 真实源规则、状态与导航接入；完整比赛端到端仍待 |
| 原版8种前台窗口、V3 layout和原图 | Frontend、FrontedEditorPage、FrontedBindingsExtensions | 原版 41/41解析/包编辑测试；精确像素、DPI和实时动画仍需实机 |
| 原版三套前台行为图 | FrontedBehaviorRuntime + 原生视觉适配、WebStreamPage | 解释器 Windows AOT 15/15；真正视觉/重连仍待 |
| 前台布局自定义、资源、保存、V3 bpui import/export | FrontedDesignerDocument / FrontedPackage / FrontedEditorPage | 已接原生编辑器，legacy真实8布局转译、原版221映射，38/38；8/8实际包导入；完整绑定/行为图编辑器还未最终验收 |
| WebRenderer | Plugins/WebRenderer + WebStreamPage | 19/19 Native AOT HTTP/WS/IPC，75/75原React，22/22真实Core+sidecar端到端；8套原版布局、13张图片真实加载；未做真实OBS/LAN |
| SmartBP 与赛后OCR | Ocr/、SmartBpPage | Windows Native AOT 窗口/稳定性40/40，真实引擎40/42，两个模型样本固定槽漏识别；自动三帧一致只填Pending，合成离屏窗口，未操作真实比赛 |
| 多语言、配置、主题、经典模式 | AppLocale、FrontAndSettings、ClassicModePages | 复用原版 resx 与本机 FluentUI；所有文本/主题/字体界面验收待做 |
| 第三方动态外部插件 | 已按委托方授权剔除 | 不保留旧ABI/插件市场，不可误认为插件仍兼容 |

## 数据保护与测试
AppData 使用独立 `NeoBPSys.AwAUI`，不指向原版。只导入明确选定的 JSON 及布局包；不会覆写原文件。
内部 `--self-test` 运行已迁移的页面业务动作回归。
`--capture-test --page home` 用于独立、不激活的窗口烟雾测试，不连接外部比赛、OBS 或游戏。
尚未完整迁移/验收的功能、真实输入和媒体输出不得标记为已完成；后续应按上表逐项实机回归。



## 隔离验收及完整源审计
- 核心：design/core-migration-matrix.tsv（383个原始C#文件），含170 Core services、82 abstractions、59 host services、72 viewmodels。附 design/core-migration-matrix.md。
- 界面：design/ui-migration-matrix.tsv（原始83个XAML逐文件覆盖；没有声称逐页pixel验收通过）。
- SmartBP：design/smartbp-migration-matrix.tsv（46服务逐项标记实际覆盖和剩余差异）。
- 审计生成之后继续迁入原版公告/更新元数据15/15合成Native AOT、BPUI激活可选注册、多包创建/复制/第9自定义窗/PNG+TTF导入/导出/归档/行为编辑16/16、原始教程52包96步骤+29首启流程、七区原生区域编辑/历史佐证/源生成快照等。对应矩阵需要随验收逐次更新。
- 最新零IL告警AOT安全候选，12/12真实后台页面离屏启动并保持响应，534–936ms 为HWND就绪时间，不是渲染帧率。第一轮三页BP失败因原角色JSON字典键才是名称，已修复并重测。
- 原版本V3.2.7真实独立WPF编译+19张192DPI有效基准图：design/WpfReferenceCapture/profile-b7714d39dcfd4090a501b5435ddfde50/capture；旧AwA同尺寸实际A/B度量：design/AwAReferenceCapture/comparison-old；首轮被splash覆盖的后台截图不用作基准。最新对比正在继续。像素级尚未验收。
- 动态外部插件为明确授权删除；原WPF更新包不能作为本迁移版安装更新。未配置迁移版独立可信更新源时只显示未发布状态，不联网。


### Round 4
Source additions and tests are summarized in `design/core-migration-matrix.md` (Round 4). Safe ZIP/7z BPUI import, same-user activation, all 714 original binding leaves, drag-connect graph editor, retained character transition queue and authoritative Web reconnect, ForceSync preview/reconciliation and native tutorial spotlight are now real source modules. Their isolated regression counts do not establish complete interactive or pixel-level acceptance. Previous A/B screenshots and remaining original workflow gaps remain tracked there.

Latest review build: `artifacts/aot-review-20261225-r6/NeoBPSys.AwAUI.exe` (SHA-256 `5B988701FDB10D633CE4D7F7307D11727AF893B9E3A3847F96E5D7ECD5C77211`). Real native text input regression found in r5 has been corrected and tested in the r6 binary, including actual HWND WM_CHAR confirmation, role/SmartBP/team/statistics field entry and external prop adoption. Original live transparency via DirectComposition is now functional. See Round 6 matrix for evidence and unresolved fidelity/IME/engine constraints; this is a review build, not a full final port.
