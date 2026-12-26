using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using F=AwA.FluentUI;
using NeoBPSys.AwAUI.Frontend;
using System.Globalization;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView {
 sealed partial class BehaviorEditor {
  void OpenNativeAnimationEditorEntry()=>OpenNativeAnimationEditor(owner, w=>{if(owner?.OriginalTourActive==true)owner.isolatedTourAnimationWindow=w;},signal=>owner?.OriginalTourSignal(signal),root=>owner?.BuildOriginalTourStep(root)??new Fragment([]),root=>owner?.OriginalStepMeasure(root));
  void OpenNativeAnimationEditor(MainView? animationOwner=null,Action<Window>? opened=null,Action<string>? signal=null,Func<UIRoot,Node>? overlay=null,Action<UIRoot>? measured=null){
   Attempt(()=>{
    var session=new AnimationEditorSession(doc,setIndex.Peek(),behaviorIndex.Peek(),key);
    var options=new WindowOptions{Title=session.Title,Size=new Size(1280,760),MinWidth=900,MinHeight=600,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,StartupLocation=WindowStartupLocation.CenterScreen};
    if(NeoApplication.CaptureTest){options.ShowActivated=false;options.ShowInTaskbar=false;options.CanActivate=false;options.Position=new Point(-3200,-2200);options.StartupLocation=WindowStartupLocation.Manual;}
    var window=new Window(options);
    var resource=new FrontedResourceResolver(ResourceRoot);
    IFrontedBindingSource binding=new StaticAnimationPreviewBinding();
    if(animationOwner is not null){
     var path=animationOwner.packageDir.Peek();
     if(!string.IsNullOrWhiteSpace(path))resource=FrontedPackage.LoadDirectory(path).CreateResourceResolver(ResourceRoot);
     binding=new FrontBindings(animationOwner,new DesignerPreviewState(AssetRoot));
    }
    var panel=new NativeBehaviorAnimationEditor(session,layout,resource,binding,window,()=>{
     // Save one atomic working document through the existing canonical/isolated host callback.
     var folder=animationOwner?.OriginalTourActive==true?animationOwner.originalTourScratch!:Path.GetDirectoryName(file)!;Directory.CreateDirectory(folder);
     string target=Path.Combine(folder,key+"-animation-"+Guid.NewGuid().ToString("N")+".behaviors.json");session.Save(target,saved);status.Value="已保存动画行为图";},signal,overlay,measured,isDark:()=>animationOwner?.dark.Value??owner?.dark.Value??true);
    window.Content=panel;window.ClosingRequested+=panel.ClosingRequested;
    window.Closed+=_=>{window.ClosingRequested-=panel.ClosingRequested;panel.Release();};
    opened?.Invoke(window);window.Show();
   });
  }
  internal sealed class StaticAnimationPreviewBinding:IFrontedBindingSource{public object? Resolve(string path)=>null;public event Action? Changed{add{}remove{}}}
 }
 void OpenTourStandaloneAnimationWindow()
 {
  if(isolatedTourAnimationWindow is { IsClosed: false } open){open.Show();open.Activate();return;}
  string behaviorSource=OriginalTourActive?Path.Combine(ResourceRoot,"FrontedBehaviors","BpWindow.behaviors.json"):(EditedBehaviorPath("BpWindow")??Path.Combine(ResourceRoot,"FrontedBehaviors","BpWindow.behaviors.json"));
  var docSource=new FrontedBehaviorDocument(behaviorSource,"BpWindow");
  var session=new AnimationEditorSession(docSource,0,0,"BpWindow");
  var layout=OriginalTourActive?OriginalTourLayout("BpWindow"):LoadEditedLayout("BpWindow");
  var options=new WindowOptions{Title="前台行为设计器 · "+session.Title,Size=new Size(1280,800),MinWidth=960,MinHeight=640,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,StartupLocation=WindowStartupLocation.CenterScreen};
  if(NeoApplication.CaptureTest){options.CanActivate=false;options.Position=new Point(-3800,-2600);options.StartupLocation=WindowStartupLocation.Manual;}
  var w=new Window(options);
  var panel=new NativeBehaviorAnimationEditor(session,layout,new FrontedResourceResolver(ResourceRoot),new FrontBindings(this,new DesignerPreviewState(AssetRoot)),w,()=>{
   var folder=OriginalTourActive?originalTourScratch!:Path.Combine(global::neo_bpsys_wpf.Core.AppConstants.AppDataPath,"CustomFrontedLayouts");Directory.CreateDirectory(folder!);
   string target=Path.Combine(folder!,"BpWindow-tour-"+Guid.NewGuid().ToString("N")[..8]+".behaviors.json");session.Save(target,_=>{});
  },sig=>OriginalTourSignal(sig),root=>BuildOriginalTourStep(root),root=>OriginalStepMeasure(root),isDark:()=>dark.Value);
  w.Content=panel;w.ClosingRequested+=panel.ClosingRequested;
  isolatedTourAnimationWindow=w;
  w.Closed+=_=>{w.ClosingRequested-=panel.ClosingRequested;panel.Release();if(ReferenceEquals(isolatedTourAnimationWindow,w))isolatedTourAnimationWindow=null;};
  w.Show();
 }
 sealed class NativeBehaviorAnimationEditor : Component {
  readonly AnimationEditorSession model;readonly FrontedLayout layout;readonly FrontedResourceResolver resources;readonly IFrontedBindingSource bindings;readonly Window window;readonly Action save;
  readonly Action<string>? signal;readonly Func<UIRoot,Node>? overlay;readonly Action<UIRoot>? measured;
  readonly bool embedded;readonly string? outerActionPanelId;readonly Action<Func<bool>?>? registerSave;readonly Func<bool> isDark;
  bool Dark=>isDark();
  readonly State<int> revision=new(0),previewRevision=new(0);readonly State<int> stageIndex=new(0);readonly State<string> selected=new(""),status=new("选择节点或添加节点");readonly State<double> zoom=new(1),previewZoom=new(1);readonly State<bool> dirtyCloseOpen=new(false),helpOpen=new(false);
  readonly List<string> log=[];readonly State<int> logRevision=new(0);
  string? closeDialogError;long lastGraphPinchTicks;double lastGraphPinchScale=1;
  readonly string prefix="AnimationEditor."+Guid.NewGuid().ToString("N");FrontedBehaviorRuntime? runtime;FrontedCanvas? preview;bool previewDirty=true,allowClose,released;
  readonly State<string> catalogSearch=new(""); readonly Dictionary<string,string> drafts=new(StringComparer.Ordinal);string draftSelection="";
  public NativeBehaviorAnimationEditor(AnimationEditorSession model,FrontedLayout layout,FrontedResourceResolver resources,IFrontedBindingSource bindings,Window window,Action save,Action<string>? signal=null,Func<UIRoot,Node>? overlay=null,Action<UIRoot>? measured=null,bool embedded=false,string? outerActionPanelId=null,Action<Func<bool>?>? registerSave=null,Func<bool>? isDark=null){this.model=model;this.layout=layout;this.resources=resources;this.bindings=bindings;this.window=window;this.save=save;this.signal=signal;this.overlay=overlay;this.measured=measured;this.embedded=embedded;this.outerActionPanelId=outerActionPanelId;this.registerSave=registerSave;this.isDark=isDark??(()=>true);}
  string Stage=>model.Stages[Math.Clamp(stageIndex.Peek(),0,model.Stages.Length-1)].Graph;
  protected override void OnMount()
  {
   if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);
   registerSave?.Invoke(Save);
   if(!embedded)window.NonClientHitTest=HitTestCaption;
   if(model.CurrentGraph(Stage)["Nodes"]!.AsArray().Count==0)for(int i=0;i<model.Stages.Length;i++)if(model.CurrentGraph(model.Stages[i].Graph)["Nodes"]!.AsArray().Count>0){stageIndex.Value=i;break;}
   model.Document.Changed+=Changed;if(Root is {} root&&measured is not null)root.LayoutCompleted+=measured;ResetPreview();
  }
  protected override void OnUnmount(){if(!embedded)window.NonClientHitTest=null;if(Root is {} root&&measured is not null)root.LayoutCompleted-=measured;Release();}
  public void Release(){if(released)return;released=true;registerSave?.Invoke(null);model.Document.Changed-=Changed;runtime?.Dispose();runtime=null;preview=null;model.Dispose();}
  WindowHitTestKind HitTestCaption(Point point){var size=window.ClientSize;if(!window.IsMaximized){bool l=point.X<6,r=point.X>=size.Width-6,t=point.Y<6,b=point.Y>=size.Height-6;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}return point.Y<35&&point.X<size.Width-120?WindowHitTestKind.Caption:WindowHitTestKind.Client;}
  void Changed(){previewDirty=true;revision.Value++;}
  public void ClosingRequested(WindowClosingEventArgs e){if(allowClose||!model.Dirty||e.Reason!=WindowCloseReason.UserClosing)return;e.Cancel=true;closeDialogError=null;dirtyCloseOpen.Value=true;}
  void CloseNow(bool saveFirst){if(saveFirst&&!Save())return;allowClose=true;window.Close();}
  bool Save(){try{save();closeDialogError=null;status.Value="已保存全部动画阶段";Log(status.Peek());revision.Value++;return true;}catch(Exception e){closeDialogError=e.Message;status.Value=e.Message;Log("保存失败："+e.Message);revision.Value++;return false;}}
  void Apply(Action action){try{action();status.Value="已更新";}catch(Exception e){status.Value=e.Message;Log(e.Message);}finally{revision.Value++;}}
  void Log(string text){if(released)return;log.Add(DateTime.Now.ToString("HH:mm:ss",CultureInfo.InvariantCulture)+"  "+text);if(log.Count>100)log.RemoveAt(0);logRevision.Value++;}
  void PreviewLog(string text){if(Root?.Host?.Dispatcher is {} dispatcher)dispatcher.Post(()=>Log(text));}
  void ResetPreview(){
   runtime?.Dispose();runtime=null;preview=null;var path=Path.Combine(Path.GetTempPath(),"NeoAnimationPreview-"+Guid.NewGuid().ToString("N")+".json");
   try{File.WriteAllText(path,model.PreviewDocument(prefix).ToJsonString());runtime=FrontedBehaviorRuntime.Load(path);runtime.Diagnostic=PreviewLog;previewDirty=false;previewRevision.Value++;}catch(Exception e){Log(e.Message);}finally{if(File.Exists(path))File.Delete(path);}
  }
  void RunPreview(string graph){
   try{if(graph is not ("LoopStart" or "LoopStop")){var errors=model.Validate(graph);if(errors.Length>0)throw new InvalidDataException(string.Join("；",errors));}
    if(previewDirty||runtime is null)ResetPreview();runtime?.Dispatch(prefix+"."+graph,SamplePayload(),"AnimationEditorSyntheticPreview");Log("执行原生预览："+graph);
   }catch(Exception e){Log("预览："+e.Message);status.Value=e.Message;}
  }
  static Dictionary<string,object?> SamplePayload()=>new(){["Camp"]="Sur",["Index"]=0,["PlayerIndex"]=0,["StepIndex"]=0,["Action"]="PickCharacter",["Time"]=30,["Indexes"]=new[]{0},["MapKey"]="EversleepingTown",["IsPickingBorderVisible"]=true};
  void ResetCurrentTarget(){var node=SelectedNode();var target=node?["Properties"]?["Target"]?.ToString()??"Self";if(previewDirty||runtime is null)ResetPreview();runtime?.Dispatch(prefix+".Reset."+target,SamplePayload(),"AnimationEditorSyntheticPreview");Log("重置当前目标："+target);}
  void ChooseStage(int index){stageIndex.Value=Math.Clamp(index,0,model.Stages.Length-1);fitPending=true;selected.Value="";drafts.Clear();draftSelection="";ClearWire();revision.Value++;}
  JsonNode? SelectedNode()=>model.CurrentGraph(Stage)["Nodes"]!.AsArray().FirstOrDefault(n=>AnimationEditorSession.Id(n)==selected.Peek());
  void SelectNode(string id){selected.Value=id;drafts.Clear();draftSelection=id;var n=SelectedNode();if(n?["NodeType"]?.ToString()=="action.animateProperty")signal?.Invoke("AnimationPropertyNodeSelected");revision.Value++;}
  void AddNode(string type){Apply(()=>{var nodes=model.CurrentGraph(Stage)["Nodes"]!.AsArray();var x=nodes.Count==0?40:Math.Min(1200,nodes.Max(n=>AnimationEditorSession.Num(n?["X"]))+36);var y=nodes.Count==0?80:Math.Min(800,nodes.Max(n=>AnimationEditorSession.Num(n?["Y"]))+24);SelectNode(model.Add(Stage,type,x,y));});}
  void RemoveSelected()=>Apply(()=>{if(SelectedNode() is null)return;model.Remove(Stage,selected.Peek());selected.Value="";});
  void DuplicateSelected()=>Apply(()=>{if(SelectedNode() is not null)SelectNode(model.Duplicate(Stage,selected.Peek()));});
  void Validate(){var errors=model.Validate(Stage);status.Value=errors.Length==0?"图校验通过":string.Join("；",errors);Log(status.Peek());}
  static Node Button(string id,string text,Action clicked,bool accent=false)=>new F.Button(text,_=>clicked()){Id=id,IsAccent=accent,Style="height:32px;flex-shrink:0;"};
  static Node TextLabel(string text)=>new Text(text){Style="font-size:12px;"};
  static Node Row(params Node[] nodes)=>new Div{Style="display:flex;flex-direction:row;align-items:center;gap:6px;flex-shrink:0;",Children=[..nodes]};
  static Node Combo(string id,string[] labels,int index,Action<int> change){var control=new F.ComboBox(labels){Id=id,SelectedIndex=Math.Clamp(index,0,Math.Max(0,labels.Length-1)),Style="height:32px;width:100%;"};control.SelectedIndexChanged=i=>{if(i>=0&&i<labels.Length){control.SelectedIndex=i;change(i);}};return control;}
  static string S(FormattableString text)=>text.ToString(CultureInfo.InvariantCulture);
  static string[] LabelOptions(string key)=>key switch{"PropertyName"=>AnimationEditorSession.Properties,"TargetLayer"=>["Auto","Control","Content"],"Easing"=>AnimationEditorSession.Easing,"Operator"=>["Equals","NotEquals","Contains","NotContains","GreaterThan","GreaterThanOrEqual","LessThan","LessThanOrEqual"],"ValueInputUnit" or "FromInputUnit" or "ToInputUnit"=>["Absolute","Percent"],_=>[]};
  string[] TargetOptions(){
   var list=new List<string>{"Self"};foreach(var c in layout.Controls){if(c.Raw.TryGetProperty("BehaviorGuid",out var guid)&&Guid.TryParse(guid.ToString(),out var id)&&id!=Guid.Empty)list.Add("guid:"+id.ToString("D"));}
   if(model.Document.Snapshot()["ControlBehaviorSets"] is JsonArray sets)foreach(var set in sets)if(set?["AnimationParts"] is JsonArray parts)foreach(var part in parts){var name=part?["Name"]?.ToString();if(!string.IsNullOrWhiteSpace(name))list.Add("part:"+set?["BehaviorGuid"]?.ToString()+":"+name);}
   return list.Distinct().ToArray();
  }
  string TargetLabel(string value){if(value=="Self")return "Self · 当前控件";if(value.StartsWith("guid:")&&Guid.TryParse(value[5..],out var id)){var c=layout.Controls.FirstOrDefault(x=>x.Raw.TryGetProperty("BehaviorGuid",out var g)&&Guid.TryParse(g.ToString(),out var candidate)&&id==candidate);if(c is not null)return c.Name;}return value;}
  Node PropertyField(string key,JsonNode? modelValue,string id){
   string fieldId="AnimationProperty-"+key;var current=modelValue?.ToString()??"";
   if(key=="Target"){var choices=TargetOptions();if(!choices.Contains(current))choices=[current,..choices];return Combo(fieldId,choices.Select(TargetLabel).ToArray(),Array.IndexOf(choices,current),i=>Apply(()=>model.SetProperty(Stage,id,key,JsonValue.Create(choices[i]))));}
   var options=LabelOptions(key);if(key=="PropertyName"&&current=="All")options=["All",..options];if(options.Length>0){if(!options.Contains(current))options=[current,..options];return Combo(fieldId,options,Array.IndexOf(options,current),i=>Apply(()=>model.SetProperty(Stage,id,key,JsonValue.Create(options[i]))));}
   if(modelValue is JsonValue v&&v.TryGetValue<bool>(out bool boolean)){var toggle=new F.ToggleSwitch{Id=fieldId,IsOn=boolean};toggle.IsOnChanged=b=>{toggle.IsOn=b;Apply(()=>model.SetProperty(Stage,id,key,JsonValue.Create(b)));};return toggle;}
   if(!drafts.TryGetValue(key,out var draft))drafts[key]=draft=current;
   void Commit(string text){Apply(()=>{JsonNode? value=modelValue is JsonValue n&&n.TryGetValue<double>(out _)?JsonValue.Create(double.Parse(text,CultureInfo.InvariantCulture)):JsonValue.Create(text);if(key=="DurationMs"&&AnimationEditorSession.Num(value) is <0 or >60000)throw new InvalidDataException("时长须在0–60000ms");model.SetProperty(Stage,id,key,value);drafts[key]=text;});}
   return Row(new FrontedInputField{TargetId=fieldId,Value=draft,InputStyle="flex:1;min-width:50px;height:32px;",Changed=text=>drafts[key]=text,Submitted=Commit},Button(fieldId+"-Apply","确定",()=>Commit(drafts[key])));
  }
  Node PropertiesPanel(){
   var n=SelectedNode();if(n is null)return new Div{Id="AnimationPropertyPanel",Style="width:270px;flex-shrink:0;min-height:0;padding:8px;border:1px solid #8886;border-radius:6px;",Children=[new Text("节点属性"){Style="font-weight:600;"},TextLabel("请选择画布上的节点")]};
   var id=AnimationEditorSession.Id(n);if(draftSelection!=id){draftSelection=id;drafts.Clear();}
   var fields=new List<Node>{new Text("节点属性"){Style="font-weight:600;"},TextLabel(AnimationEditorSession.NodeLabel(n["NodeType"]?.ToString()??""))};
   if(n["Properties"] is JsonObject props)foreach(var pair in props){fields.Add(TextLabel(pair.Key));fields.Add(PropertyField(pair.Key,pair.Value,id));}
   fields.Add(TextLabel("节点位置"));fields.Add(TextLabel(S($"X {AnimationEditorSession.Num(n["X"]):0.#}   Y {AnimationEditorSession.Num(n["Y"]):0.#}")));
   return new Div{Id="AnimationPropertyPanel",Style="width:270px;flex-shrink:0;min-height:0;padding:8px;border:1px solid #8886;border-radius:6px;overflow-x:hidden;overflow-y:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #26282d;display:flex;flex-direction:column;gap:5px;",Children=[..fields]};
  }
  Node CatalogPanel(){
   var children=new List<Node>{new Text("节点库"){Style="font-weight:600;"}};
   foreach(var group in new[]{("流程","flow."),("动作","action."),("数值","value."),("数学","math.")}){children.Add(TextLabel(group.Item1));foreach(var item in AnimationEditorSession.Catalog.Where(x=>x.StartsWith(group.Item2)&&(string.IsNullOrWhiteSpace(catalogSearch.Value)||x.Contains(catalogSearch.Value,StringComparison.OrdinalIgnoreCase)||AnimationEditorSession.NodeLabel(x).Contains(catalogSearch.Value,StringComparison.OrdinalIgnoreCase)))){string type=item;children.Add(new F.Button(AnimationEditorSession.NodeLabel(type),_=>AddNode(type)){Id="AnimationCatalog-"+type,IsSubtle=true,Style="height:28px;justify-content:flex-start;"});}}
   return new Div{Style="width:220px;flex-shrink:0;min-height:0;overflow-x:hidden;overflow-y:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #26282d;display:flex;flex-direction:column;gap:2px;padding:8px;border:1px solid #8886;border-radius:6px;",Children=[..children]};
  }
  // View coordinates and pointer capture are local to this graph, never global desktop input.
  sealed record GNode(JsonNode Raw,string Id,string Type,double X,double Y,AnimationEditorSession.Port[] In,AnimationEditorSession.Port[] Out);
  readonly Ref<Element> graphCanvasRef=new();bool fitPending=true,fitScheduled;List<GNode> graphNodes=[];Element? dragElement;long pointer;GNode? dragging;double anchorX,anchorY,dx,dy,originX,originY;string? wireFrom,wireOut;bool wiring;
  const double NW=150;
  double Z=>zoom.Peek();
  const double HeaderH=54,PortGap=19;static double PortOffset(int index)=>HeaderH+index*PortGap;static double UnscaledNodeHeight(int maxPorts)=>Math.Max(80,HeaderH+maxPorts*PortGap+12);
  double PortY(GNode node,int index)=>(node.Y+PortOffset(index))*Z;
  double NodeHeight(GNode node)=>UnscaledNodeHeight(Math.Max(node.In.Length,node.Out.Length))*Z;
  void ClearWire(){wireFrom=null;wireOut=null;wiring=false;}
  void StartDrag(PointerEvent e,GNode node,string? port){
   if(e.CurrentTarget is not {} element)return;dragElement=element;pointer=e.PointerId;anchorX=e.Position.X;anchorY=e.Position.Y;dx=dy=0;dragging=node;wiring=port!=null;if(port!=null){wireFrom=node.Id;wireOut=port;}
   try{element.SetPointerCapture(pointer);}catch{dragElement=null;dragging=null;}e.PreventDefault();e.StopPropagation();
  }
  void DragMove(PointerEvent e){if(dragElement is not {} element||pointer!=e.PointerId)return;dx=e.Position.X-anchorX;dy=e.Position.Y-anchorY;if(!wiring)element.SetStyleOverride("transform",S($"translate({dx}px,{dy}px)"));Root?.Host?.RequestFrame();e.PreventDefault();e.StopPropagation();}
  void EndDrag(PointerEvent e,bool commit){
   if(dragElement is not {} element||pointer!=e.PointerId||dragging is not {} node)return;dragElement=null;dragging=null;bool wasWire=wiring;wiring=false;if(element.HasPointerCapture(pointer))try{element.ReleasePointerCapture(pointer);}catch{}element.SetStyleOverride("transform","none");
   if(commit&&!wasWire){SelectNode(node.Id);if(Math.Abs(dx)+Math.Abs(dy)>1)Apply(()=>model.Move(Stage,node.Id,node.X-originX+dx/Z,node.Y-originY+dy/Z));}
   else if(commit&&wasWire&&Math.Abs(dx)+Math.Abs(dy)>8&&wireFrom!=null&&wireOut!=null){var portIndex=Array.FindIndex(node.Out,p=>p.Name==wireOut);double x=(node.X+NW)*Z+dx,y=PortY(node,Math.Max(0,portIndex))+dy;var target=graphNodes.SelectMany(n=>n.In.Select((p,i)=>(Node:n,Port:p,D:Math.Pow(n.X*Z-x,2)+Math.Pow(PortY(n,i)-y,2)))).Where(n=>n.Node.Id!=node.Id).OrderBy(n=>n.D).FirstOrDefault();if(target.Node!=null&&target.D<35*35)ConnectInput(target.Node.Id,target.Port.Name);else status.Value="点击或拖到目标输入端口";}else if(!commit)ClearWire();revision.Value++;e.PreventDefault();e.StopPropagation();
  }
  void ConnectInput(string target,string input){if(wireFrom is null||wireOut is null)return;var from=wireFrom;var port=wireOut;Apply(()=>model.Connect(Stage,from,port,target,input));ClearWire();}
  Node Edge(double x1,double y1,double x2,double y2,string id,bool value){double length=Math.Sqrt(Math.Pow(x2-x1,2)+Math.Pow(y2-y1,2));double angle=Math.Atan2(y2-y1,x2-x1)*180/Math.PI;return new Div{Id="animation-edge-"+id,Style=S($"position:absolute;left:{x1}px;top:{y1}px;width:{length}px;height:2px;transform-origin:0% 50%;transform:rotate({angle}deg);background:{(value?"#419e48":"#1683d6")};cursor:pointer;z-index:1;"),OnClick=_=>Apply(()=>model.Disconnect(Stage,id))};}
  Node GraphCard(GNode n){var children=new List<Node>{new Div{Style=S($"height:{HeaderH-8}px;padding:0;margin:0;display:flex;flex-direction:column;justify-content:flex-start;flex-shrink:0;pointer-events:none;"),Children=[new Text(AnimationEditorSession.NodeLabel(n.Type)){Style=S($"font-size:{12*Z}px;line-height:{15*Z}px;font-weight:600;color:#f8f8f8;")},new Text(n.Type){Style=S($"font-size:{9*Z}px;line-height:{12*Z}px;color:#aeb8c4;")}]}};
   for(int i=0;i<n.In.Length;i++){var port=n.In[i];double top=PortOffset(i)*Z;children.Add(new Div{Id="animation-in-"+n.Id+"-"+port.Name,Style=S($"position:absolute;left:-5px;top:{top-5}px;width:10px;height:10px;border-radius:{(port.Value?2:5)}px;background:{(port.Value?"#419e48":"#1683d6")};cursor:crosshair;"),OnPointerDown=e=>{e.StopPropagation();},OnClick=e=>{ConnectInput(n.Id,port.Name);e.StopPropagation();}});children.Add(new Text(port.Name){Style=S($"position:absolute;left:10px;top:{top-6}px;font-size:{9.5*Z}px;color:#d5d9e0;pointer-events:none;")});}
   for(int i=0;i<n.Out.Length;i++){var port=n.Out[i];double top=PortOffset(i)*Z;children.Add(new Div{Id="animation-out-"+n.Id+"-"+port.Name,Style=S($"position:absolute;right:-5px;top:{top-5}px;width:10px;height:10px;border-radius:{(port.Value?2:5)}px;background:{(port.Value?"#419e48":"#1683d6")};cursor:crosshair;"),OnPointerDown=e=>StartDrag(e,n,port.Name),OnPointerMove=DragMove,OnPointerUp=e=>EndDrag(e,true),OnPointerCancel=e=>EndDrag(e,false)});children.Add(new Text(port.Name){Style=S($"position:absolute;right:10px;top:{top-6}px;font-size:{9.5*Z}px;color:#d5d9e0;pointer-events:none;")});}
   var color="#3b3b3b";
   return new Div{Key=n.Id,Id="animation-node-"+n.Id,Style=S($"position:absolute;left:{n.X*Z}px;top:{n.Y*Z}px;width:{NW*Z}px;height:{NodeHeight(n)}px;padding:{7*Z}px {8*Z}px;box-sizing:border-box;display:flex;flex-direction:column;background:{color};border:2px solid {(selected.Value==n.Id?"#60cdff":"#5e6879")};border-radius:6px;z-index:2;cursor:move;"),Children=[..children],OnPointerDown=e=>StartDrag(e,n,null),OnPointerMove=DragMove,OnPointerUp=e=>EndDrag(e,true),OnPointerCancel=e=>EndDrag(e,false)};
  }
  double ComputeFitZoom(){
   var graph=model.CurrentGraph(Stage);if(graph["Nodes"] is not JsonArray arr||arr.Count==0)return 0.85;
   double minY=double.MaxValue,maxY=double.MinValue;
   foreach(var n in arr){double y=AnimationEditorSession.Num(n?["Y"]);int ports=Math.Max(AnimationEditorSession.Inputs(n!).Length,AnimationEditorSession.Outputs(n!).Length);double h=UnscaledNodeHeight(ports);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y+h);}
   double spanH=Math.Max(120,maxY-minY);var rect=graphCanvasRef.Current?.GetBoundingClientRect();double vh=rect is {Height:>60} r?r.Height:382;
   return Math.Clamp((vh-52)/spanH,0.62,0.88);
  }
  Node GraphSurface(){var graph=model.CurrentGraph(Stage);var nodes=graph["Nodes"]!.AsArray();var edges=graph["Connections"]!.AsArray();
   double minRawX=nodes.Count==0?0:nodes.Min(n=>AnimationEditorSession.Num(n?["X"])),minRawY=nodes.Count==0?0:nodes.Min(n=>AnimationEditorSession.Num(n?["Y"]));
   originX=36-minRawX;originY=32-minRawY;
   graphNodes=nodes.Select(n=>new GNode(n!,AnimationEditorSession.Id(n),n?["NodeType"]?.ToString()??"",AnimationEditorSession.Num(n?["X"])+originX,AnimationEditorSession.Num(n?["Y"])+originY,AnimationEditorSession.Inputs(n!),AnimationEditorSession.Outputs(n!))).ToList();
   var visual=new List<Node>();foreach(var edge in edges){var a=graphNodes.FirstOrDefault(n=>n.Id==edge?["SourceNodeId"]?.ToString());var b=graphNodes.FirstOrDefault(n=>n.Id==edge?["TargetNodeId"]?.ToString());if(a==null||b==null)continue;int i=Array.FindIndex(a.Out,p=>p.Name==edge?["SourcePort"]?.ToString()),j=Array.FindIndex(b.In,p=>p.Name==edge?["TargetPort"]?.ToString());if(i<0||j<0)continue;visual.Add(Edge((a.X+NW)*Z,PortY(a,i),b.X*Z,PortY(b,j),edge?["ConnectionId"]?.ToString()??"",a.Out[i].Value));}
   visual.AddRange(graphNodes.Select(GraphCard));double maxBottom=graphNodes.Count==0?280:graphNodes.Max(n=>n.Y+UnscaledNodeHeight(Math.Max(n.In.Length,n.Out.Length)));
   double width=Math.Max(560,graphNodes.Count==0?560:graphNodes.Max(n=>n.X+NW+36)*Z+16),height=Math.Max(320,maxBottom*Z+32);
   var minimap=graphNodes.Select(n=>(Node)new Div{Style=S($"position:absolute;left:{n.X*Z/width*96}px;top:{n.Y*Z/height*60}px;width:{Math.Max(3,NW*Z/width*96)}px;height:{Math.Max(3,NodeHeight(n)/height*60)}px;background:#607f96;border-radius:1px;")}).ToArray();
   if(fitPending&&!fitScheduled&&Root is {} rr){fitScheduled=true;rr.RequestAfterLayout(()=>{fitScheduled=false;if(!fitPending||released)return;fitPending=false;zoom.Value=ComputeFitZoom();revision.Value++;});}
   return new Div{Id="AnimationGraphCanvas",Style="position:relative;flex:1;min-width:0;min-height:0;border:1px solid "+(Dark?"#7779":"#00000033")+";border-radius:6px;overflow:hidden;display:flex;flex-direction:column;",Children=[new Div{Id="GraphCanvas",Ref=graphCanvasRef,Style="flex:1;min-height:0;overflow:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #282a2f;background:#343434;",OnWheel=OnGraphWheel,OnPinch=OnGraphPinch,Children=[new Div{Id="AnimationGraphSurface",Style=S($"position:relative;width:{width}px;height:{height}px;"),Children=[..visual]}]},new Div{Style="position:absolute;bottom:8px;right:8px;width:104px;height:68px;background:#2c3037e6;border:1px solid #7779;border-radius:4px;pointer-events:none;",Children=[..minimap]},new Div{Style=$"position:absolute;left:8px;bottom:8px;background:{(Dark?"#2c3037d8":"#ffffffd8")};border-radius:4px;padding:3px;",Children=[Row(Button("AnimationZoomOut","−",()=>{fitPending=false;zoom.Value=Math.Max(.25,zoom.Peek()-.1);}),new Text((zoom.Value*100).ToString("0")+"%"){Id="AnimationZoomLabel",Style="font-size:12px;"},Button("AnimationZoomIn","+",()=>{fitPending=false;zoom.Value=Math.Min(2,zoom.Peek()+.1);}),Button("AnimationZoomFit","适应",()=>{fitPending=false;zoom.Value=ComputeFitZoom();}),Button("AnimationZoomReset","100%",()=>{fitPending=false;zoom.Value=1;}))]}]};
  }
  void OnGraphWheel(WheelEvent e)
  {
   if(e.Modifiers.HasFlag(KeyModifiers.Control)){
    e.PreventDefault();e.StopPropagation();
    if(Environment.TickCount64-lastGraphPinchTicks<150)return;
    double factor=Math.Exp(Math.Clamp(-e.DeltaY,-160,160)*(e.IsPrecise?0.005:0.0025));
    fitPending=false;zoom.Value=Math.Clamp(zoom.Peek()*factor,0.25,2.0);return;
   }
   // Two-finger touchpad scroll / mouse wheel pan (Shift maps vertical wheel to horizontal pan).
   var c=graphCanvasRef.Current?.ScrollController;if(c is null)return;
   double dx=e.DeltaX,dy=e.DeltaY;
   if(e.Modifiers.HasFlag(KeyModifiers.Shift)&&Math.Abs(dx)<0.01) {dx=dy;dy=0;}
   if(Math.Abs(dx)<0.001&&Math.Abs(dy)<0.001)return;
   var max=c.MaxOffset;
   double nx=Math.Clamp(c.OffsetX+dx,0,max.X),ny=Math.Clamp(c.OffsetY+dy,0,max.Y);
   e.PreventDefault();
   if(Math.Abs(nx-c.OffsetX)>0.001||Math.Abs(ny-c.OffsetY)>0.001){c.JumpTo(nx,ny);Root?.Host?.RequestFrame();}
  }
  void OnGraphPinch(PinchEvent e)
  {
   e.PreventDefault();e.StopPropagation();
   lastGraphPinchTicks=Environment.TickCount64;
   double scale=(double)e.Scale;
   if(e.Phase==GesturePhase.Started){lastGraphPinchScale=Math.Max(0.01,scale);return;}
   double ratio=scale>0.01&&lastGraphPinchScale>0.01?scale/lastGraphPinchScale:1+(double)e.DeltaScale;
   if(scale>0.01)lastGraphPinchScale=scale;
   if(!double.IsFinite(ratio)||ratio<=0)return;
   zoom.Value=Math.Clamp(zoom.Peek()*ratio,0.25,2.0);
  }
  Node PreviewPanel(){_=previewRevision.Value;var actual=Root?.Host?.Window.ClientSize;double availableW=Math.Max(200,(actual?.Width??1280)-240),availableH=152;double ratio=layout.WindowWidth/layout.WindowHeight;double h=Math.Min(availableH,availableW/ratio)*previewZoom.Value,w=h*ratio;
   if(preview is null&&runtime is not null)preview=new FrontedCanvas{Key="animation-preview-"+previewRevision.Peek(),Layout=layout,Resources=resources,Bindings=bindings,InitialWidth=w,InitialHeight=h,TrackWindowSize=false,BehaviorRuntime=runtime};
   return new Div{Id="PreviewBorder",Style="flex:1;min-width:0;min-height:0;position:relative;border:1px solid #8886;border-radius:6px;display:flex;flex-direction:column;overflow:hidden;",Children=[new Text("动画预览 · 合成比赛"){Style="font-weight:600;margin:6px;"},new Div{Style="flex:1;min-height:0;display:flex;flex-direction:column;justify-content:center;align-items:center;overflow:hidden;background:#1b1c20;",Children=preview is null?[]:[preview]},new Div{Style="position:absolute;bottom:6px;right:6px;",Children=[Row(Button("AnimationPreviewZoomOut","−",()=>{previewZoom.Value=Math.Max(.5,previewZoom.Peek()-.1);ResetPreview();}),Button("AnimationPreviewZoomIn","+",()=>{previewZoom.Value=Math.Min(2,previewZoom.Peek()+.1);ResetPreview();}),Button("AnimationPreviewZoomReset","100%",()=>{previewZoom.Value=1;ResetPreview();}))]}]};
  }
  Node LogPanel(){_=logRevision.Value;return new Div{Style="width:200px;flex-shrink:0;min-height:0;display:flex;flex-direction:column;gap:4px;padding:6px;border:1px solid #8886;border-radius:6px;",Children=[Row(new Text("执行日志"){Style="font-weight:600;"},Button("AnimationClearLog","清空",()=>{log.Clear();logRevision.Value++;})),new Div{Style="flex:1;min-height:0;overflow-x:hidden;overflow-y:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #26282d;display:flex;flex-direction:column;gap:4px;",Children=[..log.Select(s=>(Node)TextLabel(s))]}]};}
  static Node DialogBody(string text)=>new Div{Style="display:flex;flex-direction:column;gap:8px;",Children=[..text.Split('\n').Where(s=>s.Length>0).Select(s=>(Node)new Text(s){Style="font-size:13px;line-height:20px;"})]};
  Node CloseDialog()=>NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
   Title="关闭前台行为设计器",
   Content=DialogBody(closeDialogError is null?"动画修改尚未保存。要保存全部阶段、放弃本次修改，还是继续编辑？":"无法保存修改："+closeDialogError+"\n请修正后重试，或选择放弃修改。"),
   PrimaryText="保存并关闭",SecondaryText="放弃",CloseText="取消",DefaultButton=F.ContentDialogButton.Primary,LightDismiss=false,
   PrimaryId="AnimationCloseSave",SecondaryId="AnimationCloseDiscard",CloseId="AnimationCloseCancel",
   ValidatePrimary=()=>Save(),
   OnPrimary=()=>CloseNow(false),
   OnSecondary=()=>{allowClose=true;window.Close();},
   OnClose=()=>{}
  },true,v=>dirtyCloseOpen.Value=v,()=>{dirtyCloseOpen.Value=false;revision.Value++;},()=>Root);
  Node HelpDialog()=>NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
   Title="动画节点编辑器帮助",
   Content=DialogBody("从左侧节点库点击添加节点；拖动节点改变位置，从右侧输出端口拖到左侧输入端口（或先点输出、再点输入）建立连线。蓝色为流程端口，绿色为数值端口。点击连线可断开，选中节点后在右侧编辑参数。\n触控板支持：双指滑动平移画布，Ctrl + 双指滚动或双指捏合缩放画布。\n下方预览使用合成比赛数据，不会改动直播；各阶段可独立预览。保存会校验并应用全部阶段。"),
   PrimaryText="知道了",DefaultButton=F.ContentDialogButton.Primary,LightDismiss=true,Width=560,PrimaryId="AnimationHelpClose",
   OnPrimary=()=>helpOpen.Value=false
  },true,v=>helpOpen.Value=v,()=>{helpOpen.Value=false;revision.Value++;},()=>Root);
  protected override Node Build(){
   _=revision.Value;
   if(Root is {} themeRoot)global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(themeRoot,Dark?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);
   var tabs=model.Stages.Select((s,i)=>(Node)new F.Button(s.Label,_=>ChooseStage(i)){Id="AnimationTab-"+s.Graph,IsAccent=stageIndex.Value==i,IsSubtle=stageIndex.Value!=i,Style="height:36px;"}).ToArray();
   var toolbar=Row(Button("AnimationDelete","删除节点",RemoveSelected),Button("AnimationDuplicate","复制节点",DuplicateSelected),Button("AnimationStartEnd","添加开始/结束",()=>Apply(()=>model.StartEnd(Stage))),Button("AnimationRunPreview","运行预览",()=>RunPreview(Stage)),Button("AnimationStopPreview","停止预览",()=>{runtime?.CancelActiveAnimations();Log("已停止预览");}),Button("AnimationResetTarget","重置当前目标",ResetCurrentTarget),Button("AnimationResetAll","重置全部",ResetPreview),Button("AnimationValidate","校验",Validate),Button("AnimationUndo","撤销",()=>Apply(model.Document.Undo)),Button("AnimationRedo","重做",()=>Apply(model.Document.Redo)),Button("AnimationSave","保存",()=>Save(),true));
   var children=new List<Node>{};
   if(!embedded){string iconPath=Path.Combine(Path.GetDirectoryName(resources.ResourceRoot)??resources.ResourceRoot,"Assets","icon.png");children.Add(new F.FluentTitleBar{Height=35,Title="前台行为设计器 · "+model.Title,IconSource=File.Exists(iconPath)?ImageSource.FromFile(iconPath):null,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,Content=new Div{Style="flex:1;"}});}
   if(model.Kind=="Loop")children.Add(Row(Button("AnimationPreviewStart","预览开始动画",()=>RunPreview("StartGraph")),Button("AnimationPreviewLoopOnce","预览循环一次",()=>RunPreview("LoopGraph")),Button("AnimationStartLoop","开始循环预览",()=>RunPreview("LoopStart")),Button("AnimationStopLoop","停止循环预览",()=>RunPreview("LoopStop")),Button("AnimationPreviewStop","预览停止动画",()=>RunPreview("StopGraph")),Button("AnimationPreviewReset","重置预览",ResetPreview)));
   children.Add(new Div{Id="AnimationTabs",Style="display:flex;flex-direction:row;align-items:center;gap:4px;height:44px;flex-shrink:0;border-bottom:1px solid #8886;",Children=[..tabs]});
   children.Add(new Div{Style="height:44px;flex-shrink:0;overflow-x:auto;overflow-y:hidden;",Children=[toolbar]});
   Node propertyNode=PropertiesPanel();if(outerActionPanelId is not null)propertyNode=new Div{Id=outerActionPanelId,Style="display:flex;flex-shrink:0;min-height:0;align-self:stretch;",Children=[propertyNode]};
   children.Add(new Div{Style="flex:1;min-height:0;display:flex;flex-direction:row;gap:8px;",Children=[CatalogPanel(),GraphSurface(),propertyNode]});
   children.Add(new Div{Style="height:200px;flex-shrink:0;min-height:80px;display:flex;flex-direction:row;gap:8px;",Children=[PreviewPanel(),LogPanel()]});
   children.Add(embedded?Row(new Text(status.Value){Style="flex:1;font-size:12px;"}):Row(new Text(status.Value){Style="flex:1;font-size:12px;"},Button("AnimationEditorHelpButton","帮助",()=>helpOpen.Value=true)));
   if(dirtyCloseOpen.Value)children.Add(CloseDialog());if(helpOpen.Value)children.Add(HelpDialog());if(Root is {} root&&overlay is not null)children.Add(overlay(root));
   return new Div{Style=S($"width:100%;height:100%;min-height:0;padding:{(embedded?8:10)}px;display:flex;flex-direction:column;gap:6px;overflow:hidden;background:{(Dark?"#202020":"#f3f3f3")};"),Children=[..children]};
  }
 }
}





