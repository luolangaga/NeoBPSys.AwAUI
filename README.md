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
| 队伍、阵营换边、角色、地图BP、全局禁选、本局显式空槽 | Core、UI/BpPages.cs、MatchDataPages | 真实原版核心 Windows AOT 测试 36/36；UI 逐项实机、极端比赛边界仍待 |
| BO3/BO5 与自由局计分、历史文件、天赋及赛后数据 | Core/Services、MatchDataPages、ClassicModePages | 26/26 UI领域动作回归；经典窗口和真正完整流程仍待 |
| GameRule.json 导播计时与步骤 | PortableSharedDataService、PortableGameGuidanceService | 真实源规则、状态与导航接入；完整比赛端到端仍待 |
| 原版8种前台窗口、V3 layout和原图 | Frontend、FrontedEditorPage、FrontedBindingsExtensions | 原版 41/41解析/包编辑测试；精确像素、DPI和实时动画仍需实机 |
| 原版三套前台行为图 | FrontedBehaviorRuntime + 原生视觉适配、WebStreamPage | 解释器 Windows AOT 15/15；真正视觉/重连仍待 |
| 前台布局自定义、资源、保存、V3 bpui import/export | FrontedDesignerDocument / FrontedPackage / FrontedEditorPage | 已接原生编辑器，legacy旧版包迁移、完整绑定/行为图编辑器还未最终验收 |
| WebRenderer | Plugins/WebRenderer + WebStreamPage | 19/19 Native AOT HTTP/WS/IPC，75/75原React；8套原版布局、13张图片真实加载；未做真实OBS/LAN |
| SmartBP 与赛后OCR | Ocr/、SmartBpPage | Windows Native AOT 真识别39/40，画家槽漏识别；自动三帧一致只填Pending，合成离屏窗口，未操作真实比赛 |
| 多语言、配置、主题、经典模式 | AppLocale、FrontAndSettings、ClassicModePages | 复用原版 resx 与本机 FluentUI；所有文本/主题/字体界面验收待做 |
| 第三方动态外部插件 | 已按委托方授权剔除 | 不保留旧ABI/插件市场，不可误认为插件仍兼容 |

## 数据保护与测试
AppData 使用独立 `NeoBPSys.AwAUI`，不指向原版。只导入明确选定的 JSON 及布局包；不会覆写原文件。
内部 `--self-test` 运行已迁移的页面业务动作回归。
`--capture-test --page home` 用于独立、不激活的窗口烟雾测试，不连接外部比赛、OBS 或游戏。
尚未完整迁移/验收的功能、真实输入和媒体输出不得标记为已完成；后续应按上表逐项实机回归。

