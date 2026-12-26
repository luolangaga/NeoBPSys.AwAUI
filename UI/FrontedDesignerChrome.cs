using AwAUI.Platform;
using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Frontend;
using System.Globalization;
using System.Text.Json.Nodes;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class NativeFrontedEditor
 {
  readonly State<string?> editorNotice=new((string?)null);
  JsonObject? copiedControl;
  string copiedName="";
  string? lastSavedPath;
  string[] validation=[];
  int checkedRevision=-1;
  string Stroke=>IsEditorDark?"#393939":"#dedede";
  static readonly double[] ZoomPercents=[25,50,75,100,125,150,200,300,400];
  Node EditorTitleBar()
  {
   var icon=Path.Combine(Path.GetDirectoryName(resources.ResourceRoot)??resources.ResourceRoot,"Assets","icon.png");
   return new F.FluentTitleBar{Height=35,Title="前台编辑器",IconSource=File.Exists(icon)?ImageSource.FromFile(icon):null,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,Content=new Div{Style="flex:1;"}};
  }
  Node IconButton(F.Symbol icon,string label,Action action,string? text=null,bool enabled=true,string? id=null)
   =>new F.Button{Id=id,AriaLabel=label,IsEnabled=enabled,Style="height:32px;min-width:34px;",Children=text is null?[new F.SymbolIcon(icon){Size=16}]:[new F.SymbolIcon(icon){Size=16},new Text(text)],OnClick=_=>action()};
  void UndoEditor()=>Attempt(()=>{document.Undo();SyncWindowOptions();RefreshSelection();});
  void RedoEditor()=>Attempt(()=>{document.Redo();SyncWindowOptions();RefreshSelection();});
  void EditorKey(KeyEvent e){if(e.Modifiers.HasFlag(KeyModifiers.Control)&&e.Key.Equals("s",StringComparison.OrdinalIgnoreCase)){try{Save();}catch(Exception ex){status.Value=ex.Message;}e.PreventDefault();e.StopPropagation();}}
  void CopyEditor()
  {
   var selected=document.Layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);if(selected is null)return;
   copiedName=selected.Name;copiedControl=JsonNode.Parse(selected.Raw.GetRawText())!.AsObject();status.Value="已复制 "+copiedName;
  }
  string NextName(string stem){var used=document.Layout.Controls.Select(c=>c.Name).ToHashSet(StringComparer.Ordinal);int index=1;string candidate=stem;while(used.Contains(candidate))candidate=stem+(index++).ToString(CultureInfo.InvariantCulture);return candidate;}
  void PasteEditor()
  {
   if(copiedControl is not {} template)return;
   Attempt(()=>{var copy=template.DeepClone().AsObject();copy["BehaviorGuid"]=Guid.NewGuid().ToString();var name=NextName(copiedName+"_Copy");copy["Left"]=(copy["Left"]?.GetValue<double>()??0)+10;copy["Top"]=(copy["Top"]?.GetValue<double>()??0)+10;document.Add(name,copy);Select(name);});
  }
  void DeleteEditor()=>Attempt(()=>{var names=selectedNames.ToArray();if(names.Length==0)return;document.RemoveMany(names);SetMany([]);});
  void AddEditorControl(string type)=>Attempt(()=>{
   var name=NextName(type);var c=new JsonObject{["ControlType"]=type,["Left"]=Math.Max(0,document.Layout.CanvasWidth*.1),["Top"]=Math.Max(0,document.Layout.CanvasHeight*.1),["Width"]=180,["Height"]=type=="Text"?40:100,["ZIndex"]=document.Layout.Controls.Select(c=>c.ZIndex).DefaultIfEmpty(0).Max()+1};
   if(type=="Text"){c["Text"]="新文本";c["Color"]="#FFFFFFFF";c["FontSize"]=22;}
   else if(type=="Rectangle"){c["FillColor"]="#80FFFFFF";c["RadiusX"]=5;c["RadiusY"]=5;}
   else{c["ImagePath"]=null;c["Stretch"]="Uniform";}
   document.Add(name,c);Select(name);
  });
  void RestoreBuiltIn()=>Attempt(()=>{if(builtInLayout is not {} load)throw new InvalidOperationException("自定义窗口没有内置方案。");document.ResetTo(load());SyncWindowOptions();SetMany([]);ResetFit();});
  string[] ValidateEditor()
  {
   int current=update.Value;if(current==checkedRevision)return validation;checkedRevision=current;
   var issues=new List<string>();var layout=document.Layout;
   HashSet<string> validTypes=["Text","LocalizedText","MapNameText","GameProgressText","Image","BorderedImage","Rectangle","Polygon","BackgroundTintRectangle","BackgroundTintPolygon","GlobalScoreRow","MapV2Display","TalentTraitDisplay"];
   var tested=new Dictionary<string,bool>(StringComparer.Ordinal);
   bool Exists(string path){if(!tested.TryGetValue(path,out bool valid))tested[path]=valid=resources.Resolve(path)!=null;return valid;}
   if(layout.BackgroundImage is {} bg&&!Exists(bg))issues.Add("画布背景资源不存在："+bg);
   foreach(var control in layout.Controls){
    if(!validTypes.Contains(control.Type))issues.Add(control.Name+"：当前原生渲染器不支持 "+control.Type);
    foreach(var property in new[]{"ImagePath","LockImagePath","BanLockImagePath","PickingBorderImagePath","OverlayImagePath"})
     if(control.Raw.Str(property) is {} path&&!string.IsNullOrWhiteSpace(path)&&!Exists(path))issues.Add(control.Name+"："+property+" 资源不存在 "+path);
   }
   validation=issues.ToArray();return validation;
  }
  void ShowValidation(){checkedRevision=-1;var result=ValidateEditor();editorNotice.Value=result.Length==0?"结构检查通过：控件类型、引用的可见图像及背景路径均可解析。":"结构检查发现 "+result.Length+" 项：\n"+string.Join("\n",result);}
  Node NoticeDialog(string content)=>NativePromptDialogs.Build(new NativePromptDialogs.Prompt{Title=content.StartsWith("结构检查",StringComparison.Ordinal)?"结构检查":"提示",Content=new Div{Style="max-height:340px;overflow:auto;white-space:pre-wrap;",Children=[new Text(content){Style="font-size:14px;white-space:pre-wrap;"}]},PrimaryText="确定",PrimaryId="DesignerNoticeClose",LightDismiss=true,Width=520},editorNotice.Value!=null,open=>{if(!open)editorNotice.Value=null;},()=>editorNotice.Value=null,()=>Root);
  void ShowEditorHelp()=>editorNotice.Value="画布操作：左键选中/拖动，Ctrl 多选，拖空白矩形框选，右键拖动画布，Shift 临时吸附。\n触控板：双指上下/左右滑动平移画布，双指捏合缩放；按住 Ctrl 滚动滚轮也可围绕指针缩放。\n键盘：方向键微调，Shift+方向键快速微调，Ctrl+A 全选，Ctrl+Z 撤销，Ctrl+Y 重做。\n顶部布局/编辑/视图菜单支持保存、重新加载、复制粘贴、删除及缩放；底部百分比与滑块调整实际画布比例。\n切换窗口前请确认保存、取消或放弃。";
  void SetZoomPercent(double percent){if(!double.IsFinite(percent))return;Reactive.Batch(()=>{manualZoom.Value=Math.Clamp(percent,25,400)/100;fitZoom.Value=false;});}
  Node EditorToolbar()
  {
   var layoutMenu=new F.MenuBarItem("布局",new F.MenuFlyoutItem("保存布局",()=>Attempt(Save)){KeyboardAcceleratorTextOverride="Ctrl+S",IsEnabled=IsDirty},new F.MenuFlyoutItem("重新加载",()=>RequestWindowSwitch(key,true)){IsEnabled=switchWindow is not null},new F.MenuFlyoutItem("恢复内置（草稿）",RestoreBuiltIn){IsEnabled=builtInLayout is not null},new F.MenuFlyoutItem("验证详情",ShowValidation));
   var editMenu=new F.MenuBarItem("编辑",new F.MenuFlyoutItem("复制控件",CopyEditor){KeyboardAcceleratorTextOverride="Ctrl+C",IsEnabled=selection.Value.Length>0},new F.MenuFlyoutItem("粘贴控件",PasteEditor){KeyboardAcceleratorTextOverride="Ctrl+V",IsEnabled=copiedControl!=null},new F.MenuFlyoutSeparator(),new F.MenuFlyoutItem("撤销",UndoEditor){KeyboardAcceleratorTextOverride="Ctrl+Z",IsEnabled=document.CanUndo},new F.MenuFlyoutItem("重做",RedoEditor){KeyboardAcceleratorTextOverride="Ctrl+Y",IsEnabled=document.CanRedo},new F.MenuFlyoutItem("删除控件",DeleteEditor){KeyboardAcceleratorTextOverride="Del",IsEnabled=selectedNames.Count>0});
   var viewItems=new List<F.MenuFlyoutItem>{new("适应窗口",ResetFit),new("放大",()=>ZoomBy(1)),new("缩小",()=>ZoomBy(-1)),new F.MenuFlyoutSeparator()};
   viewItems.AddRange(ZoomPercents.Select(p=>new F.MenuFlyoutItem($"{p:0}%",()=>SetZoomPercent(p))));
   var sourcePath=lastSavedPath??layoutSourcePath??savePath.Value;
   return new Div{Id="DesignerToolbarHost",Style="padding:12px;min-height:64px;border-bottom:1px solid "+Stroke+";display:flex;flex-direction:row;align-items:center;flex-wrap:wrap;gap:8px;",Children=[
    WindowSelector(),
    IconButton(F.Symbol.Undo,"撤销",UndoEditor,enabled:document.CanUndo,id:"DesignerUndo"),
    IconButton(F.Symbol.Redo,"重做",RedoEditor,enabled:document.CanRedo,id:"DesignerRedo"),
    new F.MenuFlyout("添加控件",new F.MenuFlyoutItem("文本",()=>AddEditorControl("Text")),new F.MenuFlyoutItem("矩形",()=>AddEditorControl("Rectangle")),new F.MenuFlyoutItem("图片",()=>AddEditorControl("Image")),new F.MenuFlyoutItem("带边框图片",()=>AddEditorControl("BorderedImage"))),
    IconButton(F.Symbol.Save,"保存布局",()=>Attempt(Save),"保存布局",IsDirty,"SaveLayoutButton"),
    new F.MenuBar(layoutMenu,editMenu,new F.MenuBarItem("视图",viewItems.ToArray())),
    new F.TextBox{Text=sourcePath,IsReadOnly=true,Style="width:245px;height:32px;font-size:12px;"},
    new F.Button(snapEnabled.Value?"吸附开启":"吸附关闭",_=>snapEnabled.Value=!snapEnabled.Value){Style="height:32px;"},
    IconButton(F.Symbol.Help,"行为图",openBehaviors,"行为图",true,"BehaviorPanelHost"),
    new Text(IsDirty?"●":""){Style="color:#f39d22;font-size:16px;"}
   ]};
  }
  sealed class DesignerZoomInput:Component
  {
   public double Percent{get;set;}
   public Action<double>? Apply{get;set;}
   string draftText="";
   double? seen;
   protected override bool PropsEqual(Component other)=>other is DesignerZoomInput n&&Percent==n.Percent&&Equals(Apply,n.Apply);
   protected override void AdoptProps(Component other){var n=(DesignerZoomInput)other;Percent=n.Percent;Apply=n.Apply;}
   static string FormatPercent(double value)=>Math.Abs(value-Math.Round(value))<0.05?Math.Round(value).ToString("0",CultureInfo.InvariantCulture)+"%":value.ToString("0.0",CultureInfo.InvariantCulture)+"%";
   void CommitDraft(string? value)
   {
    string raw=(value??draftText).Trim();
    if(raw.EndsWith('%'))raw=raw[..^1].Trim();
    if(double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double p)&&p>=25&&p<=400)
    {
     draftText=FormatPercent(p);
     Apply?.Invoke(p);
    }
    else draftText=FormatPercent(Percent);
   }
   protected override Node Build()
   {
    if(seen!=Percent){seen=Percent;draftText=FormatPercent(Percent);}
    var box=new F.TextBox{Id="DesignerZoomTextBox",Text=draftText,PlaceholderText="100%",ShowDeleteButton=false,Style="width:78px;height:30px;min-height:30px;",TextChanged=value=>draftText=value};
    var menu=new F.MenuFlyout("▾",ZoomPercents.Select(p=>new F.MenuFlyoutItem($"{p:0}%",()=>Apply?.Invoke(p))).ToArray()){TriggerAriaLabel="选择缩放档位"};
    return new Div{Id="DesignerZoomCombo",Style="width:118px;height:32px;display:flex;flex-direction:row;align-items:center;gap:2px;flex-shrink:0;flex-wrap:nowrap;",OnKeyDown=e=>{if(e.Key.Equals("Enter",StringComparison.OrdinalIgnoreCase)){CommitDraft(draftText);e.PreventDefault();e.StopPropagation();}},Children=[box,menu]};
   }
  }
  Node EditorFooter(FrontedLayout layout,double scale)
  {
   var combo=new DesignerZoomInput{Percent=scale*100,Apply=SetZoomPercent};
   var errors=ValidateEditor();
   string statusText=status.Value.Length>0?status.Value:$"错误: {errors.Length}  警告: 0  信息: 0";
   return new Div{Id="DesignerFooter",Style="border-top:1px solid "+Stroke+";padding:8px 12px;min-height:44px;display:flex;flex-direction:row;align-items:center;gap:8px;flex-wrap:nowrap;",Children=[
    new F.Button(statusText,_=>ShowValidation()){Id="DesignerValidation",Style="max-width:260px;height:30px;"},
    combo,new F.Slider{Id="DesignerZoomSlider",Minimum=25,Maximum=400,SmallChange=1,LargeChange=25,StepFrequency=1,Value=Math.Clamp(scale*100,25,400),ValueCommitted=SetZoomPercent,Style="width:160px;",ThumbToolTipValueConverter=p=>$"{p:0}%"},
    new F.Button("适应",_=>ResetFit()){Id="DesignerFit",Style="height:30px;"},
    new Div{Style="flex:1;min-width:0;"},new Text(layout.DisplayName()){Style="font-size:12px;"},
    IconButton(F.Symbol.Help,"帮助",ShowEditorHelp,id:"DesignerHelpButton")
   ]};
  }
 }
}
