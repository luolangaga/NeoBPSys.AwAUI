namespace NeoBPSys.AwAUI.Ocr;
public sealed record BpWorkflowStep(int StepIndex,SmartBpRecognitionRegion Region,IReadOnlyList<int> Slots);
public sealed record BpHistoricalFrame(long Sequence,DateTimeOffset Captured,SmartBpEvidence Evidence,OcrFrame? Raw);
public sealed record BpHistoricalCandidate(BpStableOperation Operation,int StepIndex,long FirstFrame,long LastFrame);
public sealed record BpCatchUpReview(int? TargetStep,IReadOnlyList<BpHistoricalCandidate> Candidates,string Reason);
/// <summary>Session-scoped, bounded frame history. Original upstream catch-up semantics: identify the
/// current workflow position by region and observed slot; recover only missing earlier slots and never
/// prefer old evidence to current explicit evidence. Retain raw frames within a strict byte budget.</summary>
public sealed class BpHistoricalFrameReview(int capacity=16,long pixelBudget=32_000_000)
{
    readonly LinkedList<BpHistoricalFrame> frames=new();readonly object sync=new();long seq,bytes;
    public long Add(OcrFrame frame,SmartBpEvidence evidence,DateTimeOffset timestamp)
    {
        lock(sync){var stored=frame.Gray.LongLength<=pixelBudget?frame:null;bytes+=stored?.Gray.LongLength??0;frames.AddLast(new BpHistoricalFrame(++seq,timestamp,evidence,stored));
          while(frames.Count>Math.Clamp(capacity,1,64)){bytes-=frames.First!.Value.Raw?.Gray.LongLength??0;frames.RemoveFirst();}
          for(var entry=frames.First;bytes>pixelBudget&&entry!=null;entry=entry.Next){if(entry.Value.Raw is {} raw){bytes-=raw.Gray.LongLength;entry.Value=entry.Value with {Raw=null};}}
          return seq;}
    }
    public IReadOnlyList<BpHistoricalFrame> Snapshot(){lock(sync)return frames.ToArray();}
    public BpHistoricalFrame? Find(long sequence){lock(sync)return frames.FirstOrDefault(f=>f.Sequence==sequence);}
    static IReadOnlyList<SmartBpRecognizedPlayerCharacterSlot> Slots(SmartBpEvidence e,SmartBpRecognitionRegion r)=>
      e.Regions.TryGetValue(r,out var p)?p.Result.PickedHun is {} h?[h]:p.Result.Slots:[];
    static bool Safe(SmartBpRecognizedPlayerCharacterSlot? s)=>s is {SlotState:SmartBpRecognizedSlotState.Selected,IsAutoApplySafe:true,RecognitionConfidence:>=.9}&&!SmartBpBusinessStateParser.IsUnselected(s.CharacterName);
    public BpCatchUpReview Review(IReadOnlyList<BpWorkflowStep> workflow,int currentStep,long currentSequence,Func<SmartBpRecognitionRegion,int,bool> pending,int steps=8,long minimumSequence=0)
    {
      var snapshot=Snapshot().Where(f=>f.Sequence>=minimumSequence).ToArray();var current=snapshot.FirstOrDefault(f=>f.Sequence==currentSequence);
      if(current is null)return new(null,[],"No current frame.");
      var gate=BpStableEvidenceTracker.Classify(current.Evidence);
      if(gate.EligibleRegion is not {} region)return new(null,[],"Current scene not an eligible BP stage.");
      // Match the latest observed writeable slot in the actual host workflow. Prefer explicit current
      // guidance anchor only when it shares observed region, not an unrelated stage.
      var matching=workflow.Where(s=>s.Region==region).OrderBy(s=>s.StepIndex).ToArray();
      if(matching.Length==0)return new(null,[],"Current region absent from guidance workflow.");
      var currentSlots=Slots(current.Evidence,region);
      var observed=matching.LastOrDefault(s=>s.Slots.Any(i=>Safe(currentSlots.FirstOrDefault(x=>x.Index==i))));
      var compatible=matching.LastOrDefault(s=>s.StepIndex<=currentStep);
      int target=Math.Max(observed?.StepIndex??matching[0].StepIndex,compatible?.StepIndex??matching[0].StepIndex);
      if(target<currentStep)return new(target,[],"Historical look-back is not allowed on a regressed workflow stage.");
      // A phase change with contrary evidence must not reinterpret old frames. Only earlier step slots
      // that are still pending and absent from current evidence are reviewable.
      var prior=snapshot.Where(f=>f.Sequence<currentSequence&&current.Captured-f.Captured<=TimeSpan.FromSeconds(45)).ToArray();
      var output=new List<BpHistoricalCandidate>();
      foreach(var step in workflow.Where(x=>x.StepIndex<target&&x.StepIndex>=target-Math.Clamp(steps,0,20)).OrderBy(x=>x.StepIndex))
      foreach(int index in step.Slots.Distinct())
      {
         if(!pending(step.Region,index))continue;
         var now=Slots(current.Evidence,step.Region).FirstOrDefault(x=>x.Index==index);
         if(now is {SlotState:SmartBpRecognizedSlotState.Selected or SmartBpRecognizedSlotState.Empty})continue;
         // Search latest contiguous same-region run. An intervening conflicting reading or unknown
         // resets a run; different-region frames do not fabricate corroboration.
         string? chosen=null;int count=0;double confidence=1;long first=0,last=0;
         foreach(var previous in prior){
           var pg=BpStableEvidenceTracker.Classify(previous.Evidence);
           if(pg.EligibleRegion!=step.Region||(step.Region==SmartBpRecognitionRegion.LeftBottom&&previous.Evidence.Phase is ("求生者选择角色中" or "求生者选择天赋中"))){chosen=null;count=0;continue;}
           var entries=Slots(previous.Evidence,step.Region);
           var slot=entries.FirstOrDefault(x=>x.Index==index);
           if(!Safe(slot)||entries.Count(x=>x.CharacterName==slot!.CharacterName&&Safe(x))!=1){
              if(slot is {SlotState:SmartBpRecognizedSlotState.Empty}||slot is {SlotState:SmartBpRecognizedSlotState.Selected}&&!Safe(slot))
                  output.RemoveAll(x=>x.Operation.Region==step.Region&&x.Operation.Index==index);
              chosen=null;count=0;continue;}
           if(chosen!=slot!.CharacterName){chosen=slot.CharacterName;count=0;confidence=1;first=previous.Sequence;}
           count++;last=previous.Sequence;confidence=Math.Min(confidence,slot.RecognitionConfidence);
           if(count>=3){
              // Store the newest complete run, but later conflicting selected evidence invalidates it.
              output.RemoveAll(x=>x.Operation.Region==step.Region&&x.Operation.Index==index);
              output.Add(new(new(step.Region,index,chosen,confidence,previous.Evidence.Phase),step.StepIndex,first,last));
           }else if(output.Any(x=>x.Operation.Region==step.Region&&x.Operation.Index==index&&x.Operation.Character!=chosen))
              output.RemoveAll(x=>x.Operation.Region==step.Region&&x.Operation.Index==index);
         }
      }
      return new(target,output,"Reviewed only earlier pending steps with independent historical observations.");
    }
}
