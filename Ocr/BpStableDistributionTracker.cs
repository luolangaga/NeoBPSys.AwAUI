namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Original distribution intent: exact player identities, already selected characters,
/// a complete stable permutation; never auto-correct an identity or replace a role.</summary>
public sealed class BpStableDistributionTracker(int requiredFrames=3)
{
    string? signature,emitted;
    int count;
    public void Reset(){signature=emitted=null;count=0;}
    public SmartBpEvidence? Observe(SmartBpEvidence evidence)
    {
        if(evidence.Phase!="求生者选择角色中"||BpStableEvidenceTracker.Classify(evidence).EligibleRegion!=SmartBpRecognitionRegion.LeftBottom||
            !evidence.Regions.TryGetValue(SmartBpRecognitionRegion.LeftBottom,out var region)){Reset();return null;}
        var slots=region.Result.Slots.OrderBy(s=>s.Index).ToArray();
        if(slots.Length!=4||!slots.Select(s=>s.Index).SequenceEqual(Enumerable.Range(0,4))||
           slots.Any(s=>s.SlotState!=SmartBpRecognizedSlotState.Selected||!s.IsAutoApplySafe||s.RecognitionConfidence<.90||string.IsNullOrWhiteSpace(s.PlayerId))||
           slots.Select(s=>SmartBpOcrTextResolver.NormalizeForMatch(s.PlayerId!)).Distinct(StringComparer.Ordinal).Count()!=4||
           slots.Select(s=>s.CharacterName).Distinct(StringComparer.Ordinal).Count()!=4){signature=null;count=0;return null;}
        string key=string.Join("\u001e",slots.Select(s=>SmartBpOcrTextResolver.NormalizeForMatch(s.PlayerId!)+"\u001f"+s.CharacterName));
        count=key==signature?Math.Min(count+1,Math.Max(2,requiredFrames)):1;signature=key;
        if(count<Math.Max(2,requiredFrames)||key==emitted)return null;
        emitted=key;return evidence;
    }
    public static BpForceSyncPlan? Plan(BpSyncHost host,SmartBpEvidence evidence,long sequence,Func<SmartBpRecognitionRegion,string,string?> canonicalize)
    {
        if(evidence.Phase!="求生者选择角色中"||!evidence.Regions.TryGetValue(SmartBpRecognitionRegion.LeftBottom,out var part))return null;
        var old=host.Slots.Where(s=>s.Region==SmartBpRecognitionRegion.LeftBottom).OrderBy(s=>s.Index).ToArray();
        var seen=part.Result.Slots;
        if(old.Length!=4||seen.Count!=4||old.Any(s=>s.State!=BpSyncSlotState.CommittedCharacter||string.IsNullOrWhiteSpace(s.Character)||string.IsNullOrWhiteSpace(s.PlayerId))||
            old.Select(s=>SmartBpOcrTextResolver.NormalizeForMatch(s.PlayerId!)).Distinct().Count()!=4||
            seen.Any(s=>s.SlotState!=SmartBpRecognizedSlotState.Selected||!s.IsAutoApplySafe||s.RecognitionConfidence<.90||string.IsNullOrWhiteSpace(s.PlayerId)))return null;
        var mapping=new Dictionary<int,string>();
        foreach(var slot in seen){
           var id=SmartBpOcrTextResolver.NormalizeForMatch(slot.PlayerId!);var candidates=old.Where(s=>SmartBpOcrTextResolver.NormalizeForMatch(s.PlayerId!)==id).ToArray();
           var role=canonicalize(SmartBpRecognitionRegion.LeftBottom,slot.CharacterName);
           if(candidates.Length!=1||role is null||!mapping.TryAdd(candidates[0].Index,role))return null;
        }
        if(mapping.Count!=4||mapping.Values.Distinct().Count()!=4||
           !mapping.Values.ToHashSet(StringComparer.Ordinal).SetEquals(old.Select(s=>s.Character!)))return null;
        var filtered=evidence with{Regions=new Dictionary<SmartBpRecognitionRegion,SmartBpOcrParsedRegionResult>{[SmartBpRecognitionRegion.LeftBottom]=part}};
        var plan=BpForceSyncPlanner.Build(host,filtered,sequence,canonicalize);
        if(plan.Operations.Any(o=>o.Kind!=BpSyncOperationKind.SwapSurvivors||o.Region!=SmartBpRecognitionRegion.LeftBottom))return null;
        var projected=host;foreach(var operation in plan.Operations)projected=BpForceSyncPlanner.ProjectOperation(projected,operation);
        if(!projected.Slots.Where(s=>s.Region==SmartBpRecognitionRegion.LeftBottom).All(s=>mapping.TryGetValue(s.Index,out var role)&&role==s.Character))return null;
        // Automatic distribution does not advance guidance itself; the regular workflow handles it.
        return plan with {TargetGuidanceStep=null};
    }
}
