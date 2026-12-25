using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class NativeFrontedEditor
 {
  IReadOnlyList<FrontedBindingEntry>? bindingCatalog;
  IReadOnlyList<FrontedBindingEntry> Catalog=>bindingCatalog??=FrontedBindingCatalog.Load(resources.ResourceRoot);
  Node BindingTools(FrontedControl c)=>Column(Label("数据绑定"),new Text(c.Raw.Str("BindingPath")??"未设置直接绑定"){Style="font-size:12px;"},
   Row(Button("浏览绑定",()=>Browse(c.Type=="Image"?"Image":c.Type=="Text"||c.Type=="LocalizedText"?"Text":"Any",path=>Attempt(()=>document.Set(c.Name,"BindingPath",JsonValue.Create(path))))),Button("清除",()=>Attempt(()=>document.Set(c.Name,"BindingPath",null)))),
   c.Type is "Text" or "LocalizedText"?Button("编辑多源文本绑定",()=>OpenTextBinding(c)):new Div());
  void Browse(string filter,Action<string> selected){var window=new Window(new WindowOptions{Title="绑定浏览器",Size=new Size(690,620),MinWidth=500,MinHeight=420,Resizable=true});window.Content=new BindingBrowser(Catalog,filter,bindings,path=>{selected(path);window.Close();});window.Show();}
  void OpenTextBinding(FrontedControl c){var w=new Window(new WindowOptions{Title="多源文本绑定",Size=new Size(760,660),MinWidth=620,MinHeight=440});w.Content=new TextBindingEditor(new(c.Raw),bindings,(callback)=>Browse("Text",callback),draft=>{Attempt(()=>document.Set(c.Name,"TextBinding",draft.ToJson()));w.Close();},()=>w.Close());w.Show();}
  sealed class BindingBrowser(IReadOnlyList<FrontedBindingEntry> catalog,string filter,IFrontedBindingSource bindingSource,Action<string> selected):Component{
   readonly State<string> query=new(""),selection=new(""),group=new("");readonly State<int> page=new(0);
   protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);}
   Node RootSelector(string[] groups){var combo=new AwA.FluentUI.ComboBox(new[]{"All"}.Concat(groups).ToArray()){SelectedIndex=Math.Max(0,Array.IndexOf(groups,group.Value)+1)};combo.SelectedIndexChanged=i=>{combo.SelectedIndex=i;group.Value=i>0&&i<=groups.Length?groups[i-1]:"";page.Value=0;};return combo;}
   protected override Node Build(){var candidates=catalog.Where(c=>filter=="Any"||c.Filters.Contains(filter)).ToArray();var groups=candidates.Select(c=>c.Path.Split('.')[0].Split('[')[0]).Distinct().ToArray();var visible=candidates.Where(c=>(group.Value.Length==0||c.Path.StartsWith(group.Value,StringComparison.Ordinal))&&(query.Value.Length==0||c.Path.Contains(query.Value,StringComparison.OrdinalIgnoreCase)||c.Name.Contains(query.Value,StringComparison.OrdinalIgnoreCase))).ToArray();int pg=Math.Clamp(page.Value,0,Math.Max(0,(visible.Length-1)/60));var rows=visible.Skip(pg*60).Take(60).Select(c=>new Div{Key=c.Path,Style="padding:8px;flex-direction:column;border-radius:4px;background:"+(selection.Value==c.Path?"#d4eaff":"transparent")+";",OnClick=_=>selection.Value=c.Path,Children=[new Text(c.Path){Style="font-size:13px;font-weight:500;color:#333;"},new Text(c.Type){Style="font-size:11px;color:#666;"}]}).Cast<Node>().ToArray();string current=selection.Value;object? live=current.Length>0?bindingSource.Resolve(current):null;return new Div{Style="width:100%;height:100%;padding:16px;flex-direction:column;gap:8px;background:#f3f5f7;",Children=[Label("预期绑定类型："+filter),FieldBox("搜索路径",query.Value,s=>{query.Value=s.Length>300?s[..300]:s;page.Value=0;}),RootSelector(groups),new Div{Style="flex:1;min-height:0;overflow:auto;background:white;flex-direction:column;",Children=[..rows]},Row(Button("上一页",()=>page.Value=Math.Max(0,pg-1)),Label($"{pg+1} / {Math.Max(1,(visible.Length+59)/60)}，{visible.Length} 个绑定"),Button("下一页",()=>page.Value=Math.Min((visible.Length-1)/60,pg+1))),Label("已选："+current),Label("当前值："+(live is null?"空 / 未取得":live is FrontedImage?"图像":live.ToString())),Button("使用此绑定",()=>{if(current.Length>0)selected(current);})]};}
  }
  sealed class TextBindingEditor(FrontedTextBindingDraft draft,IFrontedBindingSource source,Action<Action<string>> browse,Action<FrontedTextBindingDraft> apply,Action close):Component{
   readonly State<int> revision=new(0);readonly State<string> status=new("");
   protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);}
   void Change(Action change){change();revision.Value++;}
   protected override Node Build(){_=revision.Value;var rows=draft.Sources.Select((s,i)=>(Node)Column(Row(Label((i+1)+"."),Button("浏览",()=>browse(path=>Change(()=>s.Path=path))),Button("上移",()=>Change(()=>draft.Move(i,-1))),Button("下移",()=>Change(()=>draft.Move(i,1))),Button("删除",()=>Change(()=>draft.Sources.Remove(s)))),FieldBox("绑定路径",s.Path,v=>{s.Path=v;}),Row(FieldBox("显示名称",s.Name,v=>s.Name=v,"200px"),FieldBox("单源格式",s.Format,v=>s.Format=v,"200px")))).ToArray();return new Div{Style="width:100%;height:100%;padding:16px;gap:9px;background:#f3f5f7;flex-direction:column;",Children=[Button("添加绑定源",()=>Change(()=>draft.Sources.Add(new()))),new Div{Style="flex:1;min-height:0;overflow:auto;background:white;padding:10px;flex-direction:column;gap:9px;",Children=[..rows]},FieldBox("组合格式，例如 {0} : {1}",draft.StringFormat,v=>draft.StringFormat=v),FieldBox("连接符",draft.JoinSeparator,v=>draft.JoinSeparator=v),Row(FieldBox("空值文字",draft.NullText,v=>draft.NullText=v,"270px"),FieldBox("回退文字",draft.FallbackText,v=>draft.FallbackText=v,"270px")),Row(Button("实时预览",()=>{try{status.Value=draft.Preview(source);}catch(Exception e){status.Value=e.Message;}}),Button("确定",()=>{try{_=draft.ToJson();apply(draft);}catch(Exception e){status.Value=e.Message;}}),Button("取消",close)),Label(status.Value)]};}
  }
 }
}

