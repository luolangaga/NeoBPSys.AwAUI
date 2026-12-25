using System.Text.Json;
using System.Text;
namespace NeoBPSys.AwAUI.Ocr;
public static class SmartBpBusinessStateFormatter
{
    public static SmartBpBusinessStateRecognitionResult FromEvidence(SmartBpEvidence evidence)
    {
       SmartBpRecognizedPlayerCharacterSlot Get(SmartBpRecognitionRegion region,int index)
       {
          if(!evidence.Regions.TryGetValue(region,out var p))return new(){Index=index};
          return p.Result.PickedHun??p.Result.Slots.FirstOrDefault(x=>x.Index==index)??new(){Index=index};
       }
       var result=new SmartBpBusinessStateRecognitionResult{
         Phase=evidence.Phase,
         BannedSur=Enumerable.Range(0,4).Select(i=>(SmartBpRecognizedCharacterSlot)Get(SmartBpRecognitionRegion.RightTop,i)).ToList(),
         BannedHun=Enumerable.Range(0,2).Select(i=>(SmartBpRecognizedCharacterSlot)Get(SmartBpRecognitionRegion.LeftTop,i)).ToList(),
         PickedSur=Enumerable.Range(0,4).Select(i=>Get(SmartBpRecognitionRegion.LeftBottom,i)).ToList(),
         PickedHun=Get(SmartBpRecognitionRegion.RightBottom,0)
       };
       SmartBpBusinessStateParser.NormalizeAndValidate(result);return result;
    }
    public static string Format(SmartBpBusinessStateRecognitionResult v,ISmartBpOcrTextResolver? resolver=null,bool resolved=true)
    {
      var b=new StringBuilder();b.AppendLine($"Phase: {v.Phase}");
      void Section(string title,IEnumerable<SmartBpRecognizedCharacterSlot> slots,Camp camp){
        b.AppendLine().AppendLine(title);
        foreach(var s in slots){string? canonical=resolved&&!SmartBpBusinessStateParser.IsUnselected(s.CharacterName)?resolver?.ResolveCharacterFromLine(s.CharacterName,camp,s.Index).ResolvedCharacterName:null;
           b.AppendLine($"[{s.Index}] {s.CharacterName}"+(s is SmartBpRecognizedPlayerCharacterSlot ps?$" / {ps.PlayerId??"null"}":"")+(canonical==null?"":$" / resolved={canonical}"));}
      }
      Section("Banned survivors:",v.BannedSur,Camp.Sur);Section("Banned hunters:",v.BannedHun,Camp.Hun);Section("Picked survivors:",v.PickedSur,Camp.Sur);Section("Picked hunter:",[v.PickedHun],Camp.Hun);
      return b.ToString().TrimEnd();
    }
    public static string Serialize(SmartBpBusinessStateRecognitionResult v)
    {SmartBpBusinessStateParser.NormalizeAndValidate(v);return JsonSerializer.Serialize(v,SmartBpBusinessStateJsonContext.Default.SmartBpBusinessStateRecognitionResult);}
}
