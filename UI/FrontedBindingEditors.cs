using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using System.Text.Json.Nodes;
using System.Globalization;
using System.Text.RegularExpressions;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class NativeFrontedEditor
 {
  IReadOnlyList<FrontedBindingEntry>? bindingCatalog;
  IReadOnlyList<FrontedBindingEntry> Catalog=>bindingCatalog??=FrontedBindingCatalog.Load(resources.ResourceRoot);
  static string BindingLabel(string key,string fallback)=>AppLocale.Key(key,fallback);
  static string BindingName(string name,string path)
  {
   var full=BindingLabel("Designer.Binding."+path,"");if(full.Length>0)return full;
   if(!name.StartsWith("[")){var stripped=Regex.Replace(path,@"\[\d+\]","");if(stripped!=path){var translated=BindingLabel("Designer.Binding."+stripped,"");if(translated.Length>0)return translated;}}
   return BindingLabel("Designer.Binding."+name,name);
  }
  static string BindingType(string type)=>BindingLabel("Designer.BindingType."+type,type);
  static string BindingKind(FrontedControl c)=>c.Type switch{"Text" or "LocalizedText"=>"Text","Image" or "BorderedImage"=>"Image","MapNameText" or "MapV2Display"=>"Map","GameProgressText"=>"GameProgress","TalentTraitDisplay"=>c.Raw.Str("DisplayKind")?.Contains("Trait",StringComparison.Ordinal)==true?"Trait":"Talent",_=>"Any"};
  Node BindingTools(FrontedControl c)
  {
   Node Picker(string property,string description,string filter)=>Column(Label(description),new Text(c.Raw.Str(property)??"未设置直接绑定"){Style="font-size:12px;"},Row(
    Button("浏览绑定",()=>Browse(filter,path=>Attempt(()=>document.Set(c.Name,property,JsonValue.Create(path))),c.Raw.Str(property))),
    Button("清除",()=>Attempt(()=>document.Set(c.Name,property,null)))));
   var items=new List<Node>{Picker("BindingPath","数据绑定",BindingKind(c))};
   if(c.Type is "Text" or "LocalizedText")items.Add(Button("编辑多源文本绑定",()=>OpenTextBinding(c)));
   foreach(var item in new[]{("LockVisibilityBindingPath","锁定可见性","Boolean"),("PickingBorderVisibilityBindingPath","选取边框可见性","Boolean"),("FillBindingPath","填充绑定","String"),("ColorBindingPath","颜色绑定","String"),("TintBindingPath","染色绑定","String"),("GradientStartBindingPath","渐变起始色绑定","String"),("GradientEndBindingPath","渐变结束色绑定","String"),("TraitBindingPath","特质绑定","Trait")})if(c.Raw.TryGetProperty(item.Item1,out _))items.Add(Picker(item.Item1,item.Item2,item.Item3));
   return Column(items.ToArray());
  }
  string BindingIcon=>Path.Combine(Path.GetDirectoryName(resources.ResourceRoot)??resources.ResourceRoot,"Assets","icon.png");
  async Task ShowBindingDialog(Window window,Window? owner){try{if(owner is null)window.Show();else await window.ShowDialogAsync(owner);}catch(Exception e){status.Value=e.Message;}}
  void Browse(string filter,Action<string> selected,string? initial=null,Window? owner=null)
  {
   var window=new Window(new WindowOptions{Title=BindingLabel("Designer.Editor.BindingBrowser","绑定浏览器"),Size=new Size(640,620),MinWidth=520,MinHeight=420,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,StartupLocation=WindowStartupLocation.CenterOwner});
   window.Content=new BindingBrowser(Catalog,filter,path=>{selected(path);window.Close();},()=>window.Close(),()=>IsEditorDark,BindingIcon,initial);_=ShowBindingDialog(window,owner??HostWindow);
  }
  void OpenTextBinding(FrontedControl c)
  {
   var w=new Window(new WindowOptions{Title=BindingLabel("Designer.TextBinding.Title","文本绑定编辑器"),Size=new Size(760,660),MinWidth=620,MinHeight=440,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,StartupLocation=WindowStartupLocation.CenterOwner});
   w.Content=new TextBindingEditor(new(c.Raw),(initial,callback)=>Browse("Text",callback,initial,w),
    draft=>{try{document.Set(c.Name,"TextBinding",draft.ToJson());status.Value="已更新";update.Value++;w.Close();}catch(Exception e){status.Value=e.Message;throw;}},()=>w.Close(),()=>IsEditorDark,BindingIcon);_=ShowBindingDialog(w,HostWindow);
  }
  abstract class BindingDialogBase(Func<bool> theme,string icon,string title):Component
  {
   bool? currentTheme;
   protected bool Dark=>theme();
   protected string Surface=>Dark?"#202020":"#f9f9f9";
   protected string Foreground=>Dark?"#fff":"#1b1b1b";
   protected string Secondary=>Dark?"#b3b3b3":"#636363";
   protected string Border=>Dark?"#393939":"#d5d5d5";
   protected string Selected=>Dark?"#333333":"#e6e6e6";
   protected string Error=>Dark?"#ff99a4":"#c42b1c";
   protected override void OnMount()
   {
    if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);
    ApplyTheme(Dark);if(HostWindow is {} w)w.NonClientHitTest=HitTest;
   }
   protected override void OnUnmount(){if(HostWindow is {} w)w.NonClientHitTest=null;}
   WindowHitTestKind HitTest(Point p)
   {
    if(Root?.Host is not {} host||HostWindow is not {} w)return WindowHitTestKind.Client;
    var size=host.Window.ClientSize;if(!w.IsMaximized){bool l=p.X<5,r=p.X>=size.Width-5,t=p.Y<5,b=p.Y>=size.Height-5;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}
    return p.Y<35&&p.X<size.Width-112?WindowHitTestKind.Caption:WindowHitTestKind.Client;
   }
   void ApplyTheme(bool dark){if(Root is not {} root||currentTheme==dark)return;currentTheme=dark;global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(root,dark?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);}
   protected Node Shell(Node body,Action<KeyEvent>? key=null)
   {
    bool mode=Dark;if(currentTheme!=mode)Root?.RequestAfterLayout(()=>ApplyTheme(mode));
    return new Div{Style=$"display:flex;width:100%;height:100%;min-height:0;overflow:hidden;flex-direction:column;background:{Surface};color:{Foreground};font-size:14px;",OnKeyDown=key,Children=[
     new F.FluentTitleBar{Height=35,Title=title,IconSource=File.Exists(icon)?ImageSource.FromFile(icon):null,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,Content=new Div{Style="display:flex;flex:1;" }},
     body
    ]};
   }
   protected static Node Cmd(string text,Action command,string id,string? width=null,bool enabled=true)=>new F.Button(text,_=>command()){Id=id,IsEnabled=enabled,Style="height:31px;min-width:"+(width??"52px")+";padding:5px 11px;font-size:14px;"};
   protected static Node Input(string value,Action<string> change,string id,string? placeholder=null,int maximum=0,Action<string>? submit=null)=>new FrontedInputField{Key=id,Value=value,Changed=change,TargetId=id,Placeholder=placeholder,MaxLength=maximum,Submitted=submit,InputStyle="height:35px;width:100%;font-size:14px;"};
  }
  sealed class BindingBrowser(IReadOnlyList<FrontedBindingEntry> catalog,string filter,Action<string> selected,Action cancel,Func<bool> theme,string icon,string? initial=null)
   :BindingDialogBase(theme,icon,BindingLabel("Designer.Editor.BindingBrowser","绑定浏览器"))
  {
   sealed class Branch(string key,string name,string path)
   {public string Key=key,Name=name,Path=path;public FrontedBindingEntry? Entry;public List<Branch> Children=[];}
   readonly State<string> query=new(""),selection=new("");
   readonly State<object?> selectedNode=new((object?)null);
   readonly State<IReadOnlyCollection<object>> expanded=new(Array.Empty<object>());
   FrontedBindingEntry[]? candidates;
   Branch? root;
   F.TreeViewNode[]? nodes;
   readonly Dictionary<string,Branch> branchByKey=new(StringComparer.Ordinal);
   FrontedBindingEntry[]? searchResults;
   string? searchSeen;
   void Initialize()
   {
    if(root!=null)return;
    candidates=catalog.Where(c=>filter=="Any"||c.Filters.Contains(filter,StringComparer.Ordinal)).ToArray();
    root=new Branch("@root","ISharedDataService","");
    branchByKey[root.Key]=root;
    foreach(var entry in candidates)
    {
     var current=root;string path="";
     foreach(Match token in Regex.Matches(entry.Path,@"[^.\[\]]+|\[\d+\]"))
     {
      string name=token.Value;path+=name.StartsWith("[")?name:(path.Length>0?".":"")+name;
      var next=current.Children.FirstOrDefault(c=>c.Path==path);
      if(next==null){next=new Branch(path,name,path);current.Children.Add(next);branchByKey[path]=next;}
      current=next;
     }
     current.Entry=entry;
    }
    F.TreeViewNode Node(Branch b)=>new(b.Key,b.Name,b.Children.Select(Node).ToArray());
    nodes=[Node(root)];
    if(initial is {Length:>0}&&candidates.Any(c=>c.Path==initial)){selection.Value=initial;selectedNode.Value=initial;}
   }
   FrontedBindingEntry[] FindSearch()
   {
    var q=query.Value.Trim();if(searchResults!=null&&q==searchSeen)return searchResults;searchSeen=q;
    return searchResults=candidates!.Where(c=>c.Path.Contains(q,StringComparison.OrdinalIgnoreCase)||BindingName(c.Name,c.Path).Contains(q,StringComparison.OrdinalIgnoreCase)||c.Name.Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
   }
   Node RowContent(string name,string type,string path,bool search,string? id=null)
   {
    var line=new Div{Style="display:flex;flex-direction:row;gap:8px;align-items:center;",Children=[new Text(name){Style="font-size:14px;"+(search?"font-weight:600;":"")},new Text(type){Style=$"font-size:14px;color:{Secondary};"}]};
    return new Div{Id=id,Style="display:flex;flex-direction:column;padding:4px 2px;gap:1px;min-width:0;flex:1;",Children=path.Length==0?[line]:[line,new Text(path){Style=$"font-size:{(search?14:11)}px;color:{Secondary};white-space:nowrap;"}]};
   }
   void Use(){if(selection.Value.Length!=0)selected(selection.Value);}
   void HandleKey(KeyEvent e)
   {
    if(e.Key=="Escape"){cancel();e.PreventDefault();e.StopPropagation();}
    else if(e.Key=="Enter"&&selection.Value.Length>0){Use();e.PreventDefault();e.StopPropagation();}
   }
   protected override Node Build()
   {
    Initialize();_ = expanded.Value;var isSearch=!string.IsNullOrWhiteSpace(query.Value);Node body;
    if(isSearch)
    {
     var rows=FindSearch();if(rows.Length==0)body=new Div{Style="display:flex;flex:1;min-height:0;align-items:center;justify-content:center;",Children=[new Text(BindingLabel("Designer.Editor.NoResults","没有结果")){Style=$"color:{Secondary};"}]};
     else{
      var list=new F.ListBox{Id="BindingSearchResults",ItemsSource=rows,IsVirtualized=true,ItemHeight=57,SelectedIndex=Array.FindIndex(rows,c=>c.Path==selection.Value),Style="flex:1;min-height:0;background:transparent;border:0;scrollbar-width:thin;",ItemTemplate=item=>item is FrontedBindingEntry entry?RowContent(BindingName(entry.Name,entry.Path),BindingType(entry.Type),entry.Path,true,"binding-path-"+entry.Path):new Div()};
      list.SelectedIndexChanged=i=>{list.SelectedIndex=i;selection.Value=i>=0&&i<rows.Length?rows[i].Path:"";selectedNode.Value=selection.Value;};
      body=list;
     }
    }
    else
    {
     var tree=new F.TreeView{Id="BindingTree",RootNodes=nodes,SelectedKey=selectedNode.Value,ExpandedKeys=expanded.Value,SelectionMode=F.TreeViewSelectionMode.Single,IsVirtualized=true,ItemHeight=44,Style="flex:1;min-height:0;background:transparent;border:1px solid #85888e;scrollbar-width:thin;",ItemTemplate=item=>{
      var b=branchByKey[(string)item.Key];return RowContent(BindingName(b.Name,b.Path),BindingType(b.Entry?.Type??(b.Key=="@root"?"ISharedDataService":"")),b.Path,false,"binding-tree-"+b.Key);
     }};
     tree.SelectedKeyChanged=k=>{tree.SelectedKey=k;selectedNode.Value=k;selection.Value=k is string key&&branchByKey.TryGetValue(key,out var b)&&b.Entry is {} entry?entry.Path:"";};
     tree.ExpandedKeysChanged=keys=>{tree.ExpandedKeys=keys;expanded.Value=keys.ToArray();};
     body=tree;
    }
    return Shell(new Div{Style="display:flex;padding:12px;gap:12px;flex:1;min-height:0;overflow:hidden;flex-direction:column;",Children=[
     new Text(BindingLabel("Designer.Editor.ExpectedType","期望类型")+": "+filter+"Binding"){Style="font-size:14px;font-weight:600;"},
     Input(query.Value,v=>{query.Value=v.Length>128?v[..128]:v;}, "BindingSearch",BindingLabel("Designer.Editor.Search","搜索"),128),
     body,
     new Div{Style="display:flex;flex-direction:column;gap:6px;",Children=[new Text(BindingLabel("Designer.Editor.RawPath","原始路径")){Style="font-size:14px;font-weight:600;"},new F.TextBox{Id="BindingSelectedPath",Text=selection.Value,IsReadOnly=true,MaxLength=256,Style="height:35px;width:100%;font-size:14px;"}]},
     new Div{Style="display:flex;flex-direction:row;justify-content:flex-end;gap:8px;",Children=[Cmd(BindingLabel("Designer.Editor.Select","选择"),Use,"BindingUse","96px"),Cmd(BindingLabel("Designer.Editor.Cancel","取消"),cancel,"BindingCancel","96px")]}
    ]},HandleKey);
   }
  }
  sealed class TextBindingEditor(FrontedTextBindingDraft draft,Action<string?,Action<string>> browse,Action<FrontedTextBindingDraft> apply,Action close,Func<bool> theme,string icon)
   :BindingDialogBase(theme,icon,BindingLabel("Designer.TextBinding.Title","文本绑定编辑器"))
  {
   readonly State<int> revision=new(0),previewRevision=new(0);
   readonly State<string> error=new("");
   readonly State<bool> advanced=new(false);
   void Change(Action change,bool structural=false){change();error.Value="";if(structural)revision.Value++;previewRevision.Value++;}
   void Save()
   {
    try{if(draft.Sources.Any(s=>string.IsNullOrWhiteSpace(s.Path)))throw new InvalidDataException(BindingLabel("Designer.TextBinding.EmptyPath","绑定路径不能为空"));_=draft.ToJson();apply(draft);}
    catch(Exception e){error.Value=e.Message;}
   }
   void HandleKey(KeyEvent e)
   {
    if(e.Modifiers.HasFlag(KeyModifiers.Control)&&e.Key.Equals("m",StringComparison.OrdinalIgnoreCase)){advanced.Value=!advanced.Value;e.PreventDefault();e.StopPropagation();}
    else if(e.Key=="Escape"){close();e.PreventDefault();e.StopPropagation();}
    else if(e.Key=="Enter"){Save();e.PreventDefault();e.StopPropagation();}
   }
   Node SourceRow(FrontedTextBindingDraft.Source item,int i)
   {
    var field=Input(item.Path,v=>Change(()=>item.Path=v),"TextBindingPath-"+item.Id,maximum:256);
    var first=new Div{Style="display:flex;flex-direction:row;align-items:center;gap:8px;min-width:0;",Children=[
     new Text(i.ToString(CultureInfo.InvariantCulture)+"."){Style="width:28px;font-size:14px;"},
     new Div{Style="display:flex;flex:1;min-width:0;",Children=[field]},
     Cmd(BindingLabel("BrowseBinding","浏览绑定"),()=>browse(item.Path,path=>Change(()=>item.Path=path,true)),"TextBindingBrowse-"+i,"80px"),
     Cmd(BindingLabel("Designer.TextBinding.MoveUp","上移"),()=>Change(()=>draft.Move(draft.Sources.IndexOf(item),-1),true),"TextBindingUp-"+i),
     Cmd(BindingLabel("Designer.TextBinding.MoveDown","下移"),()=>Change(()=>draft.Move(draft.Sources.IndexOf(item),1),true),"TextBindingDown-"+i),
     Cmd(BindingLabel("Delete","删除"),()=>Change(()=>draft.Sources.Remove(item),true),"TextBindingDelete-"+i)]};
    var extras=advanced.Value?new Div{Style="display:flex;flex-direction:row;gap:8px;margin-left:36px;",Children=[
     new Div{Style="display:flex;flex:1;",Children=[new Text("显示名称"),Input(item.Name,v=>Change(()=>item.Name=v),"TextBindingName-"+item.Id)]},
     new Div{Style="display:flex;flex:1;",Children=[new Text("单源格式"),Input(item.Format,v=>Change(()=>item.Format=v),"TextBindingFormat-"+item.Id)]}]}:null;
    return new Div{Key=item.Id.ToString(),Style="display:flex;flex-direction:column;gap:6px;margin:4px;",Children=extras is null?[first]:[first,extras]};
   }
   Node FormatRow(string label,string value,Action<string> changed,string id)=>new Div{Style="display:flex;flex-direction:row;align-items:center;gap:0;min-width:0;",Children=[new Text(label){Style="width:130px;font-size:14px;"},new Div{Style="display:flex;flex:1;min-width:0;",Children=[Input(value,v=>Change(()=>changed(v)),id)]}]};
   string SamplePreview()
   {
    _=previewRevision.Value;
    if(draft.Sources.Count==0)return BindingLabel("Designer.TextBinding.None","无");
    var values=draft.Sources.Select((s,i)=>string.IsNullOrWhiteSpace(s.Path)?$"[#{i+1}]":$"[{Path.GetFileName(s.Path)}]").ToArray();
    if(!string.IsNullOrWhiteSpace(draft.StringFormat)){try{return string.Format(CultureInfo.InvariantCulture,draft.StringFormat,values);}catch(FormatException){return "["+BindingLabel("FormatError","格式错误")+"]";}}
    var result=string.Join(draft.JoinSeparator,values);return result.Length==0?"—":result;
   }
   protected override Node Build()
   {
    _=revision.Value;var rows=draft.Sources.Select(SourceRow).ToArray();
    return Shell(new Div{Style="display:flex;padding:0 16px 16px;flex-direction:column;flex:1;min-height:0;overflow:hidden;font-size:14px;",Children=[
     new Div{Style="display:flex;flex-direction:row;align-items:center;gap:8px;margin:10px 0;",Children=[
      Cmd(BindingLabel("Designer.TextBinding.AddSource","添加来源"),()=>browse(null,path=>Change(()=>draft.Sources.Add(new(){Path=path}),true)),"TextBindingAdd","80px"),
      Cmd(advanced.Value?"隐藏来源属性":"更多来源属性",()=>advanced.Value=!advanced.Value,"TextBindingAdvanced","100px")
     ]},
     new Div{Style="display:flex;flex:1;min-height:0;overflow:auto;flex-direction:column;scrollbar-width:thin;",Children=[..rows]},
     new Div{Style="display:flex;margin-top:12px;gap:10px;flex-direction:column;",Children=[
      FormatRow(BindingLabel("Designer.TextBinding.StringFormat","格式字符串"),draft.StringFormat,v=>draft.StringFormat=v,"TextBindingComposite"),
      FormatRow(BindingLabel("Designer.TextBinding.JoinSeparator","连接分隔符"),draft.JoinSeparator,v=>draft.JoinSeparator=v,"TextBindingJoin"),
      FormatRow(BindingLabel("Designer.TextBinding.NullText","空值文本"),draft.NullText,v=>draft.NullText=v,"TextBindingNull"),
      FormatRow(BindingLabel("Designer.TextBinding.FallbackText","备用文本"),draft.FallbackText,v=>draft.FallbackText=v,"TextBindingFallback"),
      new Text(error.Value){Id="TextBindingError",Style=$"min-height:14px;color:{Error};font-size:12px;white-space:pre-wrap;"}
     ]},
     new Div{Style="display:flex;flex-direction:row;justify-content:center;margin-top:12px;",Children=[new Div{Style=$"display:flex;border:1px solid {Border};border-radius:6px;padding:10px 16px;align-items:center;max-width:100%;gap:4px;flex-direction:column;",Children=[
      new Text(BindingLabel("PreviewColon","预览：")){Style=$"font-size:12px;color:{Secondary};"},
      new Text(SamplePreview()){Id="TextBindingPreview",Style="font-size:14px;font-weight:600;white-space:pre-wrap;"}
     ]}]},
     new Div{Style="display:flex;flex-direction:row;justify-content:flex-end;gap:8px;margin-top:16px;",Children=[Cmd(BindingLabel("SaveAndApply","保存并应用"),Save,"TextBindingSave","94px"),Cmd(BindingLabel("Cancel","取消"),close,"TextBindingCancel")]}
    ]},HandleKey);
   }
  }
 }
}
