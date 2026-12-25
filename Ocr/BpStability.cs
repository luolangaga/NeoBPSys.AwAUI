// Scene priority and Chinese stage hints adapted from upstream SmartBpSceneGateService (GPL-3.0).
namespace NeoBPSys.AwAUI.Ocr;
public enum BpGateKind { Unknown, CharacterBp, TalentRecovery, TalentLocked, Rules, Lobby, Transition, PostBp }
public sealed record BpSceneGate(BpGateKind Kind,SmartBpRecognitionRegion? EligibleRegion,bool Stop,string Reason);
public sealed record BpStableOperation(SmartBpRecognitionRegion Region,int Index,string Character,double Confidence,string Phase,string? PlayerId=null);

/// <summary>Stateful stable evidence accumulator. A new round/source needs a new tracker.
/// No empty/unknown evidence ever results in an operation. It does not switch rounds or progress.</summary>
public sealed class BpStableEvidenceTracker(int requiredFrames=3)
{
    readonly Dictionary<(SmartBpRecognitionRegion Region,int Index),(string Character,string? PlayerId,int Count)> candidates=[];
    readonly HashSet<(SmartBpRecognitionRegion Region,int Index,string Character)> emitted=[];
    string lastPhase="";
    public BpSceneGate Gate {get;private set;}=new(BpGateKind.Unknown,null,false,"No evidence");
    public static BpSceneGate Classify(SmartBpEvidence evidence)
    {
        var text=string.Join("\n",evidence.Text.Where(e=>e.Key is SmartBpRecognitionRegion.PhaseTop or SmartBpRecognitionRegion.TopCenterStatus or SmartBpRecognitionRegion.TopLeftStatus)
            .SelectMany(e=>e.Value.Lines).Where(x=>x.Confidence>=.65).Select(x=>SmartBpOcrTextResolver.NormalizeForMatch(x.Text)));
        var top=evidence.Text.Where(k=>k.Key is SmartBpRecognitionRegion.TopCenterStatus or SmartBpRecognitionRegion.TopLeftStatus).SelectMany(k=>k.Value.Lines).Where(l=>l.Confidence>=.8).ToArray();
        var lifecycle=new SmartBpLifecycleStatusDetector().Detect(top);var post=SmartBpPostBpStatusDetector.Detect(top);
        if((post.IsPostBp&&post.Score>=.90)||(lifecycle.Category==SmartBpLifecycleCategory.TransitionToAreaSelection&&lifecycle.Score>=.90))
            return new(BpGateKind.PostBp,null,true,"Original lifecycle/post-BP detector: strong status anchor.");
        bool Has(params string[] hints)=>hints.Any(h=>text.Contains(SmartBpOcrTextResolver.NormalizeForMatch(h),StringComparison.Ordinal));
        if(Has("对局中","密码机尚未破译","地窖未刷新","监管者投降","监管者选择区域中","求生者选择区域中","即将进入区域选择","区域选择","等待游戏开始","加载中","正在加载"))
            return new(BpGateKind.PostBp,null,true,"Post-BP game/area/load state.");
        if(Has("天赋已锁定"))return new(BpGateKind.TalentLocked,null,false,"Talent locked; automatic writes blocked.");
        if(Has("查看禁选顺序","选择禁用数量","规则设置"))return new(BpGateKind.Rules,null,false,"Rules/dialog scene.");
        if(Has("大厅"))return new(BpGateKind.Lobby,null,false,"Lobby scene.");
        if(Has("开始案件还原","阵容选择中","前往【"))return new(BpGateKind.Transition,null,false,"Pre-BP transition.");
        if(!evidence.Text.TryGetValue(SmartBpRecognitionRegion.PhaseTop,out var phaseText))
            return new(BpGateKind.Unknown,null,false,"Missing stage evidence.");
        bool Match(params string[] names)=>phaseText.Lines.Any(l=>l.Confidence>=.8&&names.Any(n=>SmartBpOcrTextResolver.NormalizeForMatch(l.Text).Contains(SmartBpOcrTextResolver.NormalizeForMatch(n),StringComparison.Ordinal)));
        var phase=evidence.Phase;
        SmartBpRecognitionRegion? region=phase switch
        {
            "屏蔽求生者" when Match("屏蔽求生者","禁用求生者")=>SmartBpRecognitionRegion.RightTop,
            "屏蔽监管者" when Match("屏蔽监管者","禁用监管者")=>SmartBpRecognitionRegion.LeftTop,
            "选择求生者" when Match("选择求生者")=>SmartBpRecognitionRegion.LeftBottom,
            "求生者选择角色中" when Match("求生者选择角色中")=>SmartBpRecognitionRegion.LeftBottom,
            "选择监管者" when Match("选择监管者")=>SmartBpRecognitionRegion.RightBottom,
            _=>null
        };
        if(region is {} r)return new(BpGateKind.CharacterBp,r,false,"Recognized directional stage; only corresponding region eligible.");
        // During talent adjustment, the visually retained current character can be recovered.
        // Do not mutate other regions or talent fields from a character-only OCR snapshot.
        if(phase=="求生者选择天赋中"&&Has("求生者天赋特质调整","选择天赋中"))
            return new(BpGateKind.TalentRecovery,SmartBpRecognitionRegion.LeftBottom,false,"Visible survivor character recovery.");
        if(phase=="监管者选择天赋中"&&Has("监管者天赋特质调整","选择天赋中"))
            return new(BpGateKind.TalentRecovery,SmartBpRecognitionRegion.RightBottom,false,"Visible hunter character recovery.");
        return new(BpGateKind.Unknown,null,false,"Unknown or low confidence phase; no writes.");
    }
    public IReadOnlyList<BpStableOperation> Observe(SmartBpEvidence evidence)
    {
        Gate=Classify(evidence);
        if(Gate.EligibleRegion is not {} r||!evidence.Regions.TryGetValue(r,out var region)){candidates.Clear();lastPhase="";return [];}
        if(lastPhase!=evidence.Phase){candidates.Clear();lastPhase=evidence.Phase;}
        IReadOnlyList<SmartBpRecognizedPlayerCharacterSlot> slots=region.Result.PickedHun is {} h?[h]:region.Result.Slots;
        bool requiresIdentity=r==SmartBpRecognitionRegion.LeftBottom&&evidence.Phase is ("求生者选择角色中" or "求生者选择天赋中");
        var safe=slots.Where(s=>(!requiresIdentity||!string.IsNullOrWhiteSpace(s.PlayerId))&&s.SlotState==SmartBpRecognizedSlotState.Selected&&s.IsAutoApplySafe&&s.RecognitionConfidence>=.9&&
                !SmartBpBusinessStateParser.IsUnselected(s.CharacterName))
            .GroupBy(s=>s.CharacterName,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Single())
            .GroupBy(s=>s.Index).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
        var current=safe.Select(s=>(r,s.Index)).ToHashSet();
        foreach(var key in candidates.Keys.Where(k=>!current.Contains(k)).ToArray())candidates.Remove(key);
        var output=new List<BpStableOperation>();
        foreach(var s in safe){
            var key=(r,s.Index);
            int count=candidates.TryGetValue(key,out var prev)&&prev.Character==s.CharacterName&&(!requiresIdentity||prev.PlayerId==s.PlayerId)?prev.Count+1:1;
            candidates[key]=(s.CharacterName,s.PlayerId,Math.Min(count,requiredFrames));
            if(count>=Math.Max(2,requiredFrames)&&emitted.Add((r,s.Index,s.CharacterName)))
                output.Add(new(r,s.Index,s.CharacterName,s.RecognitionConfidence,evidence.Phase,s.PlayerId));
        }
        return output;
    }
}
