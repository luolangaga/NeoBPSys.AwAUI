using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
using System.Globalization;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    readonly State<bool> traitVisible = new(true);
    public bool MatchTraitVisible => traitVisible.Value;
    readonly Dictionary<Team,string> dataTeamNameDrafts=new(),dataTeamColorDrafts=new();
    int scoreSort;
    bool scoreDescending;
    static string CampLabel(Camp? camp)=>camp==Camp.Sur?"求生者":camp==Camp.Hun?"监管者":"—";
    static string TeamLabel(TeamType? type)=>type==TeamType.HomeTeam?"主队":type==TeamType.AwayTeam?"客队":"—";
    static string MemberLabel(Player player)=>string.IsNullOrWhiteSpace(player.Member.Name)?"未设置":player.Member.Name;
    static string ColorCss(string value)=>value.Length==9?$"#{value[3..]}{value[1..3]}":value;
    static Div DataLabel(string label,Node content)=>Styled("column","gap:3px;min-width:110px;",Tx(label,"subtitle"),content);
    async Task DataPickImage(Action<string> apply)
    {
        try
        {
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择图片",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            path=Path.GetFullPath(path);
            if(!File.Exists(path)||new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("图片大小必须小于16MB");
            if(!new[]{".png",".jpg",".jpeg",".bmp",".webp",".gif"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("请选择受支持的图片文件");
            ImageHelper.AddTrustedImageRoot(Path.GetDirectoryName(path)!);
            Root?.Host?.Dispatcher?.Post(()=>{apply(path);Refresh();});
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("图片选择失败："+ex.Message));}
    }
    async Task DataImportTeam(Team team)
    {
        try
        {
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入队伍 JSON",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            if(new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("队伍文件大小限制16MB");
            var imported=GameJson.ReadTeam(await File.ReadAllTextAsync(path));
            if(imported.SurMemberList.Count<4||imported.HunMemberList.Count<1||
               imported.SurMemberList.Any(m=>m.Camp!=Camp.Sur)||imported.HunMemberList.Any(m=>m.Camp!=Camp.Hun)||
               imported.SurMemberList.Count(m=>m.IsOnField)>4||imported.HunMemberList.Count(m=>m.IsOnField)>1)
                throw new InvalidDataException("队伍名单或上场人数不合法");
            Root?.Host?.Dispatcher?.Post(()=>Confirm("导入队伍",$"替换{TeamLabel(team.TeamType)}名单、队名和标志。",()=>{
                team.ImportTeamInfo(imported);dataTeamNameDrafts.Remove(team);dataTeamColorDrafts.Remove(team);Refresh();Report("已导入队伍");
            }));
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("导入失败："+ex.Message));}
    }
    void DataTeamName(Team team)
    {
        string draft=team.Name;
        ShowModal(()=>Box("column",Tx("修改队名","heading"),Field(draft,s=>draft=s),
            Row(Btn("取消",CloseModal),Btn("确定",()=>{team.Name=draft.Trim();CloseModal();Refresh();},"btn btn-primary"))));
    }
    void DataTeamColor(Team team)
    {
        string draft=team.ColorHex;
        ShowModal(()=>Box("column",Tx("自定义队伍颜色","heading"),DataLabel("色值 #AARRGGBB / #RRGGBB",Field(draft,s=>draft=s)),
            Row(Btn("恢复默认",()=>{team.ColorHex=team.TeamType==TeamType.HomeTeam?Team.DefaultHomeColorHex:Team.DefaultAwayColorHex;CloseModal();Refresh();}),
                Btn("取消",CloseModal),Btn("应用",()=>{if(!ColorHelper.TryNormalizeHex(draft,out var hex)){Report("请输入有效色值");return;}team.ColorHex=hex;CloseModal();Refresh();},"btn btn-primary"))));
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
    void DataMemberInfo(Member member)
    {
        string name=member.Name,id=member.GameId;
        ShowModal(()=>Box("column",Tx("选手详情","heading"),Pic(member.Image?.FilePath,100,100),
            DataLabel("选手姓名",Field(name,s=>name=s)),DataLabel("游戏 ID",Field(id,s=>id=s)),
            Row(Btn("选择选手照片",()=>_ = DataPickImage(path=>member.ImageUri=path)),Btn("清除照片",()=>{member.ImageUri=string.Empty;Refresh();})),
            Row(Btn("取消",CloseModal),Btn("保存",()=>{member.Name=name.Trim();member.GameId=id.Trim();CloseModal();Refresh();},"btn btn-primary"))));
    }
    Node DataMemberCard(Team team,Member member)
    {
        bool canToggle=member.IsOnField||team.CanMemberOnField(member.Camp);
        bool canRemove=(member.Camp==Camp.Sur?team.SurMemberList.Count>4:team.HunMemberList.Count>1);
        var toggle=Btn(member.IsOnField?"↓ 下场":"↑ 上场",()=>DataToggleMember(team,member));
        toggle.Style=$"background-color:{(member.IsOnField?"#db7093":"#006400")};color:#ffffff;opacity:{(canToggle?"1":".38")};";
        var delete=Btn("删除",()=>DataRemoveMember(team,member));if(!canRemove)delete.Style="opacity:.38;";
        return Styled("row","padding:0 10px 2px;flex-wrap:nowrap;",
            Field(member.Name,s=>{member.Name=s;frontChanged?.Invoke();},"flex:1;min-width:90px;"),toggle,
            Btn("⋯ 更多",()=>DataMemberInfo(member)),delete);
    }
    Node DataRoster(Team team,Camp camp)
    {
        var list=camp==Camp.Sur?team.SurMemberList:team.HunMemberList;
        return Box("column",Row(Tx(CampLabel(camp)+"队员"),Tx($"{list.Count(m=>m.IsOnField)}/{(camp==Camp.Sur?4:1)}","subtitle")),
             Box("column",list.Select(m=>DataMemberCard(team,m)).ToArray()),
             Row(Btn("＋ 添加选手",()=>{list.Add(new Member(camp));Refresh();})));
    }
    Node DataTeamCard(Team team)=>Styled("card","width:558px;max-width:100%;",
        Row(Tx(TeamLabel(team.TeamType)+"信息","title"),Btn("⇥ 从 JSON 导入",()=>_ = DataImportTeam(team))),
        Row(Field(dataTeamNameDrafts.GetValueOrDefault(team,team.Name),s=>dataTeamNameDrafts[team]=s,"width:250px;"),
            Btn("✓ 确认",()=>{team.Name=dataTeamNameDrafts.GetValueOrDefault(team,team.Name).Trim();dataTeamNameDrafts.Remove(team);Refresh();})),
        Tx("队伍展示颜色"),
        Row(new Div{Class="btn",Style="width:60px;height:30px;padding:0;background-color:"+ColorCss(team.ColorHex)+";",OnClick=_=>DataTeamColor(team)},
            Field(dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex),s=>dataTeamColorDrafts[team]=s,"width:150px;"),
            Btn("应用颜色",()=>{if(!ColorHelper.TryNormalizeHex(dataTeamColorDrafts.GetValueOrDefault(team,team.ColorHex),out var hex)){Report("请输入正确色值");return;}team.ColorHex=hex;dataTeamColorDrafts.Remove(team);Refresh();}),
            Btn("恢复默认",()=>{team.ColorHex=team.TeamType==TeamType.HomeTeam?Team.DefaultHomeColorHex:Team.DefaultAwayColorHex;dataTeamColorDrafts.Remove(team);Refresh();})),
        Row(Btn("设置队徽",()=>_ = DataPickImage(path=>team.ImageUri=path)),Pic(team.Logo?.FilePath,70,70,"cover"),Tx("当前状态："+CampLabel(team.Camp)),
            Btn("清除",()=>{team.ImageUri=string.Empty;Refresh();})),
        DataRoster(team,Camp.Sur),DataRoster(team,Camp.Hun));
    Node TeamPage()=>Box("roster-grid",DataTeamCard(home),DataTeamCard(away),Styled("card","width:340px;max-width:100%;",
        Tx("当前上场选手","title"),Tx("求生者"),
        Box("column",game.SurPlayerList.Select((p,i)=>(Node)Row(Tx($"{i+1}. {MemberLabel(p)}"),
          Btn("更换位置",()=>ShowModal(()=>Box("column",Tx("交换求生者位置","heading"),
            Row(Enumerable.Range(0,game.SurPlayerList.Count).Where(j=>j!=i).Select(j=>Btn($"{j+1}. {MemberLabel(game.SurPlayerList[j])}",()=>{game.SwapMembersInPlayers(i,j);CloseModal();Refresh();})).ToArray()),Btn("取消",CloseModal)))))).ToArray()),
        Row(Tx("监管者："),Tx(MemberLabel(game.HunPlayer)))));
    static readonly (GameResult Result,string Label,int Sur,int Hun)[] DataScoreResults =
    [(GameResult.Escape4,"四出",5,0),(GameResult.Escape3,"三出",3,1),(GameResult.Tie,"平局",2,2),(GameResult.Out3,"三杀",1,3),(GameResult.Out4,"四杀",0,5)];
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
    {
        int edited=value;
        return DataLabel(name,Row(Btn("−",()=>{set(Math.Max(0,edited-1));DataRefreshScore();}),
            Field(value.ToString(CultureInfo.InvariantCulture),s=>{
                if(int.TryParse(s,out var n)&&n>=0){edited=n;set(n);game.MatchScore.RefreshCurrentDisplay(game.GameProgress,game.SurTeam.TeamType,game.HunTeam.TeamType,IsBo3());frontChanged?.Invoke();}
            },"width:56px;"),Btn("＋",()=>{if(edited<int.MaxValue)set(edited+1);DataRefreshScore();})));
    }
    Node DataFreeTeam(Team t,FreeTeamScoreState s)=>Card(t.Name+" "+TeamLabel(t.TeamType),Row(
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
    Node DataStandardTable()
    {
        var games=game.MatchScore.Games.Where(g=>ScoreGameVisibility.IsVisibleInBoMode(g.Key,IsBo3())).ToArray();
        var rows=games.SelectMany(g=>new[]{(g:g,h:g.FirstHalf,i:0),(g:g,h:g.SecondHalf,i:1)}).ToArray();
        Func<(ScoreGame g,ScoreHalf h,int i),int> key=scoreSort switch{1=>r=>(int?)r.h.Result??-1,2=>r=>r.h.HomeMinorScore??-1,3=>r=>r.h.AwayMinorScore??-1,_=>r=>r.g.Key.GameNumber*4+(r.g.Key.GameKind==ScoreGameKind.Overtime?2:0)+r.i};
        var sorted=scoreDescending?rows.OrderByDescending(key):rows.OrderBy(key);
        return Card("全局比分",Row(new[]{"场次","结果","主队","客队"}.Select((label,i)=>Btn(label+(scoreSort==i?(scoreDescending?" ↓":" ↑"):""),()=>{
             if(scoreSort==i)scoreDescending=!scoreDescending;else{scoreSort=i;scoreDescending=false;}Refresh();})).ToArray()),
             Box("column",sorted.Select(r=> (Node)Styled("choice","justify-content:space-between;flex-wrap:wrap;",
                Tx(DataGameLabel(r.g.Key)+(r.i==0?" 上半":" 下半")),Tx(r.h.Result is {} result?DataScoreResults.First(x=>x.Result==result).Label:"未完成"),
                Tx(r.h.HomeDisplayText),Tx(r.h.AwayDisplayText),
                Tx(TeamLabel(r.h.SurTeamTypeWhenRecorded)+" 求生 / "+TeamLabel(r.h.HunTeamTypeWhenRecorded)+" 监管","subtitle"),
                Btn("编辑",()=>ShowModal(()=>Box("column",Tx("编辑结果","heading"),DataScoreButtons(r.h),
                  Row(Btn("清除",()=>{DataResetHalf(r.h);CloseModal();DataRefreshScore();}),Btn("完成",CloseModal))))))).ToArray()));
    }
    Node ScorePage()
    {
        var state=game.MatchScore;
        state.RefreshCurrentDisplay(game.GameProgress,game.SurTeam.TeamType,game.HunTeam.TeamType,IsBo3());
        var free=game.GameProgress==GameProgress.Free;
        return Box("column",Tx("比分","heading"),Card("当前比分",
            Row(Tx(game.SurTeam.Name+" · 求生者"),Tx(state.CurrentSurTeamMinorScoreText,"heading"),Tx(":"),Tx(state.CurrentHunTeamMinorScoreText,"heading"),Tx(game.HunTeam.Name+" · 监管者")),
            DataScoreButtons(),Row(Btn("清除当前比分",DataClearScore),free?Btn("结算大比分",DataSettleFree):Tx("当前进程："+ProgressName(game.GameProgress)),
            Btn("重置比分",()=>Confirm("重置比分","清除当前赛制的全部比分？",()=>{
                if(free)state.FreeScore.Reset();else foreach(var g in state.Games){DataResetHalf(g.FirstHalf);DataResetHalf(g.SecondHalf);}DataRefreshScore();})))),
            free?Box("column",DataFreeTeam(home,state.FreeScore.Home),DataFreeTeam(away,state.FreeScore.Away),
               Card("全局比分",state.FreeScore.GlobalGames.Where(g=>ScoreGameVisibility.IsVisibleInBoMode(g.Key,IsBo3())).Select(g=>Card(DataGameLabel(g.Key),Row(DataFreeHalf(g.FirstHalf),DataFreeHalf(g.SecondHalf)))).ToArray()))
            :DataStandardTable(),Card("总体比分",Row(Tx(home.Name),Tx(state.HomeMajorText),Tx(state.HomeTotalMinorScore.ToString()),Tx(away.Name),Tx(state.AwayMajorText),Tx(state.AwayTotalMinorScore.ToString()))));
    }
    Node DataStats(Player player,bool hunter)
    {
        var d=player.Data;
        Node Input(string title,string value,Action<string> set)=>Styled("row","justify-content:space-between;flex-wrap:nowrap;",Tx(title),Field(value,s=>{set(s);frontChanged?.Invoke();},"width:86px;"));
        Node[] stats=hunter?
            [Input("剩余密码机",d.RemainingCipher,s=>d.RemainingCipher=s),Input("破坏板子",d.PalletsDestroyed,s=>d.PalletsDestroyed=s),Input("命中求生者",d.SurvivorHits,s=>d.SurvivorHits=s),Input("恐惧震慑",d.TerrorShocks,s=>d.TerrorShocks=s),Input("击倒",d.Knockdowns,s=>d.Knockdowns=s)]:
            [Input("破译进度 %",d.DecodingProgress,s=>d.DecodingProgress=s),Input("砸板命中",d.PalletStrikes,s=>d.PalletStrikes=s),Input("救人次数",d.Rescues,s=>d.Rescues=s),Input("治疗次数",d.Heals,s=>d.Heals=s),Input("牵制时间",d.ContainmentTime,s=>d.ContainmentTime=s)];
        return Styled("card","width:230px;max-width:100%;",Tx(player.Character?.Name??"未选择角色"),Box("column",stats));
    }
    Node GameDataPage()=>Box("column",Row(Tx("赛后数据","heading"),Btn("OCR 识别图片",()=>_ = DataRecognizeImage())),Tx("求生者","title"),Box("roster-grid",game.SurPlayerList.Select(p=>DataStats(p,false)).ToArray()),
        Tx("监管者","title"),Row(DataStats(game.HunPlayer,true)),
        Btn("清除所有数据",()=>Confirm("清除赛后数据","清除当前对局全部数据？",()=>{
            foreach(var p in game.SurPlayerList)p.Data=new PlayerData();game.HunPlayer.Data=new PlayerData();Refresh();
        })));
    bool dataOcrRunning;
    async Task DataRecognizeImage()
    {
        if(dataOcrRunning){Report("正在识别赛后数据，请稍候");return;}
        try
        {
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择赛后统计图片（PNG/BMP）",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
            dataOcrRunning=true;
            var sourceGame=game;
            Report("正在本地识别赛后数据…");
            var recognition=await RecognizePostGameSelectedAsync(path,CancellationToken.None);
            Root?.Host?.Dispatcher?.Post(()=>{
                if(!ReferenceEquals(game,sourceGame)){Report("当前对局已变化，未应用识别结果");return;}
                var assignedRows=new HashSet<int>();var assignedPlayers=new HashSet<Player>();
                ShowModal(()=>Box("column",Tx("识别结果 · 请核对后逐行应用","heading"),
                    Tx($"已识别 {recognition.Table.Rows.Count} 行 · {recognition.Provider}","subtitle"),
                    Tx("空白字段不会覆盖现有数据；确认对应选手和阵营后，点击将这一行写入。"),
                    Box("column",recognition.Table.Rows.Select(r=>(Node)Card(
                        $"第 {r.RowIndex+1} 行 · {r.PlayerName} {r.CharacterName}",
                        Tx(string.Join(" / ",r.Values.Select(x=>string.IsNullOrWhiteSpace(x)?"—":x))),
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
        finally{dataOcrRunning=false;}
    }
    Node DataTalentToggle(string label,string file,bool selected,Action change)
    {
        return new Div{Class=selected?"choice selected":"choice",Style="width:115px;flex-direction:column;gap:5px;",OnClick=_=>{change();Refresh();},
            Children=[Pic(Path.Combine(ResourceRoot,file.Replace('/',Path.DirectorySeparatorChar)),42,42),Tx(label),Tx(selected?"已选择 ✓":"未选择","subtitle")]};
    }
    Node DataTalents(Player p,bool hunter)
    {
        var t=p.Talent;
        Node Toggle(string file,bool value,Action action)=>new Div
        {
            Class=value?"choice selected":"choice",Style="width:50px;height:50px;padding:4px;justify-content:center;",
            OnClick=_=>{action();Refresh();},Children=[Pic(Path.Combine(ResourceRoot,"talent",hunter?"hun":"sur",dark.Value?"white":"black",file+".png"),40,40)]
        };
        Node top,left,right,bottom;
        if(hunter)
        {
            top=Toggle("ConfinedSpace",t.ConfinedSpace,()=>t.ConfinedSpace=!t.ConfinedSpace);
            left=Toggle("Insolence",t.Insolence,()=>t.Insolence=!t.Insolence);
            right=Toggle("TrumpCard",t.TrumpCard,()=>t.TrumpCard=!t.TrumpCard);
            bottom=Toggle("Detention",t.Detention,()=>t.Detention=!t.Detention);
        }
        else
        {
            top=Toggle("FlywheelEffect",t.FlywheelEffect,()=>t.FlywheelEffect=!t.FlywheelEffect);
            left=Toggle("KneeJerkReflex",t.KneeJerkReflex,()=>t.KneeJerkReflex=!t.KneeJerkReflex);
            right=Toggle("BorrowedTime",t.BorrowedTime,()=>t.BorrowedTime=!t.BorrowedTime);
            bottom=Toggle("TideTurner",t.TideTurner,()=>t.TideTurner=!t.TideTurner);
        }
        return Styled("column","width:180px;padding:10px;gap:5px;align-items:center;",
            Styled("choice","width:100%;",Tx(p.Character?.Name??"未选择角色")),
            top,Styled("row","gap:60px;flex-wrap:nowrap;",left,right),bottom);
    }
    static readonly (TraitType Type,string Label)[] DataTraits=[(TraitType.Teleport,"传送"),(TraitType.Listen,"聆听"),(TraitType.Peeper,"窥视者"),(TraitType.Blink,"闪现"),(TraitType.Abnormal,"失常"),(TraitType.Excitement,"兴奋"),(TraitType.Patroller,"巡视者"),(TraitType.Warp,"移形")];
    Node TalentPage()=>Box("column",Tx("天赋与辅助特质","heading"),Card("求生者天赋",Box("roster-grid",game.SurPlayerList.Select(p=>DataTalents(p,false)).ToArray())),
        Card("监管者天赋",DataTalents(game.HunPlayer,true)),Card("辅助特质",
            Row(Btn(traitVisible.Value?"显示辅助特质 ✓":"隐藏辅助特质",()=>{traitVisible.Value=!traitVisible.Value;Refresh();}),Btn("清除",()=>{game.HunPlayer.Trait=new Trait(null);Refresh();})),
            traitVisible.Value?Row(DataTraits.Select(t=>DataTalentToggle(t.Label,$"trait/{(dark.Value?"white":"black")}/{t.Type}.png",game.HunPlayer.Trait.TraitName==t.Type,()=>game.HunPlayer.Trait=new Trait(t.Type))).ToArray()):Box("column")));
}
