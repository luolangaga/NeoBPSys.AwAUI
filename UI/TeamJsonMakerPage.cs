/*
 * GPL-3.0 static port of the original built-in TeamJsonMaker 1.0.2.0
 * Zero PLFJY, PLFJY/neo-bpsys-wpf commit 27d200c337f938e8930b343eb35ee2c12aa6bc7f.
 * No dynamic module/marketplace; all form commands are compile-time linked.
 */
using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.TeamJsonMaker;
using F=AwA.FluentUI;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    private sealed class TeamJsonMakerEditor
    {
        public TeamJsonMakerDocument Document=new();
        public string ColorDraft=TeamJsonMakerDocument.DefaultColor;
        public CancellationTokenSource? ActiveOperation;
        public bool IsBusy=>ActiveOperation is not null;
    }

    private TeamJsonMakerEditor? teamJsonMakerEditor;
    internal bool IsTeamJsonMakerEditorAllocated=>teamJsonMakerEditor is not null;

    // Host calls this whenever the static extension is disabled.
    internal void DeactivateTeamJsonMaker()
    {
        var editor=teamJsonMakerEditor;
        teamJsonMakerEditor=null;
        try{editor?.ActiveOperation?.Cancel();}catch(ObjectDisposedException){}
    }

    private static F.Button TjmButton(string id,string text,F.Symbol symbol,Action click,bool enabled=true,string style="")=>new()
    {
        Id=id,IsEnabled=enabled,Style=style,AriaLabel=text,
        Children=[Styled("row","gap:8px;align-items:center;flex-wrap:nowrap;",new F.SymbolIcon(symbol){Size=16},new Text(text))],
        OnClick=_=>click()
    };

    private static FrontedInputField TjmField(string id,string text,Action<string> change,string placeholder="",string style="",int maxLength=0,Action<string>? submitted=null)=>new()
    {
        TargetId=id,Value=text,Changed=change,Placeholder=placeholder,InputStyle=style,MaxLength=maxLength,Submitted=submitted
    };

    private static FilePickerOptions TjmPickerOptions(string title,string? suggested=null)
    {
        var options=new FilePickerOptions{Title=title,AllowMultiple=false,DefaultExtension="json",SuggestedFileName=suggested};
        var json=new FilePickerFileType("JSON 文件 (*.json)");json.Patterns.Add("*.json");
        var all=new FilePickerFileType("所有文件");all.Patterns.Add("*.*");
        options.FileTypes.Add(json);options.FileTypes.Add(all);return options;
    }

    private static string TjmSuggestedName(string name)
    {
        var invalid=Path.GetInvalidFileNameChars();
        var result=new string((name??"").Select(c=>invalid.Contains(c)?'_':c).ToArray()).Trim().TrimEnd('.');
        if(result.Length==0)result="team";
        if(!result.EndsWith(".json",StringComparison.OrdinalIgnoreCase))result+=".json";
        return result;
    }

    private bool TjmLive(TeamJsonMakerEditor editor,Func<bool> enabled)=>ReferenceEquals(editor,teamJsonMakerEditor)&&enabled();

    private void TjmOnUi(Action callback)
    {
        if(Root?.Host?.Dispatcher is {} dispatcher)dispatcher.Post(callback);
    }

    private async Task TjmImportAsync(TeamJsonMakerEditor editor,Func<bool> enabled)
    {
        if(!TjmLive(editor,enabled)||editor.IsBusy)return;
        using var cancellation=new CancellationTokenSource();editor.ActiveOperation=cancellation;Refresh();
        try
        {
            var result=await Platform.Files.PickFilesAsync(TjmPickerOptions("导入已有队伍 JSON"),cancellation.Token);
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path||!TjmLive(editor,enabled))return;
            var document=await TeamJsonMakerFiles.ImportFileAsync(path,cancellation.Token);
            TjmOnUi(()=>{if(!TjmLive(editor,enabled))return;editor.Document=document;editor.ColorDraft=document.ColorHex;Refresh();Report("已导入队伍 JSON");});
        }
        catch(OperationCanceledException){}
        catch(Exception ex){TjmOnUi(()=>{if(TjmLive(editor,enabled))Report("导入失败："+ex.Message);});}
        finally{TjmOnUi(()=>{if(ReferenceEquals(editor.ActiveOperation,cancellation)){editor.ActiveOperation=null;if(TjmLive(editor,enabled))Refresh();}});}
    }

    private async Task TjmExportAsync(TeamJsonMakerEditor editor,Func<bool> enabled)
    {
        if(!TjmLive(editor,enabled)||editor.IsBusy)return;
        if(!editor.Document.TrySetColor(editor.ColorDraft)){Report("颜色格式无效，请输入 #RRGGBB 或 #AARRGGBB。");return;}
        using var cancellation=new CancellationTokenSource();editor.ActiveOperation=cancellation;Refresh();
        try
        {
            string json=TeamJsonMakerFiles.Serialize(editor.Document);
            var result=await Platform.Files.PickSaveFileAsync(TjmPickerOptions("队伍 JSON 另存为",TjmSuggestedName(editor.Document.Name)),cancellation.Token);
            if(!result.IsOk||result.Value?.Path is not {} path||!TjmLive(editor,enabled))return;
            if(File.Exists(path))
            {
                // No implicit overwrite; require an explicit user-directed confirmation after picker returns.
                TjmOnUi(()=>{if(TjmLive(editor,enabled))Confirm("覆盖确认",$"{Path.GetFileName(path)} 已存在，是否覆盖？",()=>_ = TjmWriteAsync(editor,enabled,path,json,true));});
            }
            else {await TeamJsonMakerFiles.ExportFileAsync(path,json,false,cancellation.Token);TjmOnUi(()=>{if(TjmLive(editor,enabled))Report("已导出队伍："+path);});}
        }
        catch(OperationCanceledException){}
        catch(Exception ex){TjmOnUi(()=>{if(TjmLive(editor,enabled))Report("导出失败："+ex.Message);});}
        finally{TjmOnUi(()=>{if(ReferenceEquals(editor.ActiveOperation,cancellation)){editor.ActiveOperation=null;if(TjmLive(editor,enabled))Refresh();}});}
    }

    private async Task TjmWriteAsync(TeamJsonMakerEditor editor,Func<bool> enabled,string path,string json,bool overwrite)
    {
        if(!TjmLive(editor,enabled))return;
        using var cancellation=new CancellationTokenSource();editor.ActiveOperation=cancellation;Refresh();
        try{await TeamJsonMakerFiles.ExportFileAsync(path,json,overwrite,cancellation.Token);TjmOnUi(()=>{if(TjmLive(editor,enabled))Report("已导出队伍："+path);});}
        catch(OperationCanceledException){}
        catch(Exception ex){TjmOnUi(()=>{if(TjmLive(editor,enabled))Report("导出失败："+ex.Message);});}
        finally{TjmOnUi(()=>{if(ReferenceEquals(editor.ActiveOperation,cancellation)){editor.ActiveOperation=null;if(TjmLive(editor,enabled))Refresh();}});}
    }

    private void TjmColorPicker(TeamJsonMakerEditor editor,Func<bool> enabled)
    {
        if(!TjmLive(editor,enabled))return;
        string draft=editor.Document.ColorHex;
        var picker=new F.ColorPicker{DefaultColor=TeamPickerColor(draft),ColorChanged=c=>draft=TeamPickerHex(c),IsAlphaEnabled=true,IsHexInputVisible=false,IsColorChannelTextInputVisible=true};
        ShowModal(()=>Box("column",new Text("队伍颜色"){Class="heading"},picker,Row(Btn("取消",CloseModal),Btn("确认",()=>{if(TjmLive(editor,enabled)){editor.Document.TrySetColor(draft);editor.ColorDraft=editor.Document.ColorHex;}CloseModal();Refresh();},"btn btn-primary"))));
    }

    internal void CloseTeamJsonMaker()=>DeactivateTeamJsonMaker();
    internal Node TeamJsonMakerPage()=>TeamJsonMakerPage(()=>TeamJsonMakerExtensionEnabled);
    // Entry point: the host provides the persisted static extension flag callback.
    private Node TeamJsonMakerPage(Func<bool> enabled)
    {
        if(!enabled()){DeactivateTeamJsonMaker();return Box("column",new Text("队伍 JSON 生成工具已停用"));}
        var editor=teamJsonMakerEditor??=new TeamJsonMakerEditor();var document=editor.Document;
        bool Live()=>TjmLive(editor,enabled);
        bool editable=!editor.IsBusy;
        void Add(Camp camp){if(Live()&&document.Add(camp))Refresh();}
        void Remove(TeamJsonMakerMember member){if(!Live()||!document.CanRemove(member))return;Confirm("删除确认",$"是否删除 {member.Name}？",()=>{if(Live()&&ReferenceEquals(editor.Document,document)&&document.Remove(member))Refresh();});}
        Node Roster(Camp camp,string label)
        {
            string tag=camp.ToString();var list=document.Members(camp);
            var items=list.Select((member,index)=>(Node)new Div{Key=tag+System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(member),Style="display:flex;flex-direction:row;flex-wrap:wrap;align-items:center;gap:10px;margin:0 0 10px 10px;",Children=[
                TjmField("Tjm"+tag+index+"Name",member.Name,s=>{if(Live())member.Name=s;},"选手名称","width:250px;max-width:100%;height:35px;"),
                new Text("定妆照链接"),TjmField("Tjm"+tag+index+"Uri",member.ImageUri??"",s=>{if(Live())member.ImageUri=s;},"","width:250px;max-width:100%;height:35px;"),
                TjmButton("Tjm"+tag+index+"Remove","删除",F.Symbol.Delete,()=>Remove(member),editable&&document.CanRemove(member),document.CanRemove(member)?"height:31px;background-color:#db7093;color:white;":"height:31px;")
            ]}).ToArray();
            return Styled("column","gap:10px;",new Text(label),Styled("column","gap:0;",items),TjmButton("Tjm"+tag+"Add","添加选手",F.Symbol.Add,()=>Add(camp),editable&&document.CanAdd(camp),"align-self:flex-start;height:31px;"));
        }
        string rawColor=editor.ColorDraft;
        string swatch=document.ColorHex.Length==9?"#"+document.ColorHex.Substring(3)+document.ColorHex.Substring(1,2):"#337fb9";
        var pickButton=new F.Button{Id="TjmColorPicker",AriaLabel="打开队伍颜色选择器",IsEnabled=editable,Style=$"width:60px;height:30px;min-width:60px;background-color:{swatch};",OnClick=_=>TjmColorPicker(editor,enabled)};
        return Styled("column","gap:10px;align-items:flex-start;",
            Styled("row","gap:12px;flex-wrap:wrap;align-items:center;",new Text("队伍 JSON 导入文件制作"){Class="title"},TjmButton("TjmImport","导入已有 JSON",F.Symbol.Upload,()=>_ = TjmImportAsync(editor,enabled),editable)),
            Styled("card","padding:10px;gap:10px;max-width:100%;",
                TjmField("TjmTeamName",document.Name,s=>{if(Live())document.Name=s;},"队伍名称","width:150px;height:35px;align-self:flex-start;margin-top:10px;"),
                Styled("row","gap:10px;flex-wrap:wrap;align-items:center;",new Text("队伍 LOGO Uri（图片链接）："),
                    TjmField("TjmLogoUri",document.ImageUri,s=>{if(Live())document.ImageUri=s;},"LOGO Uri","width:250px;height:35px;")),
                Styled("row","gap:10px;flex-wrap:wrap;align-items:center;",new Text("队伍颜色（#RRGGBB 或 #AARRGGBB）："),pickButton,
                    TjmField("TjmColorHex",rawColor,s=>{if(!Live())return;editor.ColorDraft=s;if(document.TrySetColor(s))Refresh();},"#AARRGGBB","width:180px;height:35px;",9,s=>{if(Live()&&document.TrySetColor(s)){editor.ColorDraft=document.ColorHex;Refresh();}})),
                Roster(Camp.Sur,"求生者选手"),Roster(Camp.Hun,"监管者选手"),
                TjmButton("TjmExport","导出",F.Symbol.Download,()=>_ = TjmExportAsync(editor,enabled),editable,"margin-top:10px;align-self:flex-start;height:31px;")));
    }
}
