using AwAUI;
using AwAUI.UI;
namespace NeoBPSys.AwAUI;
// Local reactive bridge for Fluent TextBox controls whose outer business field is not reactive.
// Avoid rebuilding editor preview/graph just to preserve incremental text edits.
internal sealed class FrontedInputField : Component
{
 public string Value{get;set;}="";
 public string? InputStyle{get;set;}
 public Action<string>? Changed{get;set;}
 public string? TargetId{get;set;}
 public string? Placeholder{get;set;}
 public int MaxLength{get;set;}
 public Action<string>? Submitted{get;set;}
 readonly State<string> draft=new("");
 string? externalSeen;
 // Explicit component reconciliation: user edits use the local State, external values and callbacks
 // must also update on programmatic load/navigation/selection; no reflection/source generator needed.
 protected override bool PropsEqual(Component other)=>other is FrontedInputField field&&Value==field.Value&&InputStyle==field.InputStyle&&TargetId==field.TargetId&&Placeholder==field.Placeholder&&MaxLength==field.MaxLength&&Equals(Changed,field.Changed)&&Equals(Submitted,field.Submitted);
 protected override void AdoptProps(Component other){var field=(FrontedInputField)other;Value=field.Value;InputStyle=field.InputStyle;TargetId=field.TargetId;Placeholder=field.Placeholder;MaxLength=field.MaxLength;Changed=field.Changed;Submitted=field.Submitted;}
 protected override Node Build(){
  if(!string.Equals(externalSeen,Value,StringComparison.Ordinal)){externalSeen=Value;draft.Value=Value;}
  var box=new AwA.FluentUI.TextBox{Text=draft.Value,Style=InputStyle,Id=TargetId,PlaceholderText=Placeholder,MaxLength=MaxLength,Submitted=Submitted};
  box.TextChanged=s=>{box.Text=s;Value=s;externalSeen=s;draft.Value=s;Changed?.Invoke(s);};
  return box;
 }
}

