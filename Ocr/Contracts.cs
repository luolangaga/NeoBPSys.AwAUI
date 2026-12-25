// Original GPL-3.0 data contracts, isolated from WPF.
using System.Text.Json.Serialization;
namespace NeoBPSys.AwAUI.Ocr;
public enum SmartBpRecognitionRegion
{
    /// <summary>BP 阶段标题区域。</summary>
    PhaseTop,
    /// <summary>顶部中间角色 BP 生命周期/状态区域。</summary>
    TopCenterStatus,
    /// <summary>绝对左上角全局游戏状态区域。</summary>
    TopLeftStatus,
    /// <summary>左侧上方 BP 内容区域。</summary>
    LeftTop,
    /// <summary>右侧上方 BP 内容区域。</summary>
    RightTop,
    /// <summary>左侧下方 BP 内容区域。</summary>
    LeftBottom,
    /// <summary>右侧下方 BP 内容区域。</summary>
    RightBottom
}

public sealed class SmartBpRecognitionRegionRect
{
    /// <summary>获取或设置归一化左坐标。</summary>
    public double X { get; set; }
    /// <summary>获取或设置归一化上坐标。</summary>
    public double Y { get; set; }
    /// <summary>获取或设置归一化宽度。</summary>
    public double Width { get; set; }
    /// <summary>获取或设置归一化高度。</summary>
    public double Height { get; set; }
}

public sealed class SmartBpRecognitionLayoutProfile
{
    /// <summary>获取或设置 schema 版本。</summary>
    public int SchemaVersion { get; set; } = 1;
    /// <summary>获取或设置配置档标识。</summary>
    public string Id { get; set; } = "idv-default-16x9";
    /// <summary>获取或设置基础宽高比标签。</summary>
    public string BaseAspectRatio { get; set; } = "16:9";
    /// <summary>获取或设置按 JSON 标识索引的归一化区域。</summary>
    public Dictionary<string, SmartBpRecognitionRegionRect> Regions { get; set; } = [];
    /// <summary>获取该配置档的运行时来源，用于裁剪诊断。</summary>
    [JsonIgnore]
    public string RuntimeSource { get; set; } = "default";
}

public sealed class SmartBpPhaseRecognitionResult
{
    /// <summary>获取或设置检测到的中文 BP 阶段。</summary>
    [JsonPropertyName("phase")] public string Phase { get; set; } = "未知";
}

public sealed class SmartBpBusinessStateRecognitionResult
{
    /// <summary>获取或设置检测到的 BP 阶段。</summary>
    [JsonPropertyName("phase")] public string Phase { get; set; } = "未知";
    /// <summary>获取或设置求生者禁用槽位。</summary>
    [JsonPropertyName("banned_sur")] public List<SmartBpRecognizedCharacterSlot> BannedSur { get; set; } = [];
    /// <summary>获取或设置监管者禁用槽位。</summary>
    [JsonPropertyName("banned_hun")] public List<SmartBpRecognizedCharacterSlot> BannedHun { get; set; } = [];
    /// <summary>获取或设置求生者选择或分配槽位。</summary>
    [JsonPropertyName("picked_sur")] public List<SmartBpRecognizedPlayerCharacterSlot> PickedSur { get; set; } = [];
    /// <summary>获取或设置监管者选择槽位。</summary>
    [JsonPropertyName("picked_hun")] public SmartBpRecognizedPlayerCharacterSlot PickedHun { get; set; } = new();
    /// <summary>
    /// 获取或设置求生者分配阶段识别到的视觉槽位证据。
    /// 仅在求生者选择锁定后使用，按 player_id 匹配内部玩家位置，不再按视觉槽位索引直接覆盖内部状态。
    /// </summary>
    [JsonIgnore] public List<SmartBpRecognizedPlayerCharacterSlot> DistributionEvidence { get; set; } = [];
}

public class SmartBpRecognizedCharacterSlot
{
    /// <summary>获取或设置视觉槽位索引。</summary>
    [JsonPropertyName("index")] public int Index { get; set; }
    /// <summary>获取或设置模型原始角色名称或“未选择”。</summary>
    [JsonPropertyName("character_name")] public string CharacterName { get; set; } = "未选择";
    /// <summary>获取或设置当前帧对该视觉槽位的证据状态。</summary>
    [JsonIgnore] public SmartBpRecognizedSlotState SlotState { get; set; } = SmartBpRecognizedSlotState.Unknown;
    /// <summary>获取或设置本地 OCR 匹配置信度；模型 JSON 不序列化该元数据。</summary>
    [JsonIgnore] public double RecognitionConfidence { get; set; }
    /// <summary>获取或设置本地 OCR 匹配是否可安全自动应用。</summary>
    [JsonIgnore] public bool IsAutoApplySafe { get; set; }
    /// <summary>获取或设置 OCR 匹配诊断原因。</summary>
    [JsonIgnore] public string? RecognitionReason { get; set; }
    /// <summary>获取或设置 OCR 文本框在裁剪区域局部坐标中的位置。</summary>
    [JsonIgnore] public Rect? BoundingBox { get; set; }
}

public sealed class SmartBpRecognizedPlayerCharacterSlot : SmartBpRecognizedCharacterSlot
{
    /// <summary>获取或设置可见玩家 ID（如果存在）。</summary>
    [JsonPropertyName("player_id")] public string? PlayerId { get; set; }
}

public sealed class SmartBpFocusedBusinessExtractionResult
{
    /// <summary>获取或设置选择该聚焦区域的阶段。</summary>
    [JsonPropertyName("phase")] public string Phase { get; set; } = "未知";
    /// <summary>获取或设置目标业务字段。</summary>
    [JsonPropertyName("target_field")] public string TargetField { get; set; } = "";
    /// <summary>获取或设置禁用或求生者选择区域的聚焦槽位。</summary>
    [JsonPropertyName("slots")] public List<SmartBpRecognizedPlayerCharacterSlot> Slots { get; set; } = [];
    /// <summary>获取或设置聚焦监管者选择槽位。</summary>
    [JsonPropertyName("picked_hun")] public SmartBpRecognizedPlayerCharacterSlot? PickedHun { get; set; }
}

public enum SmartBpRecognizedSlotState
{
    /// <summary>裁剪图明确显示该槽位已有选中角色。</summary>
    Selected,
    /// <summary>裁剪图明确显示该槽位为空或未选择。</summary>
    Empty,
    /// <summary>裁剪图不够可靠，本地合并应保留先前状态。</summary>
    Unknown
}

public sealed class SmartBpOcrParsedRegionResult
{
    /// <summary>获取解析出的业务结果。</summary>
    public SmartBpFocusedBusinessExtractionResult Result { get; init; } = new();
    /// <summary>获取解析器和名称解析器诊断信息。</summary>
    public IReadOnlyList<string> Diagnostics { get; init; } = [];
    /// <summary>获取是否仍有必需角色槽位未解析。</summary>
    public bool HasCriticalUnresolvedField { get; init; }
    /// <summary>获取所有已解析槽位是否都可安全自动应用。</summary>
    public bool IsAutoApplySafe { get; init; }
}

public enum SmartBpPickedSurOcrParseMode
{
    /// <summary>全局业务快照：不依赖当前阶段或 Guidance 动作，从完整画面中解析角色、选手 ID，并忽略天赋等附加行。</summary>
    GlobalSnapshot,
    /// <summary>求生者选择角色阶段：character row + player-id row，无 talent 行。</summary>
    PickSur,
    /// <summary>角色分配阶段：character row + player-id row，后续行为 talent。</summary>
    DistributeChara,
    /// <summary>求生者天赋阶段：character row + player-id row + talent/extra 行。</summary>
    SurvivorTalent,
    /// <summary>未知模式，回退到旧行为（物理行索引语义）。</summary>
    Unknown
}

public sealed class SmartBpOcrFieldParseContext
{
    /// <summary>获取或设置权威识别阶段名。</summary>
    public string AuthoritativePhase { get; init; } = "未知";

    /// <summary>获取或设置当前 GameGuidance 动作（若已启动）。</summary>
    public GameAction? CurrentGuidanceAction { get; init; }

    /// <summary>获取或设置求生者选择是否已锁定。</summary>
    public bool SurvivorPickLocked { get; init; }

    /// <summary>获取或设置是否为自动识别模式。</summary>
    public bool IsAutomaticMode { get; init; }

    /// <summary>获取或设置是否按全局业务快照解析全部字段；该模式不使用当前阶段或 Guidance 动作裁剪字段语义。</summary>
    public bool IsGlobalSnapshot { get; init; }

    /// <summary>从上下文解析 picked_sur 解析模式。</summary>
    /// <returns>解析模式。</returns>
    public SmartBpPickedSurOcrParseMode ResolvePickedSurParseMode()
    {
        if (IsGlobalSnapshot)
            return SmartBpPickedSurOcrParseMode.GlobalSnapshot;
        if (CurrentGuidanceAction == GameAction.PickSur && !SurvivorPickLocked)
            return SmartBpPickedSurOcrParseMode.PickSur;
        if (CurrentGuidanceAction == GameAction.DistributeChara || SurvivorPickLocked)
            return SmartBpPickedSurOcrParseMode.DistributeChara;
        if (CurrentGuidanceAction == GameAction.PickSurTalent)
            return SmartBpPickedSurOcrParseMode.SurvivorTalent;

        // 无 guidance 动作时，按权威阶段名判断。
        return AuthoritativePhase switch
        {
            "选择求生者" or "求生者选择角色中" when !SurvivorPickLocked => SmartBpPickedSurOcrParseMode.PickSur,
            "求生者选择天赋中" => SmartBpPickedSurOcrParseMode.SurvivorTalent,
            "选择监管者" or "监管者选择天赋中" or "天赋已锁定" => SmartBpPickedSurOcrParseMode.DistributeChara,
            _ => SmartBpPickedSurOcrParseMode.Unknown
        };
    }
}

public sealed record SmartBpNormalizedCharacter(string? RawCharacterName, string? ResolvedCharacterName,
    Camp Camp, int SlotIndex, double Confidence, IReadOnlyList<string> Warnings,
    string MatchMode = "none", bool IsAutoApplySafe = false, string? RecognitionReason = null);

public enum Camp
{
    /// <summary>求生者阵营</summary>
    Sur,
    /// <summary>监管者阵营</summary>
    Hun,
}

public enum GameAction
{
    /// <summary>空（默认值）</summary>
    None,
    /// <summary>Ban地图</summary>
    BanMap,
    /// <summary>选择地图</summary>
    PickMap,
    /// <summary>选择阵营</summary>
    PickCamp,
    /// <summary>Ban求生者</summary>
    BanSur,
    /// <summary>Ban监管者</summary>
    BanHun,
    /// <summary>选择求生者</summary>
    PickSur,
    /// <summary>选择监管者</summary>
    PickHun,
    /// <summary>求生者选择天赋</summary>
    PickSurTalent,
    /// <summary>监管者选择天赋</summary>
    PickHunTalent,
    /// <summary>分配角色</summary>
    DistributeChara,
    /// <summary>结束引导</summary>
    EndGuidance
}

public sealed record OcrTextLine(
    string Text,
    double Confidence,
    Rect BoundingBox,
    double CenterX,
    double CenterY,
    string? Provider = null);

public sealed record OcrTextBlockResult(IReadOnlyList<OcrTextLine> Lines, string FullText, string? Provider = null)
{
    /// <summary>
    /// 空 OCR 文本块结果。
    /// </summary>
    public static OcrTextBlockResult Empty { get; } = new([], string.Empty);
}

public sealed record OcrSingleTextResult(string Text, double Confidence, string Provider);

public sealed record GameDataTableLayout(
    IReadOnlyList<double> RowCenters,
    IReadOnlyList<double> ColumnCenters,
    Rect NumericGridBounds,
    double EstimatedRowHeight,
    double EstimatedColumnWidth);
internal static class PostGameOcrThresholds
{
    /// <summary>
    /// 第一变体提前结束接受的极高置信度阈值。仅在文本为干净纯数字、无尾随噪声、
    /// 且数值符合该统计列允许范围时才允许第一变体单独结束。
    /// </summary>
    public const double FirstVariantEarlyAcceptConfidence = 0.97;

    /// <summary>
    /// 单一干净数字候选被接受所需的最低置信度（无第二票支持时）。
    /// </summary>
    public const double SingleVariantMinimumConfidence = 0.88;

    /// <summary>即使有多变体投票，干净数字候选也必须达到的最低置信度。</summary>
    public const double SupportedVariantMinimumConfidence = 0.5;

    /// <summary>数字网格整块二次 OCR 最多生成的变体数（original/clahe，必要时 +binary）。</summary>
    public const int MaxNumericGridVariants = 3;

    /// <summary>数字网格上采样的默认缩放倍数。</summary>
    public const double NumericGridUpscaleFactor = 2d;

    /// <summary>合并 OCR 文本行时判断同位置重复的中心点像素容差。</summary>
    public const double MergePositionTolerancePx = 12d;
}
public readonly record struct Rect(int X, int Y, int Width, int Height) { public int Left=>X; public int Top=>Y; public int Right=>X+Width; public int Bottom=>Y+Height; public bool Contains(int x,int y)=>x>=Left&&x<Right&&y>=Top&&y<Bottom; }
