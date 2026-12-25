using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Services.FrontedLayout;
using System.Globalization;
using F = AwA.FluentUI;



namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    readonly State<bool> traitVisible = new(true);
    public bool MatchTraitVisible => traitVisible.Value;
    readonly Dictionary<Team,string> dataTeamNameDrafts=new(),dataTeamColorDrafts=new();
    static string CampLabel(Camp? camp)=>camp==Camp.Sur?"求生者":camp==Camp.Hun?"监管者":"—";
    static string TeamLabel(TeamType? type)=>type==TeamType.HomeTeam?"主队":type==TeamType.AwayTeam?"客队":"—";
    static string MemberLabel(Player player)=>string.IsNullOrWhiteSpace(player.Member.Name)?"未设置":player.Member.Name;
    static string ColorCss(string value)=>value.Length==9?$"#{value[3..]}{value[1..3]}":value;
    static Div DataLabel(string label,Node content)=>Styled("column","gap:3px;min-width:110px;",Tx(label,"subtitle"),content);
    readonly PortableTeamMediaService teamMedia=new();
    async Task DataPickImage(Action<string> apply,Func<bool>? stillValid=null)
    {
        try
        {
            var sourceGame=game;
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择图片",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            await DataHandleChosenImage(path,sourceGame,apply,stillValid);
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("图片选择失败："+ex.Message));}
    }
    // Split native picker from actual read-only safety decision so the same path can be exercised
    // with synthetic fixture images, without opening the user's file picker.
    async Task DataHandleChosenImage(string path,Game sourceGame,Action<string> apply,Func<bool>? stillValid=null)
    {
        bool Current()=>ReferenceEquals(game,sourceGame)&&(stillValid?.Invoke()??true);
        try
        {
            var inspected=await Task.Run(()=>teamMedia.InspectSelectedImageAsync(path,FrontedImagePurpose.UiElement));
            var validation=inspected.Validation;
            if(validation.IsValid)
            {
                await DataPrepareAndApplyImage(inspected,false,sourceGame,apply,stillValid,null,false);
                return;
            }
            if(validation.ErrorCode is not ("ImageTooLarge" or "ImageTooManyPixels"))throw new InvalidDataException(validation.ErrorCode+": "+validation.ErrorMessage);
            Root?.Host?.Dispatcher?.Post(()=>{
                if(!Current()){Report("当前对局或队员已变化，未替换图片");return;}
                var previous=modalOpen.Peek()?modalContent:null;
                bool busy=false;
                void Resume(){if(previous is not null)ShowModal(previous);else CloseModal();}
                // Original TeamInfo compression workflow requires an explicit choice first.
                // Do not decode, compress or write any managed copy until the user accepts.
                ShowModal(()=>DataStack(Tx("压缩图片","heading"),
                    Tx("所选图片超过队伍标志或选手照片的尺寸限制。可在保留原图的情况下压缩后应用。"),
                    RawText($"{Path.GetFileName(inspected.FilePath)} · {inspected.Width} × {inspected.Height} · {validation.FileBytes/1024d:F0} KB","subtitle"),
                    Tx($"图片限制：{FrontedLayoutLimits.MaxUiImageLongSide} px、{FrontedLayoutLimits.MaxUiImageBytes/1024d/1024d:F0} MiB。"),
                    busy?new F.ProgressRing{IsIndeterminate=true,Diameter=20}:new F.Border(),
                    DataRow(new F.Button(AppLocale.Text("取消"),_=>Resume()){Id="TeamImageCompressCancel",IsEnabled=!busy},
                            new F.Button(AppLocale.Text("压缩并应用"),e=>{if(busy)return;busy=true;Refresh();_ = DataPrepareAndApplyImage(inspected,true,sourceGame,apply,stillValid,previous,true);}){Id="TeamImageCompressConfirm",IsAccent=true,IsEnabled=!busy})));
            });
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("图片选择失败："+ex.Message));}
    }
    async Task DataPrepareAndApplyImage(InspectedTeamImage inspected,bool allowCompression,Game sourceGame,Action<string> apply,Func<bool>? stillValid,Func<Node>? previousModal,bool restoreModal)
    {
        try
        {
            var prepared=await Task.Run(()=>teamMedia.PrepareImageAsync(inspected.FilePath,FrontedImagePurpose.UiElement,allowCompression,expected:inspected));
            Root?.Host?.Dispatcher?.Post(()=>{
                if(restoreModal){if(previousModal is not null)ShowModal(previousModal);else CloseModal();}
                if(!ReferenceEquals(game,sourceGame)||!(stillValid?.Invoke()??true)){Report("当前对局或队员已变化，未替换图片");return;}
                apply(prepared.FilePath);Refresh();
                if(prepared.Compression?.WasCompressed==true)
                    Report($"图片已安全压缩并保存副本：{prepared.Compression.OriginalBytes/1024d:F0} KB → {prepared.Compression.CompressedBytes/1024d:F0} KB（原图未修改）");
                else Report("已保存图片副本（原图未修改）");
            });
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>{
            if(restoreModal){if(previousModal is not null)ShowModal(previousModal);else CloseModal();}
            Report("图片选择失败："+ex.Message);
        });}
    }
    Node TeamMediaImage(string? path,float width,float height,F.Stretch stretch=F.Stretch.Uniform)
        =>DataFluentImage(teamMedia.ThumbnailOrOriginal(path),width,height,stretch);
    async Task DataImportTeam(Team team)
    {
        try
        {
            var sourceGame=game;
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入队伍 JSON",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            var imported=await teamMedia.PrepareImportAsync(path,team);
            Root?.Host?.Dispatcher?.Post(()=>{
                if(!ReferenceEquals(game,sourceGame)){Report("当前对局已变化，未导入队伍");return;}
                Confirm("导入队伍",$"替换{TeamLabel(team.TeamType)}的队伍名称、队员和标志？",()=>{
                    if(!ReferenceEquals(game,sourceGame)){Report("当前对局已变化，未导入队伍");return;}
                    PortableTeamMediaService.ApplyImportedTeam(team,imported);dataTeamNameDrafts.Remove(team);dataTeamColorDrafts.Remove(team);Refresh();Report("已导入队伍");
                });
            });
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("导入失败："+ex.Message));}
    }
    async Task DataExportTeam(Team team)
    {
        try
        {
            var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择队伍 JSON 导出目录"});
            if(!result.IsOk||result.Value?.Path is not {} folder)return;
            string prefix=team.TeamType==TeamType.HomeTeam?"home-team":"away-team";
            string path=Path.Combine(folder,$"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            await using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using var writer=new StreamWriter(stream);await writer.WriteAsync(GameJson.WriteTeam(team));await writer.FlushAsync();
            Root?.Host?.Dispatcher?.Post(()=>Report("已导出队伍："+path));
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("导出失败："+ex.Message));}
    }
    void DataTeamName(Team team)
    {
        string draft=team.Name;
        ShowModal(()=>Box("column",Tx("修改队名","heading"),Field(draft,s=>draft=s),
            Row(Btn("取消",CloseModal),Btn("确定",()=>{team.Name=draft.Trim();CloseModal();Refresh();},"btn btn-primary"))));
    }
    void DataToggleMember(Team team,Member member)
    {
        if(!MatchDataActions.ToggleMember(team,member)){Report("上场人数已满");return;}
        Refresh();
    }
    void DataRemoveMember(Team team,Member member)
    {
        var roster=member.Camp==Camp.Sur?team.SurMemberList:team.HunMemberList;
        if(roster.Count<=(member.Camp==Camp.Sur?4:1)){Report("不能移除最低人数名单");return;}
        Confirm("删除队员",$"删除 {member.Name}？",()=>{
            MatchDataActions.RemoveMember(team,member);Refresh();
        });
    }
    bool DataMemberPresent(Member member)=>home.SurMemberList.Contains(member)||home.HunMemberList.Contains(member)||away.SurMemberList.Contains(member)||away.HunMemberList.Contains(member);
    void DataConfirmClearMemberImage(Member member)
    {
        if(!member.IsImageValid||!DataMemberPresent(member))return;
        var previous=modalContent;
        void Resume(){if(previous is not null)ShowModal(previous);else CloseModal();}
        ShowModal(()=>DataStack(Tx("移除照片","heading"),Tx("是否确认移除选手照片？原文件不会被删除。"),
            DataRow(new F.Button(AppLocale.Text("取消"),_=>Resume()){Id="TeamMemberClearCancel"},
                new F.Button(AppLocale.Text("移除照片"),_=>{if(DataMemberPresent(member))member.ImageUri=string.Empty;Resume();Refresh();}){Id="TeamMemberClearConfirm",IsAccent=true})));
    }
    void DataMemberInfo(Member member)
    {
        string name=member.Name,id=member.GameId;
        ShowModal(()=>Box("column",Tx("选手详情","heading"),TourTarget(TeamMediaImage(member.Image?.FilePath,120,120,F.Stretch.Uniform),"TeamMemberPreview"),
            DataLabel("选手姓名",TourTarget(Field(name,s=>name=s),"MemberDialogName")),DataLabel("游戏 ID",TourTarget(Field(id,s=>id=s),"MemberDialogGameId")),
            Row(TourTarget(DataIconButton(member.IsImageValid?"更换照片":"设置照片",F.Symbol.Add,()=>_ = DataPickImage(path=>member.ImageUri=path,()=>DataMemberPresent(member)),""),"TeamMemberSetPhoto"),new F.Button(AppLocale.Text("移除照片"),_=>DataConfirmClearMemberImage(member)){Id="TeamMemberClearPhoto",IsEnabled=member.IsImageValid}),
            Row(TourTarget(Btn("取消",CloseModal),"MemberDialogCancel"),TourTarget(Btn("保存",()=>{member.Name=name.Trim();member.GameId=id.Trim();CloseModal();Refresh();},"btn btn-primary"),"MemberDialogSave"))));
    }
    // The upstream Card.xaml uses padding 10, bottom/right margin 10, corner radius 8, no explicit border.
    static Node DataCard(Node child,string style="")=>new F.Border(child){Class="card",Padding=10,CornerRadius=8,BorderThickness=0,Style="margin:0 10px 10px 0;padding:10px;border:0;border-radius:8px;"+style};
    static F.StackPanel DataStack(params Node[] children)=>new(children){Spacing=10};
    static F.StackPanel DataRow(params Node[] children)=>new(children){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=10,Style="align-items:center;"};
    static F.WrapPanel DataWrap(params Node[] children)=>new(children){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=0};
    static Node DataIconLabel(string title,F.Symbol symbol)=>new F.StackPanel(new F.SymbolIcon(symbol){Size=16},Tx(title)){
        Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=10,Style="align-items:center;"};
    static F.Button DataIconButton(string title,F.Symbol symbol,Action action,string style="")=>new(){
        Children=[DataIconLabel(title,symbol)],OnClick=_=>action(),Style=style,AriaLabel=AppLocale.Text(title)};
    // Use the shared component-local reactive draft. A freshly generated virtual TextBox
    // is not the retained component instance, so mutating its Text inside a closure is insufficient.
    static FrontedInputField DataEditable(F.TextBox box)=>new(){
        Value=box.Text??box.DefaultText,Changed=box.TextChanged,InputStyle=box.Style.Text,
        TargetId=box.Id,Placeholder=box.PlaceholderText,MaxLength=box.MaxLength,Submitted=box.Submitted
    };
    static F.TextBox DataReadOnly(string text,string placeholder,string style="")=>new(){Text=text,IsReadOnly=true,PlaceholderText=placeholder,Style=style};
    static Node DataFluentImage(string? path,float width,float height,F.Stretch stretch=F.Stretch.Uniform)
        =>string.IsNullOrWhiteSpace(path)||!File.Exists(path)?new F.Border(){Width=width,Height=height,CornerRadius=8}
            :new F.Image(ImageSource.FromFile(path)){Width=width,Height=height,Stretch=stretch,Style="border-radius:8px;"};
    static global::AwAUI.Color TeamPickerColor(string hex)
    {
        if(!ColorHelper.TryParseColor(hex,out var color))return global::AwAUI.Color.FromRgb(0,120,212);
        return global::AwAUI.Color.FromRgba(color.R,color.G,color.B,color.A);
    }
    static string TeamPickerHex(global::AwAUI.Color c)=>$"#{(byte)Math.Clamp(Math.Round(c.A*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.R*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.G*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.B*255),0,255):X2}";
    void DataTeamColor(Team team)
    {
        string draft=dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex);
        var picker=new F.ColorPicker{DefaultColor=TeamPickerColor(draft),ColorChanged=value=>draft=TeamPickerHex(value),IsAlphaEnabled=true,IsHexInputVisible=true,IsColorChannelTextInputVisible=true};
        ShowModal(()=>DataStack(Tx("队伍展示颜色","title"),picker,
            DataRow(Btn("取消",CloseModal),Btn("确认",()=>{dataTeamColorDrafts[team]=draft;CloseModal();Refresh();},"btn btn-primary"))));
    }
    Node DataMemberCard(Team team,Member member)
    {
        bool canToggle=member.IsOnField||team.CanMemberOnField(member.Camp);
        bool canRemove=(member.Camp==Camp.Sur?team.SurMemberList.Count>4:team.HunMemberList.Count>1);
        var toggle=new F.ToggleButton(){Children=[DataIconLabel(member.IsOnField?"下场":"上场",member.IsOnField?F.Symbol.Download:F.Symbol.Upload)],
            IsChecked=member.IsOnField,IsEnabled=canToggle,Style=$"width:76px;height:30px;background-color:{(member.IsOnField?"#db7093":"#006400")};color:white;",
            IsCheckedChanged=value=>{if(value!=member.IsOnField)DataToggleMember(team,member);}
        };
        var delete=DataIconButton("删除",F.Symbol.Delete,()=>DataRemoveMember(team,member));delete.IsEnabled=canRemove;delete.Style="width:74px;height:30px;";
        return new F.Grid(
            F.Grid.At(DataEditable(new F.TextBox{Id=team.TeamType+"-"+member.Camp+"-"+(member.Camp==Camp.Sur?team.SurMemberList.IndexOf(member):team.HunMemberList.IndexOf(member)),Text=member.Name,PlaceholderText="选手名称",TextChanged=s=>{member.Name=s;frontChanged?.Invoke();},Style="min-width:90px;height:35px;"}),0,0),
            F.Grid.At(toggle,0,1),F.Grid.At(TourTarget(DataIconButton("更多",F.Symbol.More,()=>DataMemberInfo(member),"width:74px;height:30px;"),team.TeamType+"-"+member.Camp+"-"+(member.Camp==Camp.Sur?team.SurMemberList.IndexOf(member):team.HunMemberList.IndexOf(member))+"-More"),0,2),F.Grid.At(delete,0,3)){
            ColumnDefinitions="*,Auto,Auto,Auto",ColumnSpacing=8,Style="margin:0 10px 10px 10px;"
        };
    }
    Node DataRoster(Team team,Camp camp)
    {
        var list=camp==Camp.Sur?team.SurMemberList:team.HunMemberList;
        return new F.StackPanel(Tx(CampLabel(camp)+"选手"),
            new F.StackPanel(list.Select(m=>DataMemberCard(team,m)).ToArray()){Style="margin-top:10px;"},
            DataRow(DataIconButton("添加选手",F.Symbol.Add,()=>{list.Add(new Member(camp));Refresh();}))){Spacing=0};
    }
    Node DataTeamCard(Team team)=>DataCard(DataStack(
        DataRow(Tx(team.TeamType==TeamType.HomeTeam?"主场队伍信息":"客场队伍信息","title"),TourTarget(DataIconButton("从 JSON 文件导入",F.Symbol.Import,()=>_ = DataImportTeam(team),"width:160px;height:30px;"),team.TeamType==TeamType.HomeTeam?"HomeTeamJsonImportButton":"AwayTeamJsonImportButton")),
        DataRow(DataEditable(new F.TextBox{Id=team.TeamType==TeamType.HomeTeam?"HomeTeamNameInput":"AwayTeamNameInput",Text=dataTeamNameDrafts.GetValueOrDefault(team,team.Name),PlaceholderText="队伍名称",TextChanged=s=>dataTeamNameDrafts[team]=s,Style="width:250px;height:35px;"}),
            TourTarget(DataIconButton("确认",F.Symbol.Accept,()=>{team.Name=dataTeamNameDrafts.GetValueOrDefault(team,team.Name).Trim();dataTeamNameDrafts.Remove(team);Refresh();},"width:74px;height:30px;"),team.TeamType==TeamType.HomeTeam?"HomeTeamNameConfirmButton":"AwayTeamNameConfirmButton")),
        new F.StackPanel(Tx("队伍颜色"),
            new F.StackPanel(
              new F.Button{Content="",Style="width:60px;height:30px;padding:0;border-radius:2px;background-color:"+ColorCss(dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex))+";",OnClick=_=>DataTeamColor(team)},
              DataEditable(new F.TextBox{Id=team.TeamType==TeamType.HomeTeam?"HomeTeamColorInput":"AwayTeamColorInput",Text=dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex),PlaceholderText="Hex 颜色",MaxLength=9,TextChanged=s=>dataTeamColorDrafts[team]=s,Style="width:150px;height:35px;",Submitted=_=>DataApplyColor(team)}),
              DataIconButton("应用颜色",F.Symbol.Accept,()=>DataApplyColor(team),"width:102px;height:30px;"),
              DataIconButton("恢复默认",F.Symbol.Undo,()=>{team.ColorHex=team.TeamType==TeamType.HomeTeam?Team.DefaultHomeColorHex:Team.DefaultAwayColorHex;dataTeamColorDrafts.Remove(team);Refresh();},"width:102px;height:30px;")){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=10,Style="align-items:center;margin-top:6px;"},
            Tx("","subtitle")){Spacing=0},
        new F.StackPanel(TourTarget(DataIconButton("设置队伍logo",F.Symbol.Edit,()=>_ = DataPickImage(path=>team.ImageUri=path,()=>ReferenceEquals(team,home)||ReferenceEquals(team,away)),"width:132px;height:30px;"),team.TeamType==TeamType.HomeTeam?"HomeTeamLogoButton":"AwayTeamLogoButton"),
            new F.Border(TeamMediaImage(team.Logo?.FilePath,70,70,F.Stretch.UniformToFill)){Style="margin:10px 0 10px 20px;",Width=70,Height=70,CornerRadius=8},
            new F.Border(RawText(AppLocale.Text("当前状态：")+AppLocale.Text(CampLabel(team.Camp)))){Width=150,Style="margin-left:20px;"}){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Style="align-items:center;"},
        TourTarget(DataStack(DataRoster(team,Camp.Sur),DataRoster(team,Camp.Hun)),team.TeamType==TeamType.HomeTeam?"HomePlayerListPanel":"AwayPlayerListPanel")),"width:464px;max-width:100%;");
    void DataApplyColor(Team team)
    {
        if(!ColorHelper.TryNormalizeHex(dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex),out var hex)){Report("请输入正确色值");return;}
        team.ColorHex=hex;dataTeamColorDrafts.Remove(team);Refresh();
    }
    Node TeamPage()=>DataWrap(DataTeamCard(home),DataTeamCard(away),
        TourTarget(DataCard(DataStack(Tx("当前上场选手","title"),Tx("求生者"),
          new F.StackPanel(game.SurPlayerList.Select((p,i)=>(Node)DataRow(
            DataReadOnly(p.Member.Name,"选手姓名","min-width:250px;"),
            new F.StackPanel(Enumerable.Range(0,game.SurPlayerList.Count).Where(j=>j!=i).Select(j=>Btn((j+1).ToString(),()=>{game.SwapMembersInPlayers(i,j);Refresh();})).ToArray()){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=10}
          )).ToArray()){Spacing=10},
          Tx("监管者"),DataReadOnly(game.HunPlayer.Member.Name,"选手姓名","min-width:250px;"))),"HomePlayerPositionPanel"));
    static readonly (GameResult Result,string Label,int Sur,int Hun)[] DataScoreResults =
    [(GameResult.Escape4,"4跑",5,0),(GameResult.Escape3,"3跑",3,1),(GameResult.Tie,"平局",2,2),(GameResult.Out3,"3抓",1,3),(GameResult.Out4,"4抓",0,5)];
    void DataRefreshScore()
    {
        game.MatchScore.Recalculate(IsBo3());
        game.MatchScore.RefreshCurrentDisplay(game.GameProgress,game.SurTeam.TeamType,game.HunTeam.TeamType,IsBo3());
        Refresh();
    }
    void DataSetScore(GameResult result,ScoreHalf? target=null)
    {
        MatchDataActions.ApplyResult(game,IsBo3(),result,target);
        DataRefreshScore();
    }
    static void DataResetHalf(ScoreHalf? h)=>MatchDataActions.ResetHalf(h);
    void DataClearScore()
    {
        MatchDataActions.ClearScore(game,IsBo3());
        DataRefreshScore();
    }
    void DataSettleFree()
    {
        MatchDataActions.Settle(game);DataRefreshScore();
    }
    Node DataNumber(string name,int value,Action<int> set)
        =>DataRow(Tx(name),new F.NumberBox{Value=value,Minimum=0,Maximum=int.MaxValue,SmallChange=1,AcceptsExpression=false,
             SpinButtonPlacementMode=F.NumberBoxSpinButtonPlacementMode.Compact,Style="width:180px;",Culture=CultureInfo.InvariantCulture,
             NumberFormatter=n=>Math.Round(n).ToString("0",CultureInfo.InvariantCulture),ValueChanged=n=>{if(!double.IsFinite(n))return;set((int)Math.Clamp(Math.Round(n),0,int.MaxValue));DataRefreshScore();}});
    Node DataFreeTeam(Team t,FreeTeamScoreState s)=>Box("card",RawText(t.Name+" "+AppLocale.Text(TeamLabel(t.TeamType)),"title"),Row(
        DataNumber("当前小比分",s.CurrentMinorScore,n=>s.CurrentMinorScore=n),
        DataNumber("总小比分",s.TotalMinorScore,n=>s.TotalMinorScore=n),
        DataNumber("大比分胜场",s.MajorWin,n=>s.MajorWin=n),
        DataNumber("大比分平局",s.MajorTie,n=>s.MajorTie=n)));
    Node DataScoreButtons(ScoreHalf? h=null)=>Row(DataScoreResults.Select(p=>Btn($"{p.Label} {p.Sur}:{p.Hun}",()=>DataSetScore(p.Result,h),
        (h??game.MatchScore.GetHalf(game.GameProgress,IsBo3()))?.Result==p.Result?"btn btn-primary":"btn")).ToArray());
    string DataGameLabel(ScoreGameKey key)=>"第"+key.GameNumber+"局"+(key.GameKind==ScoreGameKind.Overtime?" 加赛":"");
    Node DataFreeHalf(FreeGlobalScoreHalf h)=>Card(h.HalfKind==ScoreHalfKind.FirstHalf?"上半场":"下半场",
        Row(Btn(h.IsCompleted?"已完成 ✓":"标为完成",()=>{h.IsCompleted=!h.IsCompleted;h.IsInitialized=true;DataRefreshScore();},h.IsCompleted?"btn btn-primary":"btn"),
            Btn("阵营："+CampLabel(h.HomeCamp)+"/"+CampLabel(h.AwayCamp),()=>{(h.HomeCamp,h.AwayCamp)=(h.AwayCamp,h.HomeCamp);h.IsInitialized=true;DataRefreshScore();}),
            Btn("清除",()=>{h.Reset();DataRefreshScore();})),
        Row(DataNumber("主队",h.HomeMinorScore,n=>{h.HomeMinorScore=n;h.IsInitialized=true;}),DataNumber("客队",h.AwayMinorScore,n=>{h.AwayMinorScore=n;h.IsInitialized=true;})));
    sealed record DataScoreRow(string GameLabel,string HalfLabel,string RowStatusText,string ResultText,string HomeCampText,string AwayCampText,
        string HomeMinorScoreText,string AwayMinorScoreText,string HomeTotalMinorScoreText,string AwayTotalMinorScoreText,bool IsCurrentProgress);
    int scoreTableVersion;
    void ResetScoreTableSort(){scoreTableVersion++;Refresh();}
    Node DataStandardTable()
    {
        int totalHome=0,totalAway=0;
        var rows=new List<DataScoreRow>();
        foreach(var score in game.MatchScore.Games.Where(g=>ScoreGameVisibility.IsVisibleInBoMode(g.Key,IsBo3())).OrderBy(g=>g.Key.GameNumber).ThenBy(g=>g.Key.GameKind))
            foreach(var half in new[]{score.FirstHalf,score.SecondHalf})
            {
                totalHome+=half.HomeMinorScore??0;totalAway+=half.AwayMinorScore??0;
                bool current=half.Progress==game.GameProgress;
                string CampFor(TeamType team)=>half.SurTeamTypeWhenRecorded==team?CampLabel(Camp.Sur):half.HunTeamTypeWhenRecorded==team?CampLabel(Camp.Hun):"-";
                rows.Add(new(DataGameLabel(score.Key),half.HalfKind==ScoreHalfKind.FirstHalf?"上半场":"下半场",current?"当前":half.HasResult?"已记录":"未记录",
                    half.Result is {} result?DataScoreResults.First(x=>x.Result==result).Label:"-",CampFor(TeamType.HomeTeam),CampFor(TeamType.AwayTeam),
                    half.HomeDisplayText,half.AwayDisplayText,totalHome.ToString(),totalAway.ToString(),current));
            }
        AotTableColumn<DataScoreRow> Column(string header,int width,Func<DataScoreRow,string> format,bool numeric=false)
            =>new(AppLocale.Text(header),width,r=>AppLocale.Text(format(r)),numeric?r=>int.TryParse(format(r),out int value)?value:(IComparable?)null:null);
        return DataCard(DataStack(DataRow(Tx("比分预览表","title"),Btn("恢复默认排序",ResetScoreTableSort)),
            new AotTypedTable<DataScoreRow>{
                Key="score-table-"+scoreTableVersion,Rows=rows,Dark=dark.Value,ViewHeight=320,IsHighlighted=r=>r.IsCurrentProgress,
                RowKey=r=>r.GameLabel+r.HalfLabel,
                Columns=[
                    Column("场次",90,r=>r.GameLabel),Column("半场",80,r=>r.HalfLabel),
                    Column("状态",80,r=>r.RowStatusText),Column("结果",80,r=>r.ResultText),
                    Column("主队阵营",110,r=>r.HomeCampText),Column("客队阵营",110,r=>r.AwayCampText),
                    Column("主队小比分",120,r=>r.HomeMinorScoreText,true),Column("客队小比分",120,r=>r.AwayMinorScoreText,true),
                    Column("主队总小比分",120,r=>r.HomeTotalMinorScoreText,true),Column("客队总小比分",120,r=>r.AwayTotalMinorScoreText,true)
                ]}));
    }
    Node ScorePage()
    {
        var state=game.MatchScore;
        state.RefreshCurrentDisplay(game.GameProgress,game.SurTeam.TeamType,game.HunTeam.TeamType,IsBo3());
        bool free=game.GameProgress==GameProgress.Free;
        Node Preset(GameResult result,int minWidth=100)
        {
            var p=DataScoreResults.First(p=>p.Result==result);
            string style=$"width:{minWidth}px;height:40px;margin:10px;flex-shrink:0;";
            if(free)return new F.Button(AppLocale.Text(p.Label),_=>DataSetScore(result)){Id="ScorePreset-"+result,Style=style};
            return new F.ToggleButton(AppLocale.Text(p.Label)){Id="ScorePreset-"+result,Style=style,IsChecked=state.GetHalf(game.GameProgress,IsBo3())?.Result==result,IsCheckedChanged=v=>{if(v==true)DataSetScore(result);}};
        }
        Node ActionButton(string title,Action action,int width=150)=>new F.Button(AppLocale.Text(title),_=>action()){Style=$"width:{width}px;height:40px;margin:10px;"};
        void Reset()=>Confirm("重置比分","清除当前赛制的全部比分？",()=>{
            if(free)state.FreeScore.Reset();else foreach(var g in state.Games){DataResetHalf(g.FirstHalf);DataResetHalf(g.SecondHalf);}DataRefreshScore();});
        var left=new F.StackPanel(Preset(GameResult.Escape4),Preset(GameResult.Escape3)){Style="align-items:center;"};
        var middle=new F.StackPanel(Preset(GameResult.Tie,140)){Style="align-items:center;margin-top:30px;"};
        var right=new F.StackPanel(Preset(GameResult.Out4),Preset(GameResult.Out3)){Style="align-items:center;"};
        var commands=free?new F.StackPanel(ActionButton("大比分结算",DataSettleFree),ActionButton("清除当前小比分",DataClearScore),ActionButton("总清零",Reset)){Style="align-items:center;"}
            :new F.StackPanel(ActionButton("总清零",Reset),ActionButton("清除当前半场比分",DataClearScore)){Style="align-items:center;"};
        var col=new List<Node>{F.Grid.At(left,0,0),F.Grid.At(middle,0,1),F.Grid.At(right,0,2),F.Grid.At(commands,0,3)};
        if(free)col.Add(F.Grid.At(new F.StackPanel(ActionButton("手动编辑游戏内比分",OpenFreeInGameScoreEditor,150),ActionButton("手动编辑全局比分",OpenFreeGlobalScoreEditor,136)){Style="align-items:center;"},0,4));
        var selector=new F.Grid(col.ToArray()){Id="ScoreSelectorPanel",ColumnDefinitions=free?"120,160,120,170,170":"120,160,120,170,350",Style="align-self:flex-start;margin-top:10px;"};
        Text Summary(string name,int wins,int ties,string current,int total)
        {
            var text=RawText($"{name}  W:{wins} D:{ties}  {AppLocale.Text("小比分")}: {current}  {AppLocale.Text("总小比分")}: {total}");
            text.Style="white-space:pre;";return text;
        }
        var homeText=Summary(home.Name,state.HomeMajorWin,state.HomeMajorTie,state.HomeCurrentMinorScoreText,state.HomeTotalMinorScore);
        var awayText=Summary(away.Name,state.AwayMajorWin,state.AwayMajorTie,state.AwayCurrentMinorScoreText,state.AwayTotalMinorScore);
        var info=new F.StackPanel(homeText,awayText){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=28,Style="justify-content:center;align-items:center;margin-bottom:10px;"};
        var header=new F.StackPanel(Tx("比分控制","title"),free?new Text(AppLocale.Text("当前为自由对局模式，比分自然叠加，不按照对局进度自动计算")){Style="color:#ffdc00;font-weight:600;font-size:14px;"}:new F.Border()){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=14,Style="align-items:center;"};
        var control=DataCard(new F.StackPanel(header,selector,info){Spacing=0},free?"width:760px;flex-shrink:0;align-self:flex-start;":"width:940px;flex-shrink:0;align-self:flex-start;");
        return new F.StackPanel(free?[control]:[control,DataStandardTable()]){Spacing=10,Style="align-items:flex-start;margin-top:-8px;"};
    }
    Node DataStats(Player player,bool hunter)
    {
        var d=player.Data;
        Node Input(string title,string value,Action<string> set)=>DataRow(Tx(title),DataEditable(new F.TextBox{
            Id="Stat-"+(hunter?"Hun":game.SurPlayerList.IndexOf(player).ToString())+"-"+title,Text=value,PlaceholderText=AppLocale.Text(title),TextChanged=s=>{set(s);frontChanged?.Invoke();},Style="width:150px;height:35px;"}));
        Node[] stats=hunter?
            [Input("剩余密码机",d.RemainingCipher,s=>d.RemainingCipher=s),Input("破坏板子",d.PalletsDestroyed,s=>d.PalletsDestroyed=s),Input("命中求生者",d.SurvivorHits,s=>d.SurvivorHits=s),Input("恐惧震慑",d.TerrorShocks,s=>d.TerrorShocks=s),Input("击倒",d.Knockdowns,s=>d.Knockdowns=s)]:
            [Input("破译进度",d.DecodingProgress,s=>d.DecodingProgress=s),Input("砸板命中次数",d.PalletStrikes,s=>d.PalletStrikes=s),Input("救人次数",d.Rescues,s=>d.Rescues=s),Input("治疗次数",d.Heals,s=>d.Heals=s),Input("牵制时长 (秒)",d.ContainmentTime,s=>d.ContainmentTime=s)];
        return new F.Border(DataStack(DataReadOnly(player.Character?.Name??"","角色名称","width:244px;height:35px;"),DataStack(stats))){Class="card data-stat-card",Padding=10,CornerRadius=8,BorderThickness=0,Style="width:264px;margin:0 10px 10px 0;padding:10px;border:0;border-radius:8px;"};
    }
    readonly State<bool> dataOcrRunning=new(false);
    bool GameDataAutoFillAtTop=>settings.ShowSmartBpAutoFillOnGameData||dataOcrRunning.Value;
    Node GameDataAutoFillCard(bool showSetting,bool showScan=true)
    {
        var scan=DataIconButton("自动识别并填写赛后数据",F.Symbol.Scan,()=>_ = DataRecognizeImage(),"align-self:flex-start;");
        scan.Id=showSetting?"GameDataAutoFillBottomButton":"GameDataAutoFillTopButton";scan.IsEnabled=!dataOcrRunning.Value;
        var nodes=new List<Node>{Tx("SmartBP","title")};if(showScan)nodes.Add(scan);
        if(showSetting)nodes.Add(new F.ToggleSwitch{Id="GameDataAutoFillTopToggle",IsOn=settings.ShowSmartBpAutoFillOnGameData,
            OnContent=AppLocale.Text("在赛后数据顶部显示识别入口"),OffContent=AppLocale.Text("在赛后数据顶部显示识别入口"),
            IsOnChanged=value=>{settings.ShowSmartBpAutoFillOnGameData=value;PersistSettings();Refresh();}});
        if(dataOcrRunning.Value)nodes.Add(DataStack(DataRow(new F.ProgressRing{Diameter=16,IsIndeterminate=true},new F.ProgressBar{IsIndeterminate=true,Style="height:6px;flex:1;"}),Tx("正在识别赛后数据","subtitle")));
        return TourTarget(DataCard(DataStack(nodes.ToArray())),showSetting?"GameDataAutoFillBottomCard":"GameDataAutoFillTopCard");
    }
    Node GameDataPage(bool embedded=false)
    {
        var nodes=new List<Node>();
        if(GameDataAutoFillAtTop)nodes.Add(GameDataAutoFillCard(false));
        nodes.Add(Tx("求生者","title"));
        nodes.Add(DataWrap(game.SurPlayerList.Select(p=>DataStats(p,false)).ToArray()));
        nodes.Add(Tx("监管者","title"));
        nodes.Add(DataWrap(DataStats(game.HunPlayer,true)));
        nodes.Add(GameDataAutoFillCard(true,!GameDataAutoFillAtTop));
        return new F.StackPanel(nodes.ToArray()){Spacing=10,Style=embedded?"":"margin-top:-8px;"};
    }
    async Task DataRecognizeImage()
    {
        if(dataOcrRunning.Peek()){Report("正在识别赛后数据，请稍候");return;}
        try
        {
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择赛后统计图片（PNG/BMP）",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            Root?.Host?.Dispatcher?.Post(()=>dataOcrRunning.Value=true);
            var sourceGame=game;
            Report("正在本地识别赛后数据…");
            var recognition=await RecognizePostGameSelectedAsync(path,CancellationToken.None);
            Root?.Host?.Dispatcher?.Post(()=>{
                if(!ReferenceEquals(game,sourceGame)){Report("当前对局已变化，未应用识别结果");return;}
                var assignedRows=new HashSet<int>();var assignedPlayers=new HashSet<Player>();
                ShowModal(()=>Box("column",Tx("识别结果 · 请核对后逐行应用","heading"),
                    Tx($"已识别 {recognition.Table.Rows.Count} 行 · {recognition.Provider}","subtitle"),
                    Tx("空白字段不会覆盖现有数据；确认对应选手和阵营后，点击将这一行写入。"),
                    Box("column",recognition.Table.Rows.Select(r=>(Node)Box("card",RawText(
                        $"{AppLocale.Text("第")} {r.RowIndex+1} {AppLocale.Text("行")} · {r.PlayerName} {r.CharacterName}","title"),
                        RawText(string.Join(" / ",r.Values.Select(x=>string.IsNullOrWhiteSpace(x)?"—":x))),
                        assignedRows.Contains(r.RowIndex)?Tx("已应用 ✓","subtitle"):
                        Row(game.SurPlayerList.Append(game.HunPlayer).Where(p=>!assignedPlayers.Contains(p)).Select(p=>Btn(
                            (ReferenceEquals(p,game.HunPlayer)?"监管 ":"求生 ")+MemberLabel(p),()=>{
                                if(!ReferenceEquals(game,sourceGame)){CloseModal();Report("当前对局已变化，未应用识别结果");return;}
                                MatchDataActions.ApplyStats(p.Data,ReferenceEquals(p,game.HunPlayer),r.Values);
                                assignedRows.Add(r.RowIndex);assignedPlayers.Add(p);Refresh();
                            })).ToArray()))).ToArray()),Btn("完成",CloseModal)));
                Report(recognition.Table.Rows.Count==0?"未识别到有效统计行，请选择清晰完整的赛后图片":"识别完成，等待手动确认");
            });
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("OCR 识别失败："+ex.Message));}
        finally{Root?.Host?.Dispatcher?.Post(()=>dataOcrRunning.Value=false);}
    }
    Node DataTalentToggle(string label,string file,bool selected,Action change)
    {
        return new F.ToggleButton{
            Children=[new F.StackPanel(DataFluentImage(Path.Combine(ResourceRoot,file.Replace('/',Path.DirectorySeparatorChar)),50,50),
                Tx(label)){Spacing=5,Style="align-items:center;"}],Style="margin:0 10px 10px 0;",
            IsChecked=selected,IsCheckedChanged=value=>{if(value==true){change();Refresh();}}
        };
    }
    Node DataTalents(Player p,bool hunter)
    {
        var t=p.Talent;
        Node Toggle(string label,string file,bool value,Action action)=>new F.ToggleButton{
            IsChecked=value,Style="width:50px;height:50px;padding:4px;",
            AriaLabel=label,Children=[DataFluentImage(Path.Combine(ResourceRoot,"talent",hunter?"hun":"sur",dark.Value?"white":"black",file+".png"),26,26)],
            IsCheckedChanged=v=>{if(v!=value){action();Refresh();}}
        };
        Node top,left,right,bottom;
        if(hunter)
        {
            top=Toggle("禁闭空间","ConfinedSpace",t.ConfinedSpace,()=>t.ConfinedSpace=!t.ConfinedSpace);
            left=Toggle("张狂","Insolence",t.Insolence,()=>t.Insolence=!t.Insolence);
            right=Toggle("底牌","TrumpCard",t.TrumpCard,()=>t.TrumpCard=!t.TrumpCard);
            bottom=Toggle("挽留","Detention",t.Detention,()=>t.Detention=!t.Detention);
        }
        else
        {
            top=Toggle("飞轮效应","FlywheelEffect",t.FlywheelEffect,()=>t.FlywheelEffect=!t.FlywheelEffect);
            left=Toggle("膝跳反射","KneeJerkReflex",t.KneeJerkReflex,()=>t.KneeJerkReflex=!t.KneeJerkReflex);
            right=Toggle("回光返照","BorrowedTime",t.BorrowedTime,()=>t.BorrowedTime=!t.BorrowedTime);
            bottom=Toggle("化险为夷","TideTurner",t.TideTurner,()=>t.TideTurner=!t.TideTurner);
        }
        return new F.StackPanel(DataReadOnly(p.Character?.Name??"","角色名称","width:180px;height:34px;margin:10px 0;"),
            new F.StackPanel(top,new F.StackPanel(left,right){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=60},bottom){
                Style="align-items:center;margin:10px;"}){Width=180,Style="margin:0 10px 10px 0;"};
    }
    static readonly (TraitType Type,string Label)[] DataTraits=[(TraitType.Listen,"聆听"),(TraitType.Abnormal,"失常"),(TraitType.Excitement,"兴奋"),(TraitType.Patroller,"巡视者"),(TraitType.Teleport,"传送"),(TraitType.Peeper,"窥视者"),(TraitType.Blink,"闪现"),(TraitType.Warp,"移形")];
    Node TalentPage()=>DataWrap(
        DataCard(DataStack(Tx("求生者天赋","title"),DataWrap(game.SurPlayerList.Select(p=>DataTalents(p,false)).ToArray()))),
        DataCard(DataStack(Tx("监管者天赋","title"),DataTalents(game.HunPlayer,true))),
        DataCard(DataStack(Tx("监管者辅助特质","title"),
          new F.ToggleSwitch{IsOn=traitVisible.Value,OnContent=AppLocale.Text("启用"),OffContent=AppLocale.Text("启用"),IsOnChanged=v=>{traitVisible.Value=v;Refresh();}},
          traitVisible.Value?DataWrap(DataTraits.Select(t=>DataTalentToggle(t.Label,$"trait/{(dark.Value?"white":"black")}/{t.Type}.png",game.HunPlayer.Trait.TraitName==t.Type,()=>game.HunPlayer.Trait=new Trait(t.Type))).ToArray()):new F.Border())));
}






