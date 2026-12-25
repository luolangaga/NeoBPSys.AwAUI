namespace NeoBPSys.AwAUI.Ocr;
public sealed record BpAutomaticObservation(IReadOnlyList<BpStableOperation> Operations,SmartBpEvidence? Distribution);
/// <summary>A disabled or interrupted auto mode never consumes observations or pending writes.
/// Fresh enable requires the complete temporal threshold again.</summary>
public sealed class BpAutomaticObservationSession
{
    BpStableEvidenceTracker tracker=new();
    BpStableDistributionTracker distribution=new();
    bool active;
    public BpAutomaticObservation Observe(SmartBpEvidence evidence,bool enabled)
    {
        if(!enabled){if(active){tracker=new();distribution=new();}active=false;return new([],null);}
        if(!active){tracker=new();distribution=new();active=true;}
        return new(tracker.Observe(evidence),distribution.Observe(evidence));
    }
    public void Reset(){active=false;tracker=new();distribution=new();}
}
