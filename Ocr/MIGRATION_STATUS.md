# SmartBP 静态 OCR 模块迁移记录

原版：PLFJY/neo-bpsys-wpf commit 27d200c337f938e8930b343eb35ee2c12aa6bc7f，GPL-3.0。
本目录不依赖 WPF、OpenCV WPF Extensions 或运行时托管插件扫描；原版角色表与 16:9 区域配置嵌入库。Windows 发布需要随产品确定合法分发的可信 Tesseract 5.x 原生 DLL（及依赖）与 chi_sim/eng 模型；目前使用显式本地路径，不下载未知二进制文件。Linux 实验依赖系统 Tesseract 5.3。不能把已编译托管库等同于 Windows Native AOT 端到端验收。

## 原版服务迁移矩阵（按文件）

| 原版服务 | 当前状态与实现 |
| --- | --- |
| GameDataCellOcrCandidateSelector | 原算法迁移，数值候选筛选 |
| GameDataCellVisualAnalyzer | 未移植 OpenCV 视觉网格/形状分析 |
| GameDataTableOcrParser | 原算法迁移，几何行/列绑定 |
| OcrService | 新 ILocalOcr 统一接口 |
| PaddleOcrProvider.Downloads | 未移植 Paddle 模型下载 |
| PaddleOcrProvider.Helpers | 未移植 |
| PaddleOcrProvider.Loading | 未移植 |
| PaddleOcrProvider.ModelManagement | 未移植 |
| PaddleOcrProvider.Recognition | 未移植 |
| PaddleOcrProvider.Recovery | 未移植 |
| PostGameOcrEngine | 部分移植：原 ROI 0–85% 与全屏回退，原表格解析；未做多预处理格重建 |
| PostGameOcrModels | 必要模型/阈值/几何数据契约迁移 |
| RapidOcrNetProvider | 未移植 RapidOCR 托管 SDK |
| SelectedOcrService | 部分：显式配置 Tesseract |
| SmartBpOcrModelRegistry | 部分：显式本地 tessdata 校验 |
| SmartBpParallelDownload | 未移植并行模型下载 |
| SmartBpSceneDefinitionBase | 未移植场景描述框架 |
| SmartBpService | 部分：静态 OCR 服务、显式图像采集、原版阶段和区域解析 |
| TesseractOcrProvider | 替换为原生 Tesseract C API，实际执行 |
| RapidOcrModelServices | 未移植 |
| RecognitionServices | 部分：可移植 OCR 契约、显式图像源 |
| SmartBpAutoRecognitionCoordinator | 未移植连续识别协调器 |
| SmartBpAutomaticMapping | 部分：UI 逐候选确认，固定槽映射；未移植自动 BP 编排 |
| SmartBpAutomaticParser | 部分：阶段与区域解析，未迁移整个自动编排 |
| SmartBpBusinessStateFormatter | 未移植统一快照导出 |
| SmartBpBusinessStateParser | 部分：空槽语义移植 |
| SmartBpCandidateOperationBuilder | 部分：候选项仅显式导播确认 |
| SmartBpCatchUpTriggerEvaluator | 未移植补帧触发器 |
| SmartBpDebugLog | 部分：保留原解析诊断和真实证据 |
| SmartBpDetectedOperationApplier | 部分：明确候选调用主程序 BanCommit/PickCommit |
| SmartBpHistoricalFrameReviewService | 未移植历史帧审阅 |
| SmartBpLifecycleStatusDetector | 未移植生命周期识别 |
| SmartBpOcrBpRecognitionService | 部分：七区坐标裁剪、OCR 输入、固定槽解析；缺少连续帧和多引擎 |
| SmartBpOcrContactSheetBuilder | 未移植拼接板 |
| SmartBpOcrContactSheetMapper | 未移植拼接板坐标恢复 |
| SmartBpOcrPhaseClassifier | 原算法移植，阶段关键词 + 位置 |
| SmartBpOcrRegionParser | 原算法移植，固定槽、角色/选手匹配、空槽/冲突防护 |
| SmartBpOcrSnapshotDeltaRecognitionService | 未移植快照增量 |
| SmartBpPostBpStatusDetector | 未移植 BP 后状态检测 |
| SmartBpProgressServices | 未移植原自动进程 |
| SmartBpRecognitionDebugMode | 部分：展示 OCR 原始证据 |
| SmartBpRecognitionSettingsService | 部分：会话中的显式模型/库/语言配置 |
| SmartBpReconciliationService | 未移植时间序列 reconciliation |
| SmartBpRegionSnapshotServices | 未移植变化检测与缓存 |
| SmartBpSceneGateService | 未移植场景 gate |
| TesseractDataAssetManager | 部分：静态本地模型文件验证，无自动下载 |

## 验收边界

- 支持本地显式选择 PNG/BMP 文件，真实引擎识别、七区 BP、赛后表格识别、原业务代码逐候选提交。
- 未接入窗口实时采集、持续自动驾驶、历史回溯及所有多引擎设置；没有触碰用户桌面、真实赛事或直播。
- 缺失、歧义、低置信度不自动写入。对局对象改变时拒绝旧识别结果。
- 构建与实际识别结果见父任务验收报告，不虚构任何截图/识别值。

## Windows 追加验证

- 新增 ExplicitWindowFrameSource：显式窗口选择，Win32 PrintWindow 客户区捕获，不读取整个桌面。每帧检查 HWND 可见、非最小化、PID/TID/标题一致；空白图停止。不支持 PrintWindow 的真实游戏需后续 WGC 后端，未访问实际游戏。
- 新增连续监视 UI，单一识别循环、未变化帧跳过、1.5 秒间隔，显式停止。仅预览并人工确认候选，未宣称原版全自动 BP 编排已移植。
- Windows x64 Native AOT 独立 fixture 发布成功。原算法 17 项 + 自有合成离屏窗口 640×360 灰度捕获及改名身份拒绝二项，19/19 通过。未运行用户窗口采集。实际原生引擎本机需部署可信 Tesseract DLL/模型；Linux 真引擎初次 21/22，后续两项改进需重新核对。

## 第二阶段：真实引擎、自动 BP 与 WGC

- 已将与原版同版本的 NuGet Tesseract 5.2.0 原生 x64 运行库（未采用含托管反射的包装层）、Leptonica 与 chi_sim/eng fast 模型作为 Runtime 内容复制到输出/发布，包含 SHA256 来源核对、Apache2、Leptonica 与模型声明。需要 Windows VC++ Runtime，不静默装系统依赖；公开分发前仍应复核原生二进制全部静态库声明。
- Windows x64 Native AOT fixture 已从发布目录的 OcrRuntime 实际加载该原生 DLL 与模型，并输出真实中文 OCR；赛后测试五行、25/25 数值准确。两个合成 BP 样本各有一个角色漏报但均获得正确阶段：总 40/42，不隐藏失败。原版 5 张截图已真实执行 OCR，其中部分阶段误报等待中，仍需要真实赛事验证和模型校准。
- 优先使用真实 Windows.Graphics.Capture + D3D11 静态 WinRT Native AOT helper（约 4 MB）；不依赖 SharpDX/WPF。持久化会话只采明确选定 HWND，每个新帧重复验证 PID/TID/标题，系统采集提示保留，窗口最小化/关闭/身份变化时终止；无新帧不重复旧证据，尺寸变化重建 frame pool；请求超时后终止自有 helper，不捕整个桌面。兼容模式为 PrintWindow 指定客户区且拒绝空白。
- 原生 fixture 最新 40/40（另独立于真实 OCR 模型回归）：17 原解析/数值；18 多帧、阶段判断、漏报/误报/重复、不能跨阶段写入；5 自有合成离屏 HWND 的 PrintWindow/WGC 实捕、无新帧拒绝及两路身份变化拒绝。未捕获用户实际游戏或其他窗口。
- BpStableEvidenceTracker 采用原版阶段规则的关键优先级：前置大厅/规则/过场阻断，局内/选区/加载停止，未知阶段不写入，当前可见阶段限制对应槽。仅在明确启用后使用连续三帧高置信度匹配，原生 OCR 置信度与词库匹配置信度取低值；只有 Pending 空槽自动填入，已提交数据、显式空禁用、低置信度/未选择/歧义不清除、不覆盖，绝不因 OCR 切局；原生 UI 手动确认及撤销最后自动填充。
- OCR UI 采用宿主同一 Character 解析服务，中文 canonical 在中/英/日界面统一实际角色对象，Core fixture 验证，反阵营拒绝。

仍未移植原自动 BP 全部 catch-up/历史帧/reconciliation/生命周期流程、区域变化快照优化、OpenCV 多变体网格、Rapid/Paddle 模型下载管理；不宣称原版所有识别引擎和高级调试协议全等。真实游戏 WGC/直播运行场景未验证，仅实验数据和自有窗口。

## 第三阶段：历史/区域编辑/业务快照及原算法追加迁移
- design/smartbp-migration-matrix.tsv 已逐项记录原版46个 Service；后续新增实际实现以该表为准。
- 原版历史回看、catch-up 的安全子集：16帧/32MB 会话有界缓存，旧灰度内存预览，不落盘；依据实际宿主Guidance步骤、前序 Pending 槽及三个连续历史高可信帧补填；更新的当前帧明确角色/空位优先，冲突不补。可选自动同步仅移动引导步骤且须前序提交完成，不切换比赛轮次。
- 七区域编辑器：显式选本地 PNG/BMP，拖动/缩放/精确百分比、原版兼容 JSON 导入另存（拒绝覆写），默认配置须用户确认，当前识别会话冻结配置；接入单图和持续OCR。真实拼接板测试可用所选图像。
- 原版 lifecycle / postBP 纯文本算法和 contact sheet 原版几何完整迁入，区域级SHA256缓存；固定4/2/4/1槽业务快照与原格式 source-generated AOT 解析、查看/导入/导出，不含原始像素，导入数据不可信作实时OCR。
- 赛后视觉分析已改写纯灰度原版阈值/连通域/闭运算，形态候选不能独立写入；缺失数值格三种真实OCR变体，只有原候选选择器确认才补且不覆盖原值。
- 最新独立 Native AOT 54/54 已实际通过；再新增形态测试后 managed 57/57。主 UI 截图、鼠标拖放与真实游戏尚由主工程逐项验收。历史原代表帧二次 OCR / 强制重新协调 / 全量 Paddle 与 Rapid 多模型管理仍未完全等价。

## 第四阶段：原版强制同步、分配身份、采集预览及输入修复

- BpForceSyncPlanner + SmartBpForceSyncPage：原版阶段到 BanSur/BanHun/PickSur/PickHun/DistributeChara/PickSurTalent/PickHunTalent 映射，原 BanSur→BanHun→PickSur→PickHun 操作顺序，原显式空须先前已完成工作流位置，未知不自动清除。已提交角色纠正仅明确确认批量计划；强制同步预览冻结目标对局 GUID、比赛进程、队伍与成员、指导、槽位状态/角色、现场证据及全局禁用记录。执行过程中按实际核心服务逐步校验，取消/前提变化立即停止，有条件整批撤销，禁止覆盖别的比赛。原 CharacterTransitionQueue manual sync 抑制中间动画，呈现最终变化；普通自动 pick 使用原保留动画队列。
- 角色分配锁定阶段需要真实 OCR 玩家ID 唯一匹配内部玩家，支持明确预览交换；三帧自动也必须玩家身份稳定，低可信/无ID的视觉位置不直接回填已锁定 Pick。原强制同步 replay NativeAOT 72/72 实际通过（含15项新回放断言）；之后加固的 UI/ID 需总工程编译验收。
- 原版 ProductTour SmartBP 模型管理/捕获选择/开始捕获/预览/停止/完整BP流程与区域编辑相关真实目标 ID 已绑实际控件。选定窗口捕获、灰度内存实时预览与完整识别分离，页面快捷键 Ctrl+Alt+P/B/S/R 不注册系统全局热键。历史原始帧有界缓冲，可明确点击真实重识别，永不把旧历史结果冒充实时证据。
- RapidOcrNet 4.2.0 本机可信包内 Latin 模型独立 Native AOT 试验：初始化251ms，检测生成英文表格933ms，五位玩家/25个值实际全部识别。已写 NativeRapidOcr CPU 侧车、模型 SHA256 清单和可选供应商UI；默认Tesseract，Latin仅用于英文/数字赛后，中文BP需已验证原版中文模型。新二进制管道完整实现后尚未实测，当前按指示优先修输入。Paddle/CUDA依赖和许可具体问题见 design/smartbp-ocr-provider-dependencies.md。
- 所有 SmartBP 10 个 TextBox 通过宿主 Field 控件真实TextChanged写回与非Reactive草稿，避免每字重绘全页；SmartBpInputProof.cs 是仅启动 offscreen --capture-test 的10项实际焦点/DispatchTextInput双击键回归，主工程统一运行，不动用户实际窗口。

## RapidOCR Native AOT actual CPU protocol acceptance

Windows x64 `.NET 10` build reproduces via `powershell -File Ocr/RapidProbe/Build-RapidRuntime.ps1` (locked NuGet graph, all seven vendor/model SHA256 values independently matched against unchanged NuGet cache; only known payload copied). `RapidProbe/packages.lock.json` pins transitive package hashes, `runtime-manifest.json` pins actual runtime/model bytes. Build uses installed MSVC and SDK; full release write is local only. Runtime EXE hash from one isolated build `0F136D00D44B7A5D35DD9FE6FB5CB5CABA4E490BEF2484A6D5061FF6EECDFD49` differs from former staged `1B6DD1472E5DEF73B804A226F6C4F36D5A356ED1811CDE21F0A707A9257B85B2` due to separate build; generated executables are not source assets. No public redistribution claim; retain Apache-2.0/MIT and third-party notices; no CUDA or GPU files.

Actual `--rapid-self` isolated client fixture: Native AOT 78/78 PASS, zero IL warning/error reported; actual grayscale input via persistent binary protocol gives five Latin names plus all 25 numeric cells, first frame 1010 ms, same-frame cache 0 ms, full table 707 ms. This is synthetic CPU OCR, not gameplay. Current default engine remains Tesseract. Latin model cannot establish Chinese/Japanese OCR parity; alternative profiles require verified original model files and explicit local selection. Total staged runtime 45,294,420 bytes including current local EXE/licenses, models and the three native DLLs (43.20 MiB). Logs under `OcrVerifyArtifacts/rapid-isolated` are local test artifacts and should not be committed.
