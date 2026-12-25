// GPL-3.0 native AwA port of original SmartBP RegionEditorWindow (27d200c).
using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using F=AwA.FluentUI;
using System.Globalization;
namespace NeoBPSys.AwAUI;

public sealed record SmartBpEditorImage(OcrFrame Gray,ImageSource Visual)
{
    public static SmartBpEditorImage FromFrame(OcrFrame frame)=>new(frame,ImageSource.FromBytes(OcrFramePreview.Encode(frame)));
    public static SmartBpEditorImage FromExample(){using var stream=typeof(OcrFrame).Assembly.GetManifestResourceStream("NeoBPSys.Ocr.Assets.BpRecognitionRegionExample.png")??throw new InvalidDataException("Bundled original SmartBP example missing.");using var data=new MemoryStream();stream.CopyTo(data);var bytes=data.ToArray();return new(OcrFrame.Decode(bytes),ImageSource.FromBytes(bytes));}
    public static async Task<SmartBpEditorImage> LoadAsync(string path,CancellationToken token=default)
    {
       var f=new FileInfo(path);if(!f.Exists||f.Length>64*1024*1024)throw new IOException("Image absent or exceeds 64 MiB.");
       var bytes=await File.ReadAllBytesAsync(f.FullName,token);var gray=OcrFrame.Decode(bytes);return new(gray,ImageSource.FromBytes(bytes));
    }
}
public sealed record SmartBpEditorContactResult(ImageSource Preview,string Text);

/// <summary>Content of a real independent native owned window. All geometry is based on the fixed
/// source frame. No timer, continuously captured window, or OCR is started by this editor.</summary>
public sealed partial class SmartBpRegionEditorWindow:Component
{
    public required SmartBpRegionEditorDraft Draft{get;init;}
    public required SmartBpEditorImage InitialImage{get;init;}
    public required double InitialScale{get;init;}
    public required Func<bool> ThemeDark{get;init;}
    public required Action<SmartBpRecognitionLayoutProfile> Save{get;init;}
    public required Action Cancel{get;init;}
    public bool IsTutorial{get;init;}
    public string Locale{get;init;}="zh-CN";
    public Func<string,string>? Localize{get;init;}
    public Func<CancellationToken,Task<SmartBpEditorImage?>>? PickImage{get;init;}
    public Func<CancellationToken,Task<SmartBpRecognitionLayoutProfile?>>? Import{get;init;}
    public Func<SmartBpRecognitionLayoutProfile,CancellationToken,Task<string?>>? Export{get;init;}
    public Func<OcrFrame,SmartBpRecognitionLayoutProfile,CancellationToken,Task<SmartBpEditorContactResult>>? RecognizeContact{get;init;}
    public Func<UIRoot?,Node?>? BuildTour{get;init;}
    public Action<UIRoot?>? MeasureTour{get;init;}
    public UIRoot? RenderRoot=>Root;
    SmartBpEditorImage? image;
    double scale;
    readonly State<int> revision=new(0);
    readonly State<bool> advanced=new(false),busy=new(false);
    readonly State<object?> treeSelection=new((object?)null);
    readonly State<string> coordinateText=new("");
    readonly State<string> status=new("");
    readonly State<SmartBpEditorContactResult?> contact=new((SmartBpEditorContactResult?)null);
    readonly CancellationTokenSource lifetime=new();
    Element? capture;long pointer;Point dragPoint;SmartBpRecognitionRegionRect? startRect,liveRect;SmartBpRecognitionRegion dragRegion;SmartBpRegionDragHandle handle;
    string x="",y="",w="",h="";
    bool mounted;
    readonly Dictionary<SmartBpRecognitionRegion,string> ids=SmartBpRegionEditorDraft.OrderedRegions.ToDictionary(v=>v,SmartBpRegionProfileCodec.Id);
    static string fallback(string k)=>k switch{
      "Title"=>"识别区域编辑（SmartBP OCR 识别区域编辑器）","Rule"=>"当前结构：7个可编辑节点（支持任意层级与数量）","Selection"=>"节点选择","Template"=>"一键应用到同模板元素","NotInGroup"=>"当前节点未处于模板组。","Coordinates"=>"当前框相对坐标","Help"=>"操作说明： 1. 拖动框内部可移动 2. 拖动边缘8个点可缩放 3. 小框会被限制在所属大框内 4. 仅当前帧预览，不实时捕获","Save"=>"保存","Cancel"=>"取消",
      "PhaseTop"=>"顶部阶段识别区域","TopCenterStatus"=>"顶部中央 BP 生命周期状态区域","TopLeftStatus"=>"左上角赛后状态区域","LeftTop"=>"左上：禁用监管者","RightTop"=>"右上：禁用求生者","LeftBottom"=>"左下：求生者选择与分配","RightBottom"=>"右下：监管者选择",_=>k};
    string T(string key)=>Localize?.Invoke(key) is {Length:>0} text?text:SmartBpRegionEditorStrings.Get(Locale,key)??fallback(key);
    string Label(SmartBpRecognitionRegion r)=>T(r.ToString());
    string Bg=>ThemeDark()?"#282828":"#fbfbfb";
    string Fg=>ThemeDark()?"#fff":"#1b1b1b";
    string Muted=>ThemeDark()?"#c9c9c9":"#5d5d5d";
    string Border=>ThemeDark()?"#3f3f46":"#d5d5d5";
    SmartBpEditorImage Scene=>image??=InitialImage;
    double ViewW=>Scene.Gray.Width*(scale>0?scale:InitialScale);
    double ViewH=>Scene.Gray.Height*(scale>0?scale:InitialScale);
    protected override void OnMount(){mounted=true;scale=InitialScale;ReadNumbers();if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);if(Root is {} root){global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(root,ThemeDark()?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);root.LayoutCompleted+=TourLayout;}if(HostWindow is {} window)window.NonClientHitTest=HitTest;revision.Value++;}
    void TourLayout(UIRoot? r)=>MeasureTour?.Invoke(r);
    protected override void OnUnmount(){mounted=false;ReleaseCapture();lifetime.Cancel();lifetime.Dispose();if(Root is {} root)root.LayoutCompleted-=TourLayout;if(HostWindow is {} window)window.NonClientHitTest=null;image=null;contact.Value=null;}
    WindowHitTestKind HitTest(Point p){if(Root?.Host is not {} host||HostWindow is not {} win)return WindowHitTestKind.Client;var size=host.Window.ClientSize;if(!win.IsMaximized){bool l=p.X<5,r=p.X>=size.Width-5,t=p.Y<5,b=p.Y>=size.Height-5;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}return p.Y<35&&p.X<size.Width-135?WindowHitTestKind.Caption:WindowHitTestKind.Client;}
    static string P(double v)=>v.ToString("0.###",CultureInfo.InvariantCulture)+"px";
    static string N(double v)=>(100*v).ToString("0.######",CultureInfo.InvariantCulture);
    static Text Text(string content,string style="")=>new(content){Style=style};
    static F.Button Btn(string text,string id,Action action,string style="")=>new(text,_=>action()){Id=id,Style=style};
    static Div Row(params Node[] items)=>new(){Style="display:flex;flex-direction:row;align-items:center;gap:8px;flex-wrap:wrap;",Children=[..items]};
    string Coordinates(SmartBpRecognitionRegionRect r)=>string.Format(CultureInfo.InvariantCulture,SmartBpRegionEditorStrings.Get(Locale,"CoordinateFormat")??SmartBpRegionEditorStrings.Get("zh-CN","CoordinateFormat")!,Label(Draft.Selected),100*r.X,100*r.Y,100*r.Width,100*r.Height);
    sealed partial class CoordinateView:Component{public required State<string> Value{get;init;}protected override Node Build()=>new Text(Value.Value){Id="SmartBpRegionCoordinates",Style="font-family:Consolas, 'Microsoft YaHei UI';font-size:14px;line-height:17px;white-space:pre-wrap;"};}
    void ReadNumbers(){var r=Draft.Rect(Draft.Selected);x=N(r.X);y=N(r.Y);w=N(r.Width);h=N(r.Height);coordinateText.Value=Coordinates(r);}
    void Select(SmartBpRecognitionRegion id){ReleaseCapture();Draft.Select(id);treeSelection.Value=id;ReadNumbers();revision.Value++;}
    void ApplyNumbers(){try{double Read(string t)=>double.Parse(t,CultureInfo.InvariantCulture)/100;Draft.Commit(Draft.Selected,new(){X=Read(x),Y=Read(y),Width=Read(w),Height=Read(h)},Scene.Gray.Width,Scene.Gray.Height);ReadNumbers();status.Value="已编辑（尚未保存）";revision.Value++;}catch(Exception ex){status.Value=ex.Message;}}
    void ReplaceProfile(SmartBpRecognitionLayoutProfile profile){ReleaseCapture();Draft.Replace(profile);ReadNumbers();revision.Value++;}
    void CommitSave(){if(busy.Peek())return;try{Save(Draft.Snapshot());}catch(Exception ex){status.Value=ex.Message;}}
    void ReleaseCapture(){var el=capture;capture=null;startRect=null;liveRect=null;if(el!=null&&el.HasPointerCapture(pointer))el.ReleasePointerCapture(pointer);}
    Element? Find(Element root,string id){if(root.Id==id)return root;foreach(var child in root.Children)if(Find(child,id)is {} found)return found;return null;}
    Element? Id(string id)=>Root?.RootElement is {} r?Find(r,id):null;
    string OverlayId(SmartBpRecognitionRegion id)=>"SmartBpRegionOverlay-"+id;
    double GripSize=>10*(scale>0?scale:InitialScale);
    double Stroke=>Math.Max(.5,scale>0?scale:InitialScale);
    static readonly SmartBpRegionDragHandle[] Handles=Enum.GetValues<SmartBpRegionDragHandle>().Where(v=>v!=SmartBpRegionDragHandle.Move).ToArray();
    static string HandleId(SmartBpRegionDragHandle v)=>"SmartBpRegionHandle-"+v;
    (double X,double Y) HandlePosition(SmartBpRecognitionRegionRect r,SmartBpRegionDragHandle k){double l=r.X*ViewW,t=r.Y*ViewH,rr=(r.X+r.Width)*ViewW,b=(r.Y+r.Height)*ViewH;return(k is SmartBpRegionDragHandle.TopLeft or SmartBpRegionDragHandle.Left or SmartBpRegionDragHandle.BottomLeft?l:k is SmartBpRegionDragHandle.TopRight or SmartBpRegionDragHandle.Right or SmartBpRegionDragHandle.BottomRight?rr:(l+rr)/2,k is SmartBpRegionDragHandle.TopLeft or SmartBpRegionDragHandle.Top or SmartBpRegionDragHandle.TopRight?t:k is SmartBpRegionDragHandle.BottomLeft or SmartBpRegionDragHandle.Bottom or SmartBpRegionDragHandle.BottomRight?b:(t+b)/2);}
    static string Cursor(SmartBpRegionDragHandle k)=>k switch{SmartBpRegionDragHandle.TopLeft or SmartBpRegionDragHandle.BottomRight=>"nwse-resize",SmartBpRegionDragHandle.TopRight or SmartBpRegionDragHandle.BottomLeft=>"nesw-resize",SmartBpRegionDragHandle.Top or SmartBpRegionDragHandle.Bottom=>"ns-resize",SmartBpRegionDragHandle.Left or SmartBpRegionDragHandle.Right=>"ew-resize",_=>"move"};
    string RectStyle(SmartBpRecognitionRegionRect r)=>$"position:absolute;left:{P(r.X*ViewW)};top:{P(r.Y*ViewH)};width:{P(r.Width*ViewW)};height:{P(r.Height*ViewH)};box-sizing:border-box;";
    void SetRect(Element? el,SmartBpRecognitionRegionRect r){if(el==null)return;el.SetStyleOverride("left",P(r.X*ViewW));el.SetStyleOverride("top",P(r.Y*ViewH));el.SetStyleOverride("width",P(r.Width*ViewW));el.SetStyleOverride("height",P(r.Height*ViewH));}
    void DrawLive(SmartBpRecognitionRegionRect r){SetRect(Id(OverlayId(dragRegion)),r);SetRect(Id("SmartBpRegionSelection"),r);foreach(var k in Handles){var p=HandlePosition(r,k);if(Id(HandleId(k))is {} h){h.SetStyleOverride("left",P(p.X-GripSize/2));h.SetStyleOverride("top",P(p.Y-GripSize/2));}}coordinateText.Value=Coordinates(r);Root?.Host?.RequestFrame();}
    void Begin(PointerEvent e,SmartBpRegionDragHandle h){if(busy.Peek()||e.Button!=PointerButtons.Left||e.CurrentTarget is not {} el)return;ReleaseCapture();capture=el;pointer=e.PointerId;dragPoint=e.Position;dragRegion=Draft.Selected;startRect=Draft.Rect(dragRegion);liveRect=startRect;handle=h;try{el.SetPointerCapture(pointer);}catch{ReleaseCapture();}e.PreventDefault();e.StopPropagation();}
    void Move(PointerEvent e){if(capture==null||pointer!=e.PointerId||startRect is not {} original)return;liveRect=SmartBpRegionEditorDraft.Drag(original,handle,(e.Position.X-dragPoint.X)/ViewW,(e.Position.Y-dragPoint.Y)/ViewH,Scene.Gray.Width,Scene.Gray.Height);DrawLive(liveRect);e.PreventDefault();e.StopPropagation();}
    void End(PointerEvent e,bool commit){if(capture==null||pointer!=e.PointerId)return;var rect=liveRect;var original=startRect;var region=dragRegion;ReleaseCapture();if(commit&&rect!=null&&original!=null&&(Math.Abs(rect.X-original.X)+Math.Abs(rect.Y-original.Y)+Math.Abs(rect.Width-original.Width)+Math.Abs(rect.Height-original.Height)>1e-10)){Draft.Commit(region,rect,Scene.Gray.Width,Scene.Gray.Height);ReadNumbers();status.Value="已编辑（尚未保存）";}else if(original!=null)DrawLive(original);revision.Value++;e.PreventDefault();e.StopPropagation();}
    Div Grip(string id,string style,SmartBpRegionDragHandle h)=>new(){Id=id,Style=style,OnPointerDown=e=>Begin(e,h),OnPointerMove=Move,OnPointerUp=e=>End(e,true),OnPointerCancel=e=>End(e,false)};
    Node Canvas(){var r=Draft.Rect(Draft.Selected);var list=new List<Node>{new Image{Source=Scene.Visual,Style=$"position:absolute;left:0;top:0;width:{P(ViewW)};height:{P(ViewH)};opacity:.58;object-fit:fill;pointer-events:none;"}};
       foreach(var id in ids.Keys){bool selected=Draft.Selected==id;list.Add(new Div{Id=OverlayId(id),Key="overlay-"+id,Style=RectStyle(Draft.Rect(id))+$"z-index:{(selected?10:3)};pointer-events:none;border:{(selected?P(2*Stroke)+" solid #f8fafc":P(Stroke)+" solid #3b82f6")};background:{(selected?"rgba(125,211,252,.51)":"rgba(59,130,246,.259)")};"});}
       list.Add(Grip("SmartBpRegionSelection",RectStyle(r)+$"z-index:11;cursor:move;border:{P(2*Stroke)} solid #f8fafc;background:rgba(125,211,252,.267);",SmartBpRegionDragHandle.Move));
       foreach(var k in Handles){var p=HandlePosition(r,k);list.Add(Grip(HandleId(k),$"position:absolute;z-index:12;left:{P(p.X-GripSize/2)};top:{P(p.Y-GripSize/2)};width:{P(GripSize)};height:{P(GripSize)};box-sizing:border-box;border:{P(Stroke)} solid #111;background:#fff;cursor:{Cursor(k)};",k));}
       return new Div{Id="SmartBpRegionPreviewPanel",Style=$"flex:1;min-width:0;min-height:0;overflow:auto;border:1px solid {Border};border-radius:6px;background:{Bg};display:flex;align-items:center;justify-content:center;",Children=[new Div{Id="EditorCanvas",Style=$"position:relative;flex-shrink:0;width:{P(ViewW)};height:{P(ViewH)};background:#1a1a1a;",Children=[..list]}]};
    }
    async Task DoAsync(Func<CancellationToken,Task> work){if(busy.Peek()||IsTutorial)return;busy.Value=true;try{await work(lifetime.Token);}catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}catch(Exception e){if(mounted)status.Value=e.Message;}finally{if(mounted)busy.Value=false;}}
    void Choose()=>_ = DoAsync(async token=>{if(PickImage==null)return;var selected=await PickImage(token);if(selected!=null&&!token.IsCancellationRequested&&mounted){double vw=ViewW,vh=ViewH;ReleaseCapture();image=selected;scale=Math.Min(1,Math.Min(vw/selected.Gray.Width,vh/selected.Gray.Height));if(scale<=0)scale=InitialScale;contact.Value=null;revision.Value++;}});
    void Load()=>_ = DoAsync(async token=>{if(Import!=null&&await Import(token)is {} p&&!token.IsCancellationRequested&&mounted)ReplaceProfile(p);});
    void SaveAs()=>_ = DoAsync(async token=>{if(Export!=null&&await Export(Draft.Snapshot(),token)is {} p&&mounted&&!token.IsCancellationRequested)status.Value=p;});
    void Test()=>_ = DoAsync(async token=>{if(RecognizeContact!=null&&mounted){var result=await RecognizeContact(Scene.Gray,Draft.Snapshot(),token);if(mounted&&!token.IsCancellationRequested)contact.Value=result;}});
    F.TextBox Field(string id,string text,Action<string> change){var field=new F.TextBox{Id=id,Text=text,Style="width:86px;height:30px;"};field.TextChanged=v=>{field.Text=v;change(v);};return field;}
    F.Button External(string text,string id,Action action,bool available){var b=Btn(text,id,action);b.IsEnabled=!IsTutorial&&!busy.Value&&available;return b;}
    Node Advanced(){var children=new List<Node>{Btn("更多选项", "SmartBpRegionAdvanced",()=>advanced.Value=!advanced.Peek(),"min-height:30px;")};if(advanced.Value){children.Add(Row(External("选择本地预览图","SmartBpRegionChooseImage",Choose,PickImage!=null),External("导入配置","SmartBpRegionImport",Load,Import!=null),External("导出配置","SmartBpRegionExport",SaveAs,Export!=null)));children.Add(Row(Text("X %"),Field("SmartBpInputRegionX",x,v=>x=v),Text("Y %"),Field("SmartBpInputRegionY",y,v=>y=v)));children.Add(Row(Text("W %"),Field("SmartBpInputRegionWidth",w,v=>w=v),Text("H %"),Field("SmartBpInputRegionHeight",h,v=>h=v),Btn("应用","SmartBpApplyRegionNumbers",ApplyNumbers)));children.Add(Row(Btn("恢复默认（草稿）","SmartBpRegionReset",()=>ReplaceProfile(SmartBpNativeService.ReadDefaultLayout())),Btn("裁剪当前区域","SmartBpRegionCrop",()=>{var crop=Draft.CropSelected(Scene.Gray);contact.Value=new(ImageSource.FromBytes(OcrFramePreview.Encode(crop)),$"{crop.Width} × {crop.Height}");}),External("拼接板OCR测试","SmartBpRegionContactSheet",Test,RecognizeContact!=null)));if(contact.Value is {} result)children.Add(new Div{Style="display:flex;flex-direction:column;gap:4px;",Children=[new Image{Source=result.Preview,Style="width:300px;height:170px;object-fit:contain;"},Text(result.Text,"white-space:pre-wrap;"),Btn("关闭结果","SmartBpRegionCloseResult",()=>contact.Value=null)]});}return new Div{Style="display:flex;flex-direction:column;gap:6px;margin-top:12px;",Children=[..children]};}
    Node ListPanel(){var tree=new F.TreeView{Id="NodeSelector",RootNodes=ids.Keys.Select(id=>new F.TreeViewNode(id,Label(id)+" ("+ids[id]+")")).ToArray(),SelectedKey=treeSelection.Value,SelectionMode=F.TreeViewSelectionMode.Single,ItemHeight=20,Style="height:260px;min-height:260px;overflow:auto;background:transparent;margin-left:-8px;scrollbar-width:thin;scrollbar-color:#a0a0a0 transparent;",ItemTemplate=item=>new Text(Label((SmartBpRecognitionRegion)item.Key)+" ("+ids[(SmartBpRecognitionRegion)item.Key]+")"){Id="SmartBpRegionSelect-"+item.Key,Style="white-space:nowrap;font-size:14px;line-height:20px;"}};tree.SelectedKeyChanged=k=>{if(k is SmartBpRecognitionRegion id){tree.SelectedKey=k;Select(id);}};
       var template=Btn(T("Template"),"ApplyTemplateButton",()=>{},"margin-top:8px;align-self:flex-start;height:31px;");template.IsEnabled=false;var save=Btn(T("Save"),"SmartBpSaveRegionButton",CommitSave,"width:100px;height:32px;");save.IsEnabled=!busy.Value;
       return new Div{Id="SmartBpRegionListPanel",Style=$"width:350px;flex-shrink:0;height:100%;min-height:0;overflow:auto;scrollbar-width:thin;scrollbar-color:#a0a0a0 transparent;padding:0 10px 10px;display:flex;flex-direction:column;gap:0;color:{Fg};",Children=[Text(T("Title"),"font-size:18px;font-weight:700;white-space:normal;line-height:23px;"),Text(T("Rule"),"font-size:14px;white-space:normal;margin-top:5px;line-height:18px;"),Text(T("Selection"),"font-weight:600;margin-top:16px;margin-bottom:6px;"),tree,template,Text(T("NotInGroup"),$"color:{Muted};margin-top:4px;white-space:normal;"),Text(T("Coordinates"),"font-weight:600;margin-top:16px;margin-bottom:6px;"),new CoordinateView{Value=coordinateText},new Div{Style=$"margin-top:16px;padding:8px;border:1px solid {Border};border-radius:6px;",Children=[Text(T("Help"),"white-space:normal;line-height:18px;")]},new Div{Style="margin-top:20px;display:flex;flex-direction:row;align-items:center;gap:10px;",Children=[save,Btn(T("Cancel"),"SmartBpRegionCancelButton",Cancel,"width:100px;height:32px;")]},Text(status.Value,"white-space:normal;"),Advanced()]};}
    protected override Node Build(){_=revision.Value;var content=new Div{Id="SmartBpRegionEditorRoot",Style=$"width:100%;height:100%;min-height:0;overflow:hidden;display:flex;flex-direction:column;background:{Bg};color:{Fg};font-size:14px;position:relative;",Children=[new F.FluentTitleBar{Height=35,Title="",IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=44},new Div{Style="height:13px;flex-shrink:0;"},new Div{Style="flex:1;min-height:0;display:flex;flex-direction:row;",Children=[ListPanel(),Canvas()]}],OnKeyDown=e=>{if(e.Key=="Escape"){if(capture!=null){ReleaseCapture();revision.Value++;}else Cancel();e.PreventDefault();}}};if(BuildTour?.Invoke(Root)is {} tour)content.Children.Add(tour);return content;}
}
