using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class BehaviorEditor
 {
  void OpenGraphCanvas(){var set=setIndex.Value;var b=behaviorIndex.Value;var graph=graphName.Value;var w=new Window(new WindowOptions{Title="动画节点画布 - "+graph,Size=new Size(1200,750),MinWidth=750,MinHeight=480,Resizable=true});w.Content=new GraphCanvasEditor(doc,set,b,graph);w.Show();}
  sealed class GraphCanvasEditor(FrontedBehaviorDocument document,int set,int behavior,string graphName):Component
  {
   readonly State<int> rev=new(0);readonly State<string> status=new(""),selected=new(""),newType=new("action.animateProperty");
   sealed record GraphNode(string Id,string Type,int Index,double X,double Y,string[] Outputs);
   Element? active;long pointer;double sx,sy,dx,dy;GraphNode? dragging;string? wirePort;double originX,originY;IReadOnlyList<GraphNode> rendered=[];
   const double NW=184,NH=92;
   protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);document.Changed+=OnDocumentChanged;}
   protected override void OnUnmount()=>document.Changed-=OnDocumentChanged;
   void OnDocumentChanged(){rev.Value++;}
   void Apply(Action change){try{change();status.Value="已更新";}catch(Exception e){status.Value=e.Message;}}
   static double Number(JsonNode? node)=>node is null?0:double.TryParse(node.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)?value:0;
   static string Style(FormattableString s)=>s.ToString(System.Globalization.CultureInfo.InvariantCulture);
   static Node Line(double x1,double y1,double x2,double y2,string color,int index,Action? remove=null){var length=Math.Sqrt(Math.Pow(x2-x1,2)+Math.Pow(y2-y1,2));var angle=Math.Atan2(y2-y1,x2-x1)*180/Math.PI;return new Div{Key="edge-"+index,Id="graph-edge-"+index,Style=Style($"position:absolute;left:{x1}px;top:{y1}px;width:{length}px;height:3px;background:{color};transform-origin:0% 50%;transform:rotate({angle}deg);z-index:1;cursor:pointer;"),OnClick=remove is null?null:_=>remove()};}
   static string[] Ports(string type,JsonArray? edges,string id){var used=edges?.Where(e=>e?["SourceNodeId"]?.ToString()==id).Select(e=>e?["SourcePort"]?.ToString()??"").Where(p=>p.Length>0)??[];var defined=type switch{"flow.end"=>Array.Empty<string>(),"flow.if"=>["True","False"],"flow.parallel"=>["Branch1","Branch2","Branch3","Branch4","Out"],_=>["Out"]};return defined.Concat(used).Distinct(StringComparer.Ordinal).ToArray();}
   static double PortY(GraphNode n,string p){var i=Array.IndexOf(n.Outputs,p);return n.Y+28+Math.Max(0,i)*19;}
   void Start(PointerEvent e,GraphNode n,string? port){if(e.CurrentTarget is not {} element)return;active=element;pointer=e.PointerId;sx=e.Position.X;sy=e.Position.Y;dx=dy=0;dragging=n;wirePort=port;try{element.SetPointerCapture(pointer);}catch{active=null;dragging=null;}e.PreventDefault();e.StopPropagation();}
   void Move(PointerEvent e){if(active is not {} element||pointer!=e.PointerId)return;dx=e.Position.X-sx;dy=e.Position.Y-sy;element.SetStyleOverride("transform",Style($"translate({dx}px,{dy}px)"));Root?.Host?.RequestFrame();e.PreventDefault();e.StopPropagation();}
   void Stop(PointerEvent e,bool commit){if(active is not {} element||pointer!=e.PointerId||dragging is not {} n)return;var port=wirePort;active=null;dragging=null;wirePort=null;if(element.HasPointerCapture(pointer))element.ReleasePointerCapture(pointer);element.SetStyleOverride("transform","none");if(commit){if(port is null){selected.Value=n.Id;if(Math.Abs(dx)+Math.Abs(dy)>1)Apply(()=>document.MoveNode(set,behavior,graphName,n.Index,n.X-originX+dx,n.Y-originY+dy));}else{var x=n.X+NW+dx;var y=PortY(n,port)+dy;var target=rendered.Where(t=>t.Id!=n.Id&&t.Type!="flow.start").OrderBy(t=>Math.Pow(t.X-x,2)+Math.Pow(t.Y+25-y,2)).FirstOrDefault(t=>Math.Abs(t.X-x)<36&&Math.Abs(t.Y+25-y)<34);if(target!=null)Apply(()=>document.Connect(set,behavior,graphName,n.Id,port,target.Id,"In"));else status.Value="请将输出端拖到目标左侧输入端";}}e.PreventDefault();e.StopPropagation();}
   Node Card(GraphNode n){var children=new List<Node>{new Text(n.Type){Style="font-size:12px;font-weight:600;color:white;"},new Text(n.Id[..Math.Min(8,n.Id.Length)]){Style="font-size:10px;color:#c4c8d9;"}};if(n.Type!="flow.start")children.Add(new Div{Id="graph-in-"+n.Id,Style="position:absolute;left:-7px;top:19px;width:12px;height:12px;background:#70aefa;border-radius:50%;"});foreach(var port in n.Outputs){var p=port;children.Add(new Div{Id="graph-out-"+n.Id+"-"+p,Style=Style($"position:absolute;right:-7px;top:{PortY(n,p)-n.Y-6}px;width:12px;height:12px;background:#e2aaff;border-radius:50%;cursor:crosshair;"),OnPointerDown=e=>Start(e,n,p),OnPointerMove=Move,OnPointerUp=e=>Stop(e,true),OnPointerCancel=e=>Stop(e,false)});children.Add(new Text(p){Style=Style($"position:absolute;right:9px;top:{PortY(n,p)-n.Y-8}px;font-size:10px;color:#d5d1ec;")});}return new Div{Key=n.Id,Id="graph-node-"+n.Id,Style=Style($"position:absolute;left:{n.X}px;top:{n.Y}px;width:{NW}px;height:{Math.Max(NH,40+n.Outputs.Length*19)}px;padding:9px;background:#30394e;border-radius:8px;border:1px solid {(selected.Value==n.Id?"#85baff":"#4e5b74")};z-index:2;cursor:move;flex-direction:column;gap:5px;"),OnPointerDown=e=>Start(e,n,null),OnPointerMove=Move,OnPointerUp=e=>Stop(e,true),OnPointerCancel=e=>Stop(e,false),Children=[..children]};}
   Node NodeTypeSelector(){string[] types=["flow.start","flow.end","flow.if","flow.parallel","flow.delay","action.setProperty","action.resetProperty","action.animateProperty"];var combo=new AwA.FluentUI.ComboBox(types){SelectedIndex=Math.Max(0,Array.IndexOf(types,newType.Value))};combo.SelectedIndexChanged=i=>{combo.SelectedIndex=i;newType.Value=types[Math.Clamp(i,0,types.Length-1)];};return combo;}
   protected override Node Build(){_=rev.Value;var sets=document.Snapshot()["ControlBehaviorSets"]?.AsArray();var graph=sets is not null&&set<sets.Count&&sets[set]?["Behaviors"] is JsonArray bs&&behavior<bs.Count?bs[behavior]?[graphName]:null;var nodes=graph?["Nodes"] as JsonArray;var edges=graph?["Connections"] as JsonArray;var list=new List<GraphNode>();if(nodes!=null)for(int i=0;i<nodes.Count;i++){var n=nodes[i]!;var id=n["NodeId"]?.ToString()??"";var type=n["NodeType"]?.ToString()??"";list.Add(new(id,type,i,Number(n["X"]),Number(n["Y"]),Ports(type,edges,id)));}originX=40-Math.Min(0,list.Count==0?0:list.Min(n=>n.X));originY=40-Math.Min(0,list.Count==0?0:list.Min(n=>n.Y));rendered=list.Select(n=>n with{X=n.X+originX,Y=n.Y+originY}).ToArray();var visuals=new List<Node>();if(edges!=null)for(int i=0;i<edges.Count;i++){var e=edges[i];var a=rendered.FirstOrDefault(n=>n.Id==e?["SourceNodeId"]?.ToString());var b=rendered.FirstOrDefault(n=>n.Id==e?["TargetNodeId"]?.ToString());if(a is null||b is null)continue;var index=i;visuals.Add(Line(a.X+NW,PortY(a,e?["SourcePort"]?.ToString()??"Out"),b.X,b.Y+25,"#86adf0",i,()=>Apply(()=>document.Disconnect(set,behavior,graphName,index))));}visuals.AddRange(rendered.Select(Card));var width=Math.Max(1100,rendered.Count==0?1100:rendered.Max(n=>n.X)+NW+80);var height=Math.Max(620,rendered.Count==0?620:rendered.Max(n=>n.Y)+180);return new Div{Style="width:100%;height:100%;flex-direction:column;gap:8px;padding:10px;background:#e9eef4;",Children=[Row(Button("撤销",()=>Apply(document.Undo)),Button("重做",()=>Apply(document.Redo)),NodeTypeSelector(),Button("新增节点",()=>Apply(()=>document.AddNode(set,behavior,graphName,newType.Value,100,80))),Button("删除选中节点",()=>{var n=rendered.FirstOrDefault(n=>n.Id==selected.Value);if(n!=null)Apply(()=>document.RemoveNode(set,behavior,graphName,n.Index));})),TourTarget(Label("拖动节点调整位置；拖动紫色输出端到蓝色输入端；点选连线删除。"),"AnimationEditorHelpButton"),new Div{Style="flex:1;min-height:0;overflow:auto;background:#1a2231;",Children=[new Div{Style=Style($"position:relative;width:{width}px;height:{height}px;"),Children=[..visuals]}]},Label(status.Value)]};}
  }
 }
}







