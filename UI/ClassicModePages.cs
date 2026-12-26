using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
using NeoBPSys.AwAUI.Frontend;
using F=AwA.FluentUI;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly List<Window> classicWindows=new();
    Window? classicModalOwner;
    bool ShouldRenderPrimaryModal=>classicModalOwner is null;
    void CaptureClassicModalOwner()=>classicModalOwner=classicWindows.LastOrDefault(w=>w.Host?.Window.IsActive==true);
    readonly State<bool> classicTalentExpanded=new(false),classicGameDataExpanded=new(false),classicScorePreview=new(false),classicBanExpanded=new(false),classicGlobalRecordExpanded=new(false);
    void CloseClassicWindows()
    {
        foreach(var window in classicWindows.ToArray())try{window.Close();}catch{}
        classicWindows.Clear();
    }
    void ClassicShow(string title,float width,float height,Func<Node> content)
    {
        var options=new WindowOptions {Title=title,Size=new Size(width,height),MinWidth=width==1280?1200:width==1000?800:Math.Min(680,width),MinHeight=width==1280?760:width==1000?600:Math.Min(420,height),Resizable=true,Decorations=WindowDecorations.ExtendClientArea,StartupLocation=WindowStartupLocation.CenterScreen};
        if(NeoApplication.CaptureTest){options.ShowInTaskbar=false;options.ShowActivated=false;options.CanActivate=false;options.Position=new Point(-7600,-5000);options.StartupLocation=WindowStartupLocation.Manual;}
        var window=new Window(options);
        classicWindows.Add(window);
        window.Closed+=_=>{OnPostGameClassicWindowClosed(window);classicWindows.Remove(window);if(ReferenceEquals(classicModalOwner,window)){classicModalOwner=null;CloseModal();modalContent=null;Refresh();}};
        window.Content=new ClassicNativeView(this,title,content);
        window.Show();
    }
    public void OpenClassicBackend()=>ClassicShow("经典后台管理",1280,760,()=>ClassicBackendCard(false));
    void OpenClassicPage(string title,Func<Node> content)=>ClassicShow(title,1000,760,content);
    Node ClassicBackendCard(bool isPrimary=false)
    {
        Node Expand(string title,State<bool> open,Func<Node> content)=>new F.Expander{
            Header=AppLocale.Text(title),Content=content(),IsExpanded=open.Value,IsExpandedChanged=v=>open.Value=v,Padding=10,Style="margin:10px 0 0 0;"};
        Node Column(params Node[] children)=>new F.ScrollViewer(DataStack(children)){VerticalScrollBarVisibility=F.ScrollBarVisibility.Auto,Style="min-height:0;max-height:100%;"};
        var management=DataCard(DataStack(Tx("管理入口","title"),new F.WrapPanel(
            Btn("前台管理",()=>OpenClassicPage("前台管理",FrontPage)),Btn("扩展",()=>OpenClassicPage("扩展",ExtensionsPage)),TourTarget(Btn("设置",()=>OpenClassicPage("设置",SettingsPage)),"ClassicSettingsPage"),Btn("SmartBP",()=>OpenClassicPage("SmartBP",SmartBpPage)),Btn("队员信息",()=>OpenClassicPage("队员信息",TeamPage)),
            TourTarget(Btn(isPrimary?"下次启动现代后台":"切换现代后台",()=>ClassicSwitchToModern(isPrimary)),"ClassicSwitchModern")){Spacing=8,Style="margin-top:10px;"}));
        var center=Column(ClassicBanCards(Camp.Hun),ClassicBanCards(Camp.Sur),ClassicPickCard());
        var left=Column(management,MapPage(),Expand("禁用数量控制",classicBanExpanded,ClassicBanCount));
        var right=Column(ClassicScoreControl(),Expand("天赋",classicTalentExpanded,()=>TalentPageCore(true)),Expand("赛后数据",classicGameDataExpanded,()=>GameDataPage(true)),Expand("全局禁用记录",classicGlobalRecordExpanded,ClassicGlobalRecord));
        return Styled("column","width:100%;height:100%;overflow:hidden;",
            GlobalStrip(),new F.Grid(F.Grid.At(left,0,0),F.Grid.At(center,0,1),F.Grid.At(right,0,2)){
                ColumnDefinitions="360,*,380",ColumnSpacing=10,Style="flex:1;min-height:0;margin:0 10px;"},
            classicScorePreview.Value?new F.Border(new F.ScrollViewer(DataStack(
                DataRow(Tx("比分预览表","title"),Btn("恢复默认排序",ResetScoreTableSort),Btn("关闭",()=>classicScorePreview.Value=false)),
                DataStandardTable()))){Class="card",Padding=16,CornerRadius=8,Style="position:absolute;right:10px;top:45px;bottom:10px;width:1100px;max-width:90%;z-index:8;"}:new F.Border());
    }
    Node ClassicBanCards(Camp camp)
    {
        var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
        var currentEnabled=camp==Camp.Sur?shared.CanCurrentSurBannedList:shared.CanCurrentHunBannedList;
        var team=camp==Camp.Sur?game.SurTeam:game.HunTeam;
        var global=camp==Camp.Sur?team.GlobalBannedSurList:team.GlobalBannedHunList;
        var globalEnabled=camp==Camp.Sur?shared.CanGlobalSurBannedList:shared.CanGlobalHunBannedList;
        string prefix="classic"+camp;
        return DataCard(DataStack(Tx("禁用"+CampLabel(camp),"title"),Tx("本局禁选"),new F.WrapPanel(current.Select((c,i)=>
            SelectorCard(prefix+"C"+i,camp,c,ch=>HasCharacter(global,ch)||current.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),
                (value,empty)=>BanCommit(camp,i,value,empty),i<currentEnabled.Count&&currentEnabled[i])).ToArray()){Spacing=8},
            Tx("全局禁选"),new F.WrapPanel(global.Select((c,i)=>
            SelectorCard(prefix+"G"+i,camp,c,ch=>global.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),
                (value,empty)=>{global[i]=value;Refresh();},i<globalEnabled.Count&&globalEnabled[i])).ToArray()){Spacing=8}));
    }
    Node ClassicBanCount()
    {
        Node Group(Camp camp)
        {
            var current=camp==Camp.Sur?shared.CanCurrentSurBannedList:shared.CanCurrentHunBannedList;
            var global=camp==Camp.Sur?shared.CanGlobalSurBannedList:shared.CanGlobalHunBannedList;
            Node Wrap(IList<bool> flags)=>new F.WrapPanel(flags.Select((enabled,i)=>(Node)new F.ToggleSwitch{
                IsOn=enabled,OnContent=(i+1).ToString(),OffContent=(i+1).ToString(),IsOnChanged=v=>{flags[i]=v;Refresh();}
            }).ToArray()){Spacing=8};
            return DataCard(DataStack(Tx("禁用"+CampLabel(camp)+"数量","title"),Tx("本局禁用"),Wrap(current),Tx("全局禁用"),Wrap(global)));
        }
        return DataStack(Group(Camp.Hun),Group(Camp.Sur));
    }
    Node ClassicPickCard()
    {
        bool Unavailable(Camp camp,int index,Character c)
        {
            if(allowReselect.Value)return false;
            var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
            var global=camp==Camp.Sur?game.SurTeam.GlobalBannedSurList:game.HunTeam.GlobalBannedHunList;
            return HasCharacter(current,c)||HasCharacter(global,c)||(camp==Camp.Sur&&game.SurPlayerList.Where((_,i)=>i!=index).Any(p=>p.Character?.ImageFileName==c.ImageFileName));
        }
        Node Player(Player model,int i)=>DataStack(RawText(model.Member.Name),
            SelectorCard("classicPickSur"+i,Camp.Sur,model.Character,c=>Unavailable(Camp.Sur,i,c),(value,empty)=>PickCommit(Camp.Sur,i,value,empty)),
            new F.StackPanel(Enumerable.Range(0,4).Where(j=>j!=i).Select(j=>Btn((j+1).ToString(),()=>_ = SwapPicks(i,j))).ToArray()){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=10});
        return DataCard(DataStack(DataRow(Tx("选择角色","title"),new F.CheckBox{Content="允许角色重选",IsChecked=allowReselect.Value,IsCheckedChanged=v=>allowReselect.Value=v==true}),
            Tx("求生者"),new F.WrapPanel(game.SurPlayerList.Select((p,i)=>Player(p,i)).ToArray()){Spacing=8},
            Tx("监管者"),DataStack(RawText(game.HunPlayer.Member.Name),
                SelectorCard("classicPickHun",Camp.Hun,game.HunPlayer.Character,c=>Unavailable(Camp.Hun,0,c),(value,empty)=>PickCommit(Camp.Hun,0,value,empty)))));
    }
    Node ClassicGlobalRecord()
    {
        Node Record(Team team)=>DataCard(DataStack(RawText(team.Name,"title"),Tx("求生者"),
            new F.WrapPanel(team.GlobalBannedSurRecordList.Select((c,i)=>SelectorCard("classic"+team.TeamType+"RS"+i,Camp.Sur,c,_=>false,(value,empty)=>{team.GlobalBannedSurRecordList[i]=value;Refresh();},true,true)).ToArray()){Spacing=8},
            Tx("监管者"),new F.WrapPanel(team.GlobalBannedHunRecordList.Select((c,i)=>SelectorCard("classic"+team.TeamType+"RH"+i,Camp.Hun,c,_=>false,(value,empty)=>{team.GlobalBannedHunRecordList[i]=value;Refresh();},true,true)).ToArray()){Spacing=8}));
        return DataStack(new F.CheckBox{Content="自动记录",IsChecked=recordGlobal.Value,IsCheckedChanged=v=>recordGlobal.Value=v==true},Record(home),Record(away));
    }
    Node ClassicScoreControl()
    {
        bool free=game.GameProgress==GameProgress.Free;
        Node Preset(GameResult result)
        {
            var text=AppLocale.Text(DataScoreResults.First(x=>x.Result==result).Label);
            if(free)return Btn(text,()=>DataSetScore(result));
            return new F.ToggleButton(text){IsChecked=game.MatchScore.GetHalf(game.GameProgress,IsBo3())?.Result==result,IsCheckedChanged=value=>{if(value==true)DataSetScore(result);}};
        }
        void Reset()=>Confirm("重置比分","清除当前赛制全部比分？",()=>{if(free)game.MatchScore.FreeScore.Reset();else foreach(var g in game.MatchScore.Games){DataResetHalf(g.FirstHalf);DataResetHalf(g.SecondHalf);}DataRefreshScore();});
        Node controls=free?new F.WrapPanel(Btn("结算大比分",DataSettleFree),Btn("清除当前小比分",DataClearScore),Btn("重置所有比分",Reset),
             Btn("编辑局内比分",OpenFreeInGameScoreEditor),Btn("编辑全局比分",OpenFreeGlobalScoreEditor)){Spacing=8}:
             new F.WrapPanel(Btn("重置所有比分",Reset),Btn("清除当前半场比分",DataClearScore),Btn("比分预览表",()=>classicScorePreview.Value=true)){Spacing=8};
        return DataCard(DataStack(DataRow(Tx("比分控制","title"),free?Tx("自由对局模式","subtitle"):new F.Border()),
            DataRow(new F.StackPanel(Preset(GameResult.Escape4),Preset(GameResult.Escape3)){Spacing=8},
                new F.StackPanel(Preset(GameResult.Tie)){Style="margin:28px 4px 0 0;"},
                new F.StackPanel(Preset(GameResult.Out4),Preset(GameResult.Out3)){Spacing=8}),controls,
            RawText(home.Name+$" W:{game.MatchScore.HomeMajorWin} D:{game.MatchScore.HomeMajorTie} {AppLocale.Text("小比分")}:{game.MatchScore.HomeCurrentMinorScoreText} {AppLocale.Text("总小比分")}:{game.MatchScore.HomeTotalMinorScore}"),
            RawText(away.Name+$" W:{game.MatchScore.AwayMajorWin} D:{game.MatchScore.AwayMajorTie} {AppLocale.Text("小比分")}:{game.MatchScore.AwayCurrentMinorScoreText} {AppLocale.Text("总小比分")}:{game.MatchScore.AwayTotalMinorScore}")));
    }
    sealed class ClassicNativeView(MainView owner,string title,Func<Node> render):Component
    {
        protected override string? GlobalStyleSheet=>owner.GlobalStyleSheet;
        protected override void OnMount(){if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);}
        protected override Node Build()
        {
            _=owner.revision.Value;var open=owner.modalOpen.Value;
            return Styled(owner.dark.Value?"app app-dark":"app","width:100%;height:100%;overflow:hidden;",
                new F.FluentTitleBar{Height=35,Title=AppLocale.Text(title),IsPaneToggleVisible=false,ShowCaptionButtons=true,IconSource=ImageSource.FromFile(Path.Combine(AssetRoot,"icon.png"))},
                Styled("column","flex:1;min-height:0;overflow:hidden;padding:8px;",render()),
                ReferenceEquals(owner.classicModalOwner,HostWindow)&&owner.nativePromptDialog is {} np?NativePromptDialogs.Build(np,open,value=>{if(!value)owner.OnPostGameModalClosed();owner.modalOpen.Value=value;},()=>{owner.CloseModal();if(ReferenceEquals(owner.nativePromptDialog,np)){owner.nativePromptDialog=null;owner.classicModalOwner=null;owner.modalContent=null;owner.revision.Value++;}},()=>Root)
                :ReferenceEquals(owner.classicModalOwner,HostWindow)&&owner.modalContent is {} modal?new F.ContentDialog{IsOpen=open,IsOpenChanged=value=>{if(!value)owner.OnPostGameModalClosed();owner.modalOpen.Value=value;},Closed=_=>{if(!owner.modalOpen.Peek()&&ReferenceEquals(owner.classicModalOwner,HostWindow)){owner.classicModalOwner=null;owner.modalContent=null;owner.Refresh();}},Content=modal(),IsLightDismissEnabled=false,Width=600}:new F.Border());
        }
    }
    void OpenFreeInGameScoreEditor()
    {
        if(game.GameProgress!=GameProgress.Free){Report("仅自由对局可以编辑自由比分");return;}
        freeInGameTeam.Value=-1;ClassicShow("编辑局内比分",1120,540,FreeInGameEditorContent);
    }
    void OpenFreeGlobalScoreEditor()
    {
        if(game.GameProgress!=GameProgress.Free){Report("仅自由对局可以编辑自由比分");return;}
        freeGlobalGame.Value=-1;freeGlobalTotal.Value=-1;ClassicShow("编辑全局比分",1260,680,FreeGlobalEditorContent);
    }
    readonly State<int> freeInGameTeam=new(-1),freeInGameField=new(0);
    readonly State<int> freeGlobalGame=new(-1),freeGlobalHalf=new(0),freeGlobalTotal=new(-1);
    static string ControlPath(FrontedControl control)
        =>control.Raw.Get("TextBinding").Items("Sources").Select(s=>s.Str("Path")).FirstOrDefault(p=>!string.IsNullOrWhiteSpace(p))??control.Raw.Str("BindingPath")??"";
    static Node ScoreHit(FrontedViewport view,double x,double y,double width,double height,bool selected,string label,Action click)
        =>F.Canvas.SetPosition(new F.Button{AriaLabel=AppLocale.Text(label),IsSubtle=true,OnClick=_=>click(),
            Style=FormattableString.Invariant($"width:{Math.Max(18,width*view.ScaleX)}px;height:{Math.Max(18,height*view.ScaleY)}px;min-width:0;min-height:0;background-color:transparent;padding:0;border:1px solid {(selected?"#0078d4":"transparent")};")},
            view.X(x),view.Y(y));
    Node ClassicPreview(string key,float targetWidth,float targetHeight,Func<FrontedLayout,FrontedViewport,IEnumerable<Node>>? hit=null)
    {
        try
        {
            var package=string.IsNullOrWhiteSpace(packageDir.Value)?null:FrontedPackage.LoadDirectory(packageDir.Value);
            var layout=LoadEditedLayout(key,package);
            double scale=Math.Min(targetWidth/layout.CanvasWidth,targetHeight/layout.CanvasHeight);
            float w=(float)(layout.CanvasWidth*scale),h=(float)(layout.CanvasHeight*scale);
            var view=FrontedViewport.Fit(layout,w,h);
            var layers=new List<Node>{new FrontedCanvas{Layout=layout,Resources=package?.CreateResourceResolver(ResourceRoot)??new FrontedResourceResolver(ResourceRoot),Bindings=Bindings,TrackWindowSize=false,InitialWidth=w,InitialHeight=h}};
            if(hit is not null) layers.Add(new F.Canvas(hit(layout,view).ToArray()){Width=w,Height=h,Style="position:absolute;left:0;top:0;"});
            return new F.Border(new F.Border(new Div{Style=$"position:relative;width:{w.ToString(System.Globalization.CultureInfo.InvariantCulture)}px;height:{h.ToString(System.Globalization.CultureInfo.InvariantCulture)}px;",Children=[..layers]}){Style="margin:auto;"})
            {Class="card",Padding=10,CornerRadius=8,Style="flex:1;align-items:center;justify-content:center;margin:0 8px 0 0;"};
        }
        catch(Exception ex){return DataCard(DataStack(Tx("前台预览","title"),Tx(ex.Message)));}
    }
    Node FreeInGameEditorContent()
    {
        if(game.GameProgress!=GameProgress.Free)return DataCard(Tx("当前对局已切换；请返回自由对局。"));
        var s=game.MatchScore.FreeScore;
        var sur=game.SurTeam.TeamType==TeamType.HomeTeam?s.Home:s.Away;
        var hun=ReferenceEquals(sur,s.Home)?s.Away:s.Home;
        var selected=freeInGameTeam.Value==0?sur:hun;
        IEnumerable<Node> Hits(FrontedLayout layout,FrontedViewport view,int team)
        {
            foreach(var c in layout.Controls.Where(c=>c.Visible&&c.Type=="Text"))
            {
                string path=ControlPath(c);
                int field=path.EndsWith("TotalMinorScore",StringComparison.Ordinal)?1:path.EndsWith("MinorScoreText",StringComparison.Ordinal)?0:path.EndsWith("MajorText",StringComparison.Ordinal)?2:-1;
                if(field<0)continue;
                yield return ScoreHit(view,c.X,c.Y,c.Width??130,c.Height??42,freeInGameTeam.Value==team&&freeInGameField.Value==field,
                    field==0?"局内小比分":field==1?"总小比分":"大比分",()=>{freeInGameTeam.Value=team;freeInGameField.Value=field;});
            }
        }
        var previews=new F.Grid(
            F.Grid.At(ClassicPreview("ScoreSurWindow",514,280,(layout,view)=>Hits(layout,view,0)),0,0),
            F.Grid.At(ClassicPreview("ScoreHunWindow",514,280,(layout,view)=>Hits(layout,view,1)),0,1)){
            ColumnDefinitions="*,*",ColumnSpacing=8,Style="flex:1;min-height:0;margin:8px 16px 0;"};
        var editor=freeInGameTeam.Value<0?DataCard(Tx("请选择要编辑的比分","title")):
            DataCard(DataStack(Tx(freeInGameTeam.Value==0?"编辑求生者比分":"编辑监管者比分","title"),
                freeInGameField.Value switch{
                    0=>DataNumber("局内小比分",selected.CurrentMinorScore,n=>selected.CurrentMinorScore=n),
                    1=>DataNumber("总小比分",selected.TotalMinorScore,n=>selected.TotalMinorScore=n),
                    _=>DataRow(DataNumber("胜场",selected.MajorWin,n=>selected.MajorWin=n),DataNumber("平局",selected.MajorTie,n=>selected.MajorTie=n))
                }));
        return new F.StackPanel(previews,new F.Border(editor){Margin=16}){Style="height:100%;min-height:0;"};
    }
    Node FreeGlobalEditorContent()
    {
        if(game.GameProgress!=GameProgress.Free)return DataCard(Tx("当前对局已切换；请返回自由对局。"));
        var free=game.MatchScore.FreeScore;
        var games=free.GlobalGames.Where(g=>ScoreGameVisibility.IsVisibleInBoMode(g.Key,IsBo3())).ToArray();
        if(games.Length==0)return Tx("没有比分场次");
        int index=Math.Clamp(freeGlobalGame.Value,0,games.Length-1);
        var selected=freeGlobalHalf.Value==0?games[index].FirstHalf:games[index].SecondHalf;
        void SelectHalf(int i,int h)
        {
            freeGlobalGame.Value=i;freeGlobalHalf.Value=h;freeGlobalTotal.Value=-1;
            var half=h==0?games[i].FirstHalf:games[i].SecondHalf;
            if(!half.IsInitialized){half.HomeCamp=home.Camp??Camp.Sur;half.AwayCamp=away.Camp??Camp.Hun;half.IsInitialized=true;DataRefreshScore();}
        }
        IEnumerable<Node> Hits(FrontedLayout layout,FrontedViewport view)
        {
            foreach(var c in layout.Controls.Where(c=>c.Visible))
            {
                if(c.Type=="GlobalScoreRow")
                {
                    foreach(var cell in c.Raw.Items("Cells"))
                    {
                        if(cell.Str("Visibility") is "Collapsed" or "Hidden")continue;
                        var kind=cell.Str("GameKind")=="Overtime"?ScoreGameKind.Overtime:ScoreGameKind.Normal;
                        int i=Array.FindIndex(games,g=>g.Key.GameNumber==(int)cell.Num("GameNumber")&&g.Key.GameKind==kind);
                        if(i<0)continue;
                        int h=cell.Str("HalfKind")=="SecondHalf"?1:0;
                        yield return ScoreHit(view,c.X+cell.Num("X"),c.Y+cell.Num("Y"),cell.Num("Width",75),cell.Num("Height",32),
                            freeGlobalTotal.Value<0&&freeGlobalGame.Value==i&&freeGlobalHalf.Value==h,
                            DataGameLabel(games[i].Key)+(h==0?" 上半场":" 下半场"),()=>SelectHalf(i,h));
                    }
                }
                else if(c.Type=="Text")
                {
                    string path=ControlPath(c);
                    int total=path.EndsWith("HomeTotalMinorScore",StringComparison.Ordinal)?0:path.EndsWith("AwayTotalMinorScore",StringComparison.Ordinal)?1:-1;
                    if(total>=0)yield return ScoreHit(view,c.X,c.Y,c.Width??86,c.Height??48,freeGlobalTotal.Value==total,total==0?"主队总小比分":"客队总小比分",()=>{freeGlobalTotal.Value=total;freeGlobalGame.Value=-1;});
                }
            }
        }
        void ApplyPreset(int sur,int hun)
        {if(!selected.IsCompleted)return;selected.HomeMinorScore=selected.HomeCamp==Camp.Sur?sur:hun;selected.AwayMinorScore=selected.HomeCamp==Camp.Sur?hun:sur;DataRefreshScore();}
        F.ToggleButton Radio(string label,bool value,Action select)=>new(AppLocale.Text(label)){Style="min-width:94px;height:36px;margin:4px;",IsChecked=value,IsCheckedChanged=v=>{if(v==true)select();}};
        Node Edit()
        {
            if(freeGlobalTotal.Value>=0){var t=freeGlobalTotal.Value==0?free.Home:free.Away;return DataCard(DataStack(Tx("总小比分","title"),DataNumber(freeGlobalTotal.Value==0?"主队":"客队",t.TotalMinorScore,n=>t.TotalMinorScore=n)));}
            if(freeGlobalGame.Value<0)return DataCard(Tx("请选择要编辑的全局比分半场","title"));
            return DataCard(DataStack(DataRow(Tx(DataGameLabel(games[index].Key)+(freeGlobalHalf.Value==0?" 上半场":" 下半场"),"title"),
                new F.CheckBox{Content=AppLocale.Text("当前半场已完成"),IsChecked=selected.IsCompleted,IsCheckedChanged=v=>{selected.IsCompleted=v==true;selected.IsInitialized=true;DataRefreshScore();},Style="margin-left:20px;"}),
                new F.Border(DataStack(
                    DataRow(Radio("主队是求生者",selected.HomeCamp==Camp.Sur,()=>{selected.HomeCamp=Camp.Sur;selected.AwayCamp=Camp.Hun;DataRefreshScore();}),
                            Radio("客队是求生者",selected.HomeCamp==Camp.Hun,()=>{selected.HomeCamp=Camp.Hun;selected.AwayCamp=Camp.Sur;DataRefreshScore();})),
                    new F.WrapPanel(DataScoreResults.Select(r=>(Node)Radio(r.Label,selected.HomeMinorScore==(selected.HomeCamp==Camp.Sur?r.Sur:r.Hun)&&selected.AwayMinorScore==(selected.HomeCamp==Camp.Sur?r.Hun:r.Sur),()=>ApplyPreset(r.Sur,r.Hun))).ToArray()),
                    DataRow(DataNumber("主队小比分",selected.HomeMinorScore,n=>selected.HomeMinorScore=n),DataNumber("客队小比分",selected.AwayMinorScore,n=>selected.AwayMinorScore=n)),
                    DataRow(Tx("主队图标"),Radio("求生者",selected.HomeCamp==Camp.Sur,()=>{selected.HomeCamp=Camp.Sur;DataRefreshScore();}),Radio("监管者",selected.HomeCamp==Camp.Hun,()=>{selected.HomeCamp=Camp.Hun;DataRefreshScore();}),
                            Tx("客队图标"),Radio("求生者",selected.AwayCamp==Camp.Sur,()=>{selected.AwayCamp=Camp.Sur;DataRefreshScore();}),Radio("监管者",selected.AwayCamp==Camp.Hun,()=>{selected.AwayCamp=Camp.Hun;DataRefreshScore();})))){Style=selected.IsCompleted?"":"display:none;"}));
        }
        return new F.StackPanel(new F.Border(ClassicPreview("ScoreGlobalWindow",1170,320,Hits)){Style="flex:1;min-height:0;margin:8px 16px 0;"},
            new F.Border(Edit()){Margin=16}){Style="height:100%;min-height:0;"};
    }
}

