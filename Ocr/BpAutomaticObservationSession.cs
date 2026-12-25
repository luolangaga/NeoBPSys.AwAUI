namespace NeoBPSys.AwAUI.Ocr;
public sealed record BpAutomaticObservation(IReadOnlyList<BpStableOperation> Operations,SmartBpEvidence? Distribution);
/// <summary>Owner-thread stable accumulator. Every actual mode transition immediately invalidates
/// pending evidence and outstanding epoch work, even when no frame arrived while disabled.</summary>
public sealed class BpAutomaticObservationSession
{
    BpStableEvidenceTracker tracker=new();
    BpStableDistributionTracker distribution=new();
    bool enabled;
    long epoch;
    public long? FirstAutomaticSequence{get;private set;}
    CancellationTokenSource epochCancellation=new();
    // Capture may read Epoch from a worker before acquiring the frame. Other calls use the owner thread.
    public long Epoch=>Interlocked.Read(ref epoch);
    public CancellationToken EpochToken=>epochCancellation.Token;
    public bool IsCurrent(long observationEpoch)=>Epoch==observationEpoch;
    public bool TryAcceptFrame(long observationEpoch,long sequence)
    {
        if(!enabled||!IsCurrent(observationEpoch))return false;
        FirstAutomaticSequence??=sequence;return true;
    }
    public void SetEnabled(bool value)
    {
        if(enabled==value)return;
        enabled=value;Reset();
    }
    public BpAutomaticObservation Observe(SmartBpEvidence evidence,bool enabled)
    {
        SetEnabled(enabled);
        if(!enabled)return new([],null);
        return new(tracker.Observe(evidence),distribution.Observe(evidence));
    }
    public void Reset()
    {
        Interlocked.Increment(ref epoch);
        var previous=epochCancellation;epochCancellation=new();
        tracker=new();distribution=new();FirstAutomaticSequence=null;
        previous.Cancel();previous.Dispose();
    }
}
