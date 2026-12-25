using AwAUI.Platform;
using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using System.Text.Json.Nodes;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 string? EditedBehaviorPath(string key,FrontedPackage? package=null)
 {
  var index=OverrideIndex(OverrideScope(key+".behaviors",package?.PackageId));
  if(File.Exists(index))try{var path=File.ReadAllText(index).Trim();if(File.Exists(path))return path;}catch(IOException){}
  var original=Path.Combine(package?.Root??ResourceRoot,"FrontedBehaviors",key+".behaviors.json");
  return File.Exists(original)?original:null;
 }
 void OpenBehaviorEditor(string key,FrontedPackage? package)
 {
  try{
   var doc=new FrontedBehaviorDocument(OriginalTourActive?Path.Combine(ResourceRoot,"FrontedBehaviors",key+".behaviors.json"):EditedBehaviorPath(key,package),key);
   var window=new Window(new WindowOptions{Title="前台行为图 — "+key,Size=new Size(1180,720),Resizable=true,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,StartupLocation=NeoApplication.CaptureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterScreen,Position=NeoApplication.CaptureTest?new Point(-6500,-4500):null});
   window.Content=new BehaviorEditor(doc,OriginalTourActive?OriginalTourLayout(key):LoadEditedLayout(key,package),key,path=>{
    if(OriginalTourActive)return;
    var index=OverrideIndex(OverrideScope(key+".behaviors",package?.PackageId));Directory.CreateDirectory(Path.GetDirectoryName(index)!);File.WriteAllText(index,path);
    InvalidateWebLayout();Report("已保存行为图；重新打开前台窗口应用。");
   },this);if(OriginalTourActive)isolatedTourBehaviorWindow=window;window.Show();
  }catch(Exception ex){Report("行为图打开失败："+ex.Message);}
 }
 sealed partial class BehaviorEditor(FrontedBehaviorDocument doc,FrontedLayout layout,string key,Action<string> saved,MainView? owner=null):Component
 {
  readonly State<int> revision=new(0);readonly State<int> setIndex=new(0),behaviorIndex=new(0),nodeIndex=new(0);
  readonly State<string> graphName=new("Graph"),status=new("");
  string propertyName="",propertyValue="",nodeX="0",nodeY="0";
  string controlName="",newBehaviorName="新行为",newKind="OneShot",newEvent="Guidance.StepChanged",newNodeType="action.animateProperty",sourceNode="",sourcePort="Out",targetPort="In",triggerName="Trigger",triggerJson="{}";
  string file=Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts",key+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".behaviors.json");
  protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);doc.Changed+=OnDocumentChanged;SyncNodeDraft();if(owner is {} o&&Root is {} r)r.LayoutCompleted+=o.OriginalStepMeasure;}
  protected override void OnUnmount(){doc.Changed-=OnDocumentChanged;if(owner is {} o&&Root is {} r)r.LayoutCompleted-=o.OriginalStepMeasure;}
  void OnDocumentChanged(){SyncNodeDraft();revision.Value++;}
  static Node Label(string text)=>new Text(text){Style="font-size:12px;color:#24292f;"};
  static Node Button(string text,Action action,bool accent=false)=>new AwA.FluentUI.Button(text,_=>action()){IsAccent=accent};
  static Node Field(string label,string value,Action<string> change){var box=new FrontedInputField{Value=value,Changed=change};return Column(Label(label),box);}
  static Node Column(params Node[] nodes)=>new Div{Style="display:flex;flex-direction:column;gap:5px;",Children=[..nodes]};
  static Node Row(params Node[] nodes)=>new Div{Style="display:flex;flex-direction:row;gap:5px;flex-wrap:wrap;",Children=[..nodes]};
  void Attempt(Action action){try{action();revision.Value++;}catch(Exception e){status.Value=e.Message;}}
  static JsonNode? At(JsonArray? array,int index)=>array is not null&&index>=0&&index<array.Count?array[index]:null;
  string? selectedNodeId,modelX,modelY,modelProperty;
  void SyncNodeDraft(bool force=false){var sets=doc.Snapshot()["ControlBehaviorSets"] as JsonArray;setIndex.Value=Math.Clamp(setIndex.Peek(),0,Math.Max(0,(sets?.Count??0)-1));var set=At(sets,setIndex.Peek());var behaviors=set?["Behaviors"] as JsonArray;behaviorIndex.Value=Math.Clamp(behaviorIndex.Peek(),0,Math.Max(0,(behaviors?.Count??0)-1));var behavior=At(behaviors,behaviorIndex.Peek());var graph=behavior?[graphName.Peek()];var nodes=graph?["Nodes"] as JsonArray;nodeIndex.Value=Math.Clamp(nodeIndex.Peek(),0,Math.Max(0,(nodes?.Count??0)-1));var node=At(nodes,nodeIndex.Peek());var id=node?["NodeId"]?.ToString();var mx=node?["X"]?.ToString()??"0";var my=node?["Y"]?.ToString()??"0";bool changed=force||id!=selectedNodeId;if(changed||mx!=modelX||my!=modelY){nodeX=mx;nodeY=my;modelX=mx;modelY=my;}if(changed){propertyName="";propertyValue="";modelProperty=null;}else if(propertyName.Length>0){var vp=node?["Properties"]?[propertyName]?.ToJsonString()??"null";if(vp!=modelProperty){modelProperty=vp;propertyValue=vp;}}selectedNodeId=id;if(sourceNode.Length>0&&!(nodes?.Any(n=>n?["NodeId"]?.ToString()==sourceNode)??false))sourceNode="";}
  void SelectNode(int index,JsonNode item){nodeIndex.Value=index;SyncNodeDraft(true);revision.Value++;}
  void ChooseSet(int index){Reactive.Batch(()=>{setIndex.Value=index;behaviorIndex.Value=0;nodeIndex.Value=0;SyncNodeDraft(true);revision.Value++;});}
  void ChooseBehavior(int index){Reactive.Batch(()=>{behaviorIndex.Value=index;nodeIndex.Value=0;SyncNodeDraft(true);revision.Value++;});}
  void ChooseGraph(string name){Reactive.Batch(()=>{graphName.Value=name;nodeIndex.Value=0;SyncNodeDraft(true);revision.Value++;});}
  protected override Node Build()
  {
   _=revision.Value;var sets=doc.Snapshot()["ControlBehaviorSets"] as JsonArray;
   var set=At(sets,setIndex.Value);var behaviors=set?["Behaviors"] as JsonArray;var behavior=At(behaviors,behaviorIndex.Value);
   var graph=behavior?[graphName.Value];var nodes=graph?["Nodes"] as JsonArray;var edges=graph?["Connections"] as JsonArray;var node=At(nodes,nodeIndex.Value);
   var choices=new List<Node>{Label("控件行为")};
   if(sets!=null)for(int i=0;i<sets.Count;i++){int index=i;var s=sets[i];choices.Add(Button(s?["DisplayName"]?.ToString()??s?["BehaviorGuid"]?.ToString()??index.ToString(),()=>ChooseSet(index),index==setIndex.Value));}
   choices.Add(Field("控件名称",controlName,s=>controlName=s));
   choices.Add(Field("行为名称",newBehaviorName,s=>newBehaviorName=s));
   choices.Add(Field("OneShot / Loop / Transition",newKind,s=>newKind=s));
   choices.Add(Field("事件类型",newEvent,s=>newEvent=s));
   choices.Add(TourTarget(Button("新增控件行为",()=>Attempt(()=>{var control=layout.Controls.FirstOrDefault(c=>c.Name==controlName)??throw new InvalidDataException("控件不存在");doc.AddBehavior(control.Raw.Str("BehaviorGuid")??"",control.Name,newBehaviorName,newKind,newEvent);})),"AddBehaviorButton"));
   var items=new List<Node>{Label("行为与触发器")};
   if(behaviors!=null)for(int i=0;i<behaviors.Count;i++){int index=i;var b=behaviors[i];items.Add(Button(b?["Name"]?.ToString()??index.ToString(),()=>ChooseBehavior(index),index==behaviorIndex.Value));}
   if(behavior!=null){
    bool enabled=behavior["Enabled"]?.GetValue<bool>()??true;
    items.Add(Button(enabled?"已启用 · 点击停用":"已停用 · 点击启用",()=>Attempt(()=>doc.SetEnabled(setIndex.Value,behaviorIndex.Value,!enabled))));
    foreach(var name in new[]{"Trigger","StartTrigger","StopTriggers","TransitionTrigger"})if(behavior[name]!=null)items.Add(Label(name+": "+behavior[name]!.ToJsonString()));
   }
   items.Add(Field("Trigger / StartTrigger / StopTriggers / TransitionTrigger",triggerName,s=>triggerName=s));
   items.Add(Field("触发器 JSON",triggerJson,s=>triggerJson=s));
   items.Add(Button("编辑触发器",()=>Attempt(()=>doc.SetTrigger(setIndex.Value,behaviorIndex.Value,triggerName,JsonNode.Parse(triggerJson)))));
   var graphButtons=new[]{"Graph","StartGraph","LoopGraph","StopGraph","ExitGraph","EnterGraph"}.Where(n=>behavior?[n]!=null).Select(n=>Button(n,()=>ChooseGraph(n),n==graphName.Value)).ToArray();
   var nodeChoices=new List<Node>{Label("运行节点 — "+(nodes?.Count??0)+"；连接 "+(edges?.Count??0))};
   if(nodes!=null)for(int i=0;i<nodes.Count;i++){int index=i;var n=nodes[i]!;
    nodeChoices.Add(Button(n["NodeType"]?.ToString()??index.ToString(),()=>SelectNode(index,n),index==nodeIndex.Value));
   }
   nodeChoices.Add(Field("节点类型",newNodeType,s=>newNodeType=s));
   nodeChoices.Add(Button("新增节点",()=>Attempt(()=>doc.AddNode(setIndex.Value,behaviorIndex.Value,graphName.Value,newNodeType,600,400))));
   nodeChoices.Add(Button("移除所选节点",()=>Attempt(()=>doc.RemoveNode(setIndex.Value,behaviorIndex.Value,graphName.Value,nodeIndex.Value))));
   nodeChoices.Add(Button("将所选节点设为连线起点",()=>{sourceNode=node?["NodeId"]?.ToString()??"";revision.Value++;}));
   nodeChoices.Add(Label("起点 "+sourceNode));
   nodeChoices.Add(Field("起点端口 (Out / True / False / Branch2…)",sourcePort,s=>sourcePort=s));
   nodeChoices.Add(Field("目标端口 (In)",targetPort,s=>targetPort=s));
   nodeChoices.Add(Button("连接到所选节点",()=>Attempt(()=>doc.Connect(setIndex.Value,behaviorIndex.Value,graphName.Value,sourceNode,sourcePort,node?["NodeId"]?.ToString()??"",targetPort))));
   if(edges!=null)for(int i=0;i<edges.Count;i++){int index=i;var edge=edges[i];nodeChoices.Add(Button("断开 "+edge?["SourcePort"]+"→"+edge?["TargetPort"]+" #"+i,()=>Attempt(()=>doc.Disconnect(setIndex.Value,behaviorIndex.Value,graphName.Value,index))));}
   var edit=new List<Node>{Label("节点属性"),Label(node?["NodeType"]?.ToString()??"未选择节点")};
   if(node?["Properties"] is JsonObject props)foreach(var prop in props){
    string k=prop.Key,value=prop.Value?.ToJsonString()??"null";edit.Add(Button(k+" = "+value,()=>{propertyName=k;propertyValue=value;modelProperty=value;revision.Value++;}));
   }
   edit.Add(Field("属性名",propertyName,s=>propertyName=s));edit.Add(Field("JSON 属性值",propertyValue,s=>propertyValue=s));
   edit.Add(Button("写入属性",()=>Attempt(()=>doc.SetNodeProperty(setIndex.Value,behaviorIndex.Value,graphName.Value,nodeIndex.Value,propertyName,JsonNode.Parse(propertyValue)))));
   edit.Add(Field("节点 X",nodeX,s=>nodeX=s));edit.Add(Field("节点 Y",nodeY,s=>nodeY=s));
   edit.Add(Button("调整节点位置",()=>Attempt(()=>doc.MoveNode(setIndex.Value,behaviorIndex.Value,graphName.Value,nodeIndex.Value,double.Parse(nodeX,CultureInfo.InvariantCulture),double.Parse(nodeY,CultureInfo.InvariantCulture)))));
   edit.Add(Field("另存新文件",file,s=>file=s));edit.Add(Button("保存行为",()=>Attempt(()=>{var p=owner?.OriginalTourActive==true?Path.Combine(owner.originalTourScratch!,key+"-"+Guid.NewGuid().ToString("N")+".behaviors.json"):Path.GetFullPath(file);if(!p.EndsWith(".behaviors.json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("行为文件扩展名应为 .behaviors.json");Directory.CreateDirectory(Path.GetDirectoryName(p)!);doc.SaveNew(p);saved(p);status.Value="已另存："+p;file=Path.Combine(Path.GetDirectoryName(p)!,key+"-"+Guid.NewGuid().ToString("N")[..8]+".behaviors.json");})));
   Node Panel(IEnumerable<Node> list,double width)=>new Div{Style=FormattableString.Invariant($"background:white;padding:10px;border-radius:7px;width:{width}px;overflow:auto;height:590px;"),Children=[Column(list.ToArray())]};
   return new Div{Style="display:flex;flex-direction:column;gap:10px;padding:14px;background:#edf1f5;width:100%;height:100%;",Children=[
    Row([new Text("原版 V1 行为设计器"){Style="font-size:20px;"},Button("撤销",()=>Attempt(doc.Undo)),Button("重做",()=>Attempt(doc.Redo)),TourTarget(Button("节点画布",OpenNativeAnimationEditorEntry),"BehaviorOpenGraphCanvas"),TourTarget(Button("帮助",()=>status.Value="选择控件与行为，切换图并用节点画布拖拽连接；右侧编辑节点参数。"),"BehaviorHelpButton"),..graphButtons]),
    TourTarget(Row(Panel(choices,220),TourTarget(Panel(items,240),"BehaviorList"),Panel(nodeChoices,230),TourTarget(Panel(edit,360),"BehaviorActionEditor")),"BehaviorPanel"),Label(status.Value),owner?.BuildOriginalTourStep(Root)??new Fragment([])]};
  }
 }
}











