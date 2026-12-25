using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using System.Text.Json;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly Dictionary<string,Window> frontWindows=new();
    readonly State<string> selectedLayout=new("");
    readonly State<string> packageDir=new("");
    readonly State<bool> pageAnimations=new(true);
    readonly State<string> customSaveDir=new("");
    readonly State<bool> skipNextConfirm=new(false);
    Settings settings=new();
    FrontBindings? bindings;
    static readonly (string Key,string Title)[] WindowTypes=[
        ("BpWindow","BP 主窗口"),("CutSceneWindow","过场窗口"),("ScoreSurWindow","求生者游戏内比分窗口"),("ScoreHunWindow","监管者游戏内比分窗口"),
        ("ScoreGlobalWindow","全局比分窗口"),("GameDataWindow","赛后数据窗口"),("BpOverviewWindow","BP 总览窗口"),("MapV2Window","地图 BP v2 窗口")];
    string? activeWindowsPath;
    (string Key,string Title)[]? cachedActiveWindows;
    (string Key,string Title)[] ActiveWindows(){
        var root=packageDir.Value;
        if(string.IsNullOrWhiteSpace(root))return WindowTypes;
        if(activeWindowsPath==root&&cachedActiveWindows is {} cached)return cached;
        try{
            var package=FrontedPackage.LoadDirectory(root);
            var windows=WindowTypes.Concat(package.Windows.Where(w=>!WindowTypes.Any(t=>t.Key==w.Window))
                .Select(w=>(w.Window,LoadEditedLayout(w.Window,package).DisplayName()))).ToArray();
            activeWindowsPath=root;cachedActiveWindows=windows;return windows;
        }catch{return WindowTypes;}
    }
    string LayoutFile(string key)=>Path.Combine(ResourceRoot,"FrontedLayouts",key+".json");
    FrontBindings Bindings=>bindings??=new(this);
    readonly State<int> frontManageTab=new(0);
    AwA.FluentUI.NavigationViewItem[]? frontTabs;
    AwA.FluentUI.Frame? frontTabFrame;
    FrontTabContent[]? frontTabPages;
    Node FrontPage(){
        frontTabs??=[new("前台窗口","\uE8A7"){Tag=0},new("布局包","\uEA37"){Tag=1},new("Web 推流","\uE774"){Tag=2}];
        string[] labels=["前台窗口","布局包","Web 推流"];for(int i=0;i<labels.Length;i++)frontTabs[i].Content=AppLocale.Text(labels[i]);
        frontTabPages??=[new(this,0),new(this,1),new(this,2)];
        frontTabFrame??=new AwA.FluentUI.Frame(frontTabPages[Math.Clamp(frontManageTab.Value,0,2)]){IsNavigationStackEnabled=false};
        return Box("front-tab-host",TourTarget(new AwA.FluentUI.NavigationView{
            MenuItems=extensionWebRenderer.Value?frontTabs:frontTabs.Take(2).ToArray(),PaneDisplayMode=AwA.FluentUI.NavigationViewPaneDisplayMode.Top,IsPaneOpen=false,
            IsPaneToggleButtonVisible=false,IsBackButtonVisible=false,IsSettingsVisible=false,
            SelectedItem=frontTabs[Math.Clamp(frontManageTab.Value,0,2)],SelectionChanged=item=>{if(item.Tag is int target)GoFrontTab(target);},
            Content=frontTabFrame,Style="width:100%;flex:1;min-height:0;min-width:0;"
        },"FrontManageTabs"));
    }
    void GoFrontTab(int target,bool animate=true){
        if(target<0||target>2||(target==2&&!extensionWebRenderer.Peek())||target==frontManageTab.Peek())return;
        var old=frontManageTab.Peek();
        if(frontTabFrame is {} frame&&frontTabPages is {} pages)
            frame.Navigate(pages[target],animate&&pageAnimations.Peek()&&!tourSpotlightOpen.Peek()?target>old?AwA.FluentUI.NavigationTransition.SlideLeft:AwA.FluentUI.NavigationTransition.SlideRight:AwA.FluentUI.NavigationTransition.Suppress);
        frontManageTab.Value=target;
    }
    sealed class FrontTabContent(MainView owner,int index):Component{
        protected override Node Build(){
            _=owner.revision.Value;_=owner.dark.Value;_=owner.locale.Value;
            Node content=index switch{
             1=>Box("column",TourTarget(owner.InstalledFrontedPackagesCard(),"LayoutPackageList"),TourTarget(Box("column",owner.CustomFrontedWindowsCard(),owner.FrontedResourceManagerCard()),"ActiveLayoutPackagePanel"),owner.ArchivedFrontedPackagesCard()),
             2=>owner.WebStreamingCard(),
             _=>owner.BuildFrontWindowGroups()};
            return Styled("front-tab-panel","padding:10px;",content);
        }
    }
    Node BuildFrontWindowGroups(){
        var active=ActiveWindows();
        var toolbar=Styled("card front-all","padding:10px;gap:10px;",Tx("所有前台窗口","title"),
            Styled("row","gap:10px;",
                TourTarget(FrontAction("打开 v3 前台设计器",AwA.FluentUI.Symbol.Edit,()=>OpenLayoutEditor(active.FirstOrDefault().Key??"BpWindow")),"OpenFrontedDesignerButton"),
                TourTarget(FrontAction("全部启动",AwA.FluentUI.Symbol.View,()=>{foreach(var item in active)OpenFront(item.Key);}),"OpenAllFrontedWindowsButton"),
                TourTarget(FrontAction("全部关闭",AwA.FluentUI.Symbol.HideBcc,()=>{foreach(var key in frontWindows.Keys.ToArray())CloseFront(key);}),"CloseAllFrontedWindowsButton"),
                TourTarget(FrontAction("停止所有循环动画",AwA.FluentUI.Symbol.Cancel,()=>{FrontedBehaviorRuntime.StopAllLoops();_ = WebStopAllLoopsAsync();}),"StopAllLoopAnimationsButton")),
            Tx("请使用独立前台编辑器调整布局；布局包可在 Layout Packages 中导入、导出和切换。"));
        var builtin=active.Where(w=>WindowTypes.Any(t=>t.Key==w.Key)).Select((item,i)=>FrontWindowCard(item,i==0,false)).ToArray();
        var custom=active.Where(w=>!WindowTypes.Any(t=>t.Key==w.Key)).Select(item=>FrontWindowCard(item,false,true)).ToArray();
        var groups=new List<Node>{Tx("内置布局方案","front-group-title"),Styled("wrap","gap:10px;",builtin)};
        if(custom.Length>0||!string.IsNullOrWhiteSpace(packageDir.Value)){
            groups.Add(Tx("当前布局包","front-group-title"));
            groups.Add(Styled("wrap","gap:10px;",custom.Concat(new Node[]{Styled("card front-win-card","width:134px;justify-content:center;",FrontAction("创建自定义窗口",AwA.FluentUI.Symbol.Add,CreateCustomFrontedWindow))}).ToArray()));
        }
        return Box("column",toolbar,TourTarget(Box("column",groups.ToArray()),"ManageableWindowGroupsPanel"));
    }
    AwA.FluentUI.Button FrontAction(string label,AwA.FluentUI.Symbol icon,Action click)=>new(){
       Children=[new AwA.FluentUI.SymbolIcon(icon){Size=15},Tx(label)],OnClick=_=>click(),
       Style="height:50px;gap:8px;padding:0 12px;"
    };
    Node FrontWindowCard((string Key,string Title) item,bool first,bool custom){
        var width=item.Key is "ScoreSurWindow" or "ScoreHunWindow"?200:item.Key=="MapV2Window"?154:134;
        var start=Btn("启动",()=>OpenFront(item.Key));start.Style="width:52px;height:31px;";
        var close=Btn("关闭",()=>CloseFront(item.Key));close.Style="width:52px;height:31px;";
        // Original built-in cards show the version, not an extra open-state label.
        var title=custom?RawText(item.Title,"title"):Tx(item.Title,"title");
        var card=Styled("card front-win-card",$"width:{width}px;min-height:110px;padding:10px;gap:6px;flex-shrink:0;",
            title,Tx("v3 窗口","front-window-kind"),
            Styled("row","margin-top:4px;gap:10px;justify-content:center;flex-wrap:nowrap;",start,close));
        if(custom)card.Children.Add(Styled("row","gap:10px;justify-content:center;",Btn("编辑",()=>OpenLayoutEditor(item.Key))));

        if(first)card.Id="FirstManageableWindowCard";
        return card;
    }
    void TrackFrontWindow(string key,Window window){
      frontWindows[key]=window;window.Closed+=_=>{if(frontWindows.TryGetValue(key,out var current)&&ReferenceEquals(current,window)){frontWindows.Remove(key);Refresh();}};
    }
    void OpenFront(string key){try{
      if(frontWindows.TryGetValue(key,out var existing)){FrontedWindowHost.Show(existing);ReplayFrontState(existing);Refresh();return;}
      var dir=packageDir.Value;FrontedPackage? active=string.IsNullOrWhiteSpace(dir)?null:FrontedPackage.LoadDirectory(dir);var effective=EffectivePackageForKey(key,active);
      var resources=effective is null?new FrontedResourceResolver(ResourceRoot):effective.CreateResourceResolver(ResourceRoot);
      var window=FrontedWindowHost.Open(LoadEditedLayout(key,effective),resources,Bindings,behaviorPath:EditedBehaviorPath(key,effective),visibilityChanged:Refresh);
      TrackFrontWindow(key,window);ReplayFrontState(window);Refresh();
    }catch(Exception ex){Report("前台窗口打开失败："+ex.Message);}}
    void RefreshSavedFrontLayout(string key){
      if(!frontWindows.TryGetValue(key,out var window))return;
      try{
       var dir=packageDir.Value;FrontedPackage? active=string.IsNullOrWhiteSpace(dir)?null:FrontedPackage.LoadDirectory(dir);var effective=EffectivePackageForKey(key,active);
       var resources=effective is null?new FrontedResourceResolver(ResourceRoot):effective.CreateResourceResolver(ResourceRoot);var layout=LoadEditedLayout(key,effective);var behavior=EditedBehaviorPath(key,effective);bool shown=FrontedWindowHost.IsShowing(window);
       if(FrontedWindowHost.Reload(window,layout,resources,behavior)){if(shown)ReplayFrontState(window);return;}
       var position=FrontedWindowHost.PositionForReload(window,layout);
       // Native transparent swapchain mode is immutable; create replacement lazily, preserving position/visibility.
       var replacement=FrontedWindowHost.Open(layout,resources,Bindings,behaviorPath:behavior,positionOverride:position,visibilityChanged:Refresh,initiallyVisible:false);
       FrontedWindowHost.Close(window);TrackFrontWindow(key,replacement);if(shown){FrontedWindowHost.Show(replacement);ReplayFrontState(replacement);}
      }catch(Exception ex){Report("布局已保存，前台刷新失败："+ex.Message);}
    }
    static FrontedPackage? EffectivePackageForKey(string key,FrontedPackage? active){
      if(active is null||active.Windows.Any(w=>w.Window.Equals(key,StringComparison.Ordinal)))return active;
      if(WindowTypes.Any(w=>w.Key==key))return null;
      throw new KeyNotFoundException("当前布局包没有此自定义窗口："+key);
    }
    void ReplayFrontState(Window window){
      var snapshot=guidance.GetRuntimeSnapshot();if(snapshot.IsStarted)FrontedWindowHost.Dispatch(window,"Guidance.StepChanged",new Dictionary<string,object?>{["Action"]=snapshot.CurrentAction?.ToString(),["Indexes"]=snapshot.CurrentIndexes.ToArray(),["PreviousAction"]=null,["PreviousIndexes"]=Array.Empty<int>()},"AwAUI");
      foreach(var pair in game.MapV2Dictionary)FrontedWindowHost.Dispatch(window,"MapV2.PickingBorderStateChanged",new Dictionary<string,object?>{["MapKey"]=pair.Key,["IsPickingBorderVisible"]=pair.Value.IsBreathing&&!pair.Value.IsVisuallyBanned},"AwAUI");
    }
    void CloseFront(string key){if(frontWindows.TryGetValue(key,out var w)){try{FrontedWindowHost.Hide(w);}catch(Exception ex){Report(ex.Message);}}Refresh();}
    void DestroyFront(string key){if(frontWindows.Remove(key,out var w)){try{FrontedWindowHost.Close(w);}catch(Exception ex){Report(ex.Message);}}Refresh();}
    async Task ImportFrontPackage(){
       try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入 .bpui 布局包",AllowMultiple=false});if(!result.IsOk||result.Value?.FirstOrDefault() is not {} file)return;
       var dir=Path.Combine(AppConstants.AppDataPath,"FrontedPackages",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
       var archive=Path.Combine(dir,"source.bpui");await using(var input=await file.OpenReadAsync()){await using var output=new FileStream(archive,FileMode.CreateNew);await CopyBpuiArchiveBoundedAsync(input,output);}
       var extracted=Path.Combine(dir,"layout");await ExtractBpuiPackageAsync(archive,extracted);
       Root?.Host?.Dispatcher?.Post(()=>{ActivateInstalledPackage(extracted);Report("已导入布局包。重新打开前台窗口可应用。");});}catch(Exception ex){Report("导入失败："+ex.Message);OpenValidationDetails(new[]{new ValidationDetailsItem("错误","BPUI_IMPORT","","",ex.Message)});}
    }
    void OpenLayoutEditor(string key)=>OpenNativeLayoutEditor(key);
    static Node Setting(string label,Node control,string? description=null)=>new AwA.FluentUI.SettingsCard{Header=AppLocale.Text(label),Description=description,Content=control,IsActionIconVisible=false};
    Node Switch(bool value,Action<bool> set)=>new AwA.FluentUI.ToggleSwitch{IsOn=value,IsOnChanged=v=>{set(v);Refresh();},OnContent="",OffContent=""};
    Node SettingsPage()=>Box("column",Tx("设置","heading"),
      Setting("语言",new AwA.FluentUI.ComboBox("系统默认","简体中文","English","日本語"){Style="width:215px;",SelectedIndex=settings.Language==LanguageKey.System?0:locale.Value=="en-US"?2:locale.Value=="ja-JP"?3:1,SelectedIndexChanged=i=>{if(i>=0&&i<4)ChangeLanguage(new[]{"system","zh-CN","en-US","ja-JP"}[i]);}}),
      new AwA.FluentUI.Expander{Header="关于",DefaultIsExpanded=true,Content=Box("column",Row(Pic(Path.Combine(AssetRoot,"icon.png"),48,48),Tx("Neo BP System · AwAUI","title")),Tx("原作者：零风PLFJY · GPL-3.0"),Tx("Powered by .NET 10 Native AOT & AwA.FluentUI"),
        Setting("项目仓库",new AwA.FluentUI.HyperlinkButton("PLFJY/neo-bpsys-wpf","https://github.com/PLFJY/neo-bpsys-wpf/"){OnNavigate=uri=>_ = Platform.Launcher.LaunchUriAsync(uri)}),
        Setting("版本更新",Btn("检查迁移版更新",OpenMigrationUpdateCheck),"迁移版尚未发布独立更新源，不会把 WPF 安装包当 AwAUI 更新安装。"),
        Setting("检查预发行版本",Switch(settings.IsFindPreRelease,value=>{settings.IsFindPreRelease=value;PersistSettings();Refresh();})))},
      Tx("常规","heading"),
      Setting("浅色 / 深色",new AwA.FluentUI.ComboBox("浅色","深色"){Style="width:160px;",SelectedIndex=dark.Value?1:0,SelectedIndexChanged=i=>{dark.Value=i==1;ApplyTheme();}}),
      Setting("页面切换动画",Switch(pageAnimations.Value,value=>{pageAnimations.Value=value;PersistSettings();})),
      Setting("经典模式",ClassicModeStartupSettingsControl(),"切换后下次启动生效；当前比赛不会强制中断"),
      Setting("记录全局禁用",Switch(recordGlobal.Value,val=>{recordGlobal.Value=val;PersistSettings();})),
      Setting("允许角色重选",Switch(allowReselect.Value,val=>{allowReselect.Value=val;PersistSettings();})),
      Setting("下一局免确认",Switch(skipNextConfirm.Value,val=>{skipNextConfirm.Value=val;PersistSettings();})),
      Tx("数据及诊断","heading"),
      Setting("存档目录",Row(Tx(customSaveDir.Value,"subtitle"),Btn("浏览",()=>_ = ChooseSaveDirectory()))),
      Setting("保存时不再询问目录",Switch(settings.IsGameStateSaveDirectoryPromptSuppressed,value=>{settings.IsGameStateSaveDirectoryPromptSuppressed=value;PersistSettings();})),
      FileAssociationCard(),Setting("配置目录",Btn("打开配置文件位置",()=>_ = OpenOwnDirectory(AppConstants.AppDataPath))),
      Setting("对局输出目录",Btn("打开对局输出位置",()=>_ = OpenOwnDirectory(string.IsNullOrWhiteSpace(customSaveDir.Value)?AppConstants.AppOutputPath:customSaveDir.Value))),
      Setting("日志目录",Btn("打开日志位置",()=>_ = OpenOwnDirectory(AppConstants.LogPath))),
      Setting("日志级别",new AwA.FluentUI.ComboBox(Enum.GetNames<AppLogLevel>()){Style="width:160px;",SelectedIndex=Array.IndexOf(Enum.GetValues<AppLogLevel>(),settings.LogLevel),SelectedIndexChanged=i=>{if(i>=0&&i<Enum.GetValues<AppLogLevel>().Length){settings.LogLevel=Enum.GetValues<AppLogLevel>()[i];PersistSettings();Refresh();}}}),
      Setting("内存回收",Btn("手动回收",()=>{GC.Collect();GC.WaitForPendingFinalizers();Report("已执行内存回收。");})),
      Setting("产品导览及文档",Row(Btn("产品教程",ShowTour),Btn("查看原版文档",()=>_ = Platform.Launcher.LaunchUriAsync(new Uri("https://docs.bpsys.plfjy.top/"))))));
    async Task OpenOwnDirectory(string dir){try{Directory.CreateDirectory(dir);await Platform.Launcher.LaunchUriAsync(new Uri(Path.GetFullPath(dir)+Path.DirectorySeparatorChar));}catch(Exception ex){Report(ex.Message);}}
    void ChangeLanguage(string value){try{settings.Language=value switch{"zh-CN"=>LanguageKey.zh_Hans,"en-US"=>LanguageKey.en_US,"ja-JP"=>LanguageKey.ja_JP,_=>LanguageKey.System};locale.Value=PortableLanguagePolicy.DisplayLanguage(settings.CultureInfo);AppLocale.Load(ResolveFolder("Locales"),locale.Value);var file=Path.Combine(ResourceRoot,"data",value=="zh-CN"?"CharacterList.json":$"CharacterList-{value}.json");ReloadCharacters();characterTransitions.SynchronizeImmediately();frontChanged?.Invoke();PersistSettings();Refresh();}catch(Exception ex){Report(ex.Message);}}
    async Task ChooseSaveDirectory(){try{var r=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="保存目录"});if(r.IsOk&&r.Value is {} folder){customSaveDir.Value=folder.Path??"";settings.IsGameStateSaveDirectoryPromptSuppressed=false;PersistSettings();}}catch(Exception ex){Report(ex.Message);}}
    void PersistFrontPackage(){if(NeoApplication.CaptureTest)return;Directory.CreateDirectory(AppConstants.AppDataPath);WriteOwnSettingsAtomic(Path.Combine(AppConstants.AppDataPath,"ActiveFrontPackage.txt"),packageDir.Value);}
    static void WriteOwnSettingsAtomic(string path,string value){string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,value);File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
    void RestoreFrontPackage(){if(NeoApplication.CaptureTest)return;try{var file=Path.Combine(AppConstants.AppDataPath,"ActiveFrontPackage.txt");if(!File.Exists(file))return;var value=File.ReadAllText(file);if(Directory.Exists(value)&&Path.GetFullPath(value).StartsWith(Path.Combine(AppConstants.AppDataPath,"FrontedPackages")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)){_ = FrontedPackage.LoadDirectory(value);packageDir.Value=value;}}catch(Exception ex){Report(ex.Message);}}
    void LoadSettings(){if(NeoApplication.CaptureTest)return;try{var path=Path.Combine(AppConstants.AppDataPath,"Settings.json");if(!File.Exists(path))return;settings=GameJson.ReadSettings(File.ReadAllText(path));recordGlobal.Value=settings.IsRecordGlobalBan;allowReselect.Value=settings.IsAllowCharacterReselect;pageAnimations.Value=settings.IsPageTransitionAnimationEnabled;skipNextConfirm.Value=settings.IsNextGameConfirmationSuppressed;customSaveDir.Value=settings.GameStateSaveDirectory??"";locale.Value=settings.Language switch {LanguageKey.en_US=>"en-US",LanguageKey.ja_JP=>"ja-JP",_=>"zh-CN"};}catch(Exception ex){Report("读取设置失败："+ex.Message);}}
    void PersistSettings(){if(NeoApplication.CaptureTest)return;try{settings.IsRecordGlobalBan=recordGlobal.Value;settings.IsAllowCharacterReselect=allowReselect.Value;settings.IsNextGameConfirmationSuppressed=skipNextConfirm.Value;settings.IsPageTransitionAnimationEnabled=pageAnimations.Value;settings.GameStateSaveDirectory=customSaveDir.Value;Directory.CreateDirectory(AppConstants.AppDataPath);WriteOwnSettingsAtomic(Path.Combine(AppConstants.AppDataPath,"Settings.json"),GameJson.WriteSettings(settings));}catch(Exception ex){Report(ex.Message);}}
    sealed class FrontBindings(MainView owner,DesignerPreviewState? preview=null):IFrontedBindingSource
    {
      public event Action? Changed {add{if(preview is null)owner.frontChanged+=value;}remove{if(preview is null)owner.frontChanged-=value;}}
      static FrontedImage? Image(AssetImage? i)=>i is null?null:new(i.FilePath,i.Grayscale,i.OverlayPath);
      public object? ResolveNative(string path)=>preview is null&&owner.characterTransitions.TryGetPresentation(path,out var player,out var tail)&&player is not null?PlayerValue(player,tail):ResolveAuthoritative(path);
      public object? Resolve(string path)=>ResolveAuthoritative(path);
      public object? ResolveAuthoritative(string path)
      {
        var g=preview?.Game??owner.game;
        if(path=="RemainingSeconds")return preview is not null?"30":owner.shared.RemainingSeconds;
        if(path=="CountDownRemainingSeconds")return preview is not null?30:owner.shared.CountDownRemainingSeconds; if(path=="CountDownTotalSeconds")return preview is not null?30:owner.shared.CountDownTotalSeconds; if(path=="CurrentGame.BannedMap")return g.BannedMap;
        if(path=="CurrentGame.GameProgress")return g.GameProgress;
        if(path=="CurrentGame.PickedMap")return g.PickedMap;
        if(path=="CurrentGame.PickedMapImage")return Image(g.PickedMapImage);
        if(path=="CurrentGame.PickedMapImageLarge")return Image(g.PickedMapImageLarge);
        if(path=="CurrentGame.BannedMapImage")return Image(g.BannedMapImage);
        if(path.StartsWith("CurrentGame.MatchScore."))return Score(path["CurrentGame.MatchScore.".Length..]);
        if(path.StartsWith("HomeTeam."))return TeamValue(preview?.Home??owner.home,path[9..]);
        if(path.StartsWith("AwayTeam."))return TeamValue(preview?.Away??owner.away,path[9..]);
        if(path.StartsWith("CurrentGame.SurTeam."))return TeamValue(g.SurTeam,path["CurrentGame.SurTeam.".Length..]);
        if(path.StartsWith("CurrentGame.HunTeam."))return TeamValue(g.HunTeam,path["CurrentGame.HunTeam.".Length..]);
        if(path.StartsWith("CurrentGame.HunPlayer."))return PlayerValue(g.HunPlayer,path["CurrentGame.HunPlayer.".Length..]);
        if(Index(path,"CurrentGame.SurPlayerList",out int player,out var tail)&&player<g.SurPlayerList.Count)return PlayerValue(g.SurPlayerList[player],tail);
        if(Index(path,"CurrentGame.CurrentSurBannedList",out int sur,out tail)&&sur<g.CurrentSurBannedList.Count)return CharacterValue(g.CurrentSurBannedList[sur],tail);
        if(Index(path,"CurrentGame.CurrentHunBannedList",out int hun,out tail)&&hun<g.CurrentHunBannedList.Count)return CharacterValue(g.CurrentHunBannedList[hun],tail);
        if(Index(path,"CanCurrentSurBannedList",out sur,out _))return preview is not null||sur<owner.shared.CanCurrentSurBannedList.Count&&owner.shared.CanCurrentSurBannedList[sur];
        if(Index(path,"CanCurrentHunBannedList",out hun,out _))return preview is not null||hun<owner.shared.CanCurrentHunBannedList.Count&&owner.shared.CanCurrentHunBannedList[hun];
        if(Index(path,"CanGlobalSurBannedList",out sur,out _))return preview is not null||sur<owner.shared.CanGlobalSurBannedList.Count&&owner.shared.CanGlobalSurBannedList[sur];
        if(Index(path,"CanGlobalHunBannedList",out hun,out _))return preview is not null||hun<owner.shared.CanGlobalHunBannedList.Count&&owner.shared.CanGlobalHunBannedList[hun];
        return null;
      }
      static bool Index(string path,string prefix,out int index,out string tail)
      {index=-1;tail="";if(!path.StartsWith(prefix+"[",StringComparison.Ordinal))return false;int close=path.IndexOf(']',prefix.Length);if(close<0||!int.TryParse(path.AsSpan(prefix.Length+1,close-prefix.Length-1),out index)||index<0)return false;tail=path[(close+1)..].TrimStart('.');return true;}
      static object? CharacterValue(Character? c,string tail)=>tail switch{"Name"=>c?.Name,"BigImage"=>Image(c?.BigImage),"HalfImage"=>Image(c?.HalfImage),"HeaderImage"=>Image(c?.HeaderImage),"HeaderImageSingleColor"=>Image(c?.HeaderImageSingleColor),_=>null};
      static object? PlayerValue(Player p,string tail)=>tail.StartsWith("Character.")?CharacterValue(p.Character,tail[10..]):tail switch{"Member.Name"=>p.Member.Name,"Member.GameId"=>p.Member.GameId,"Member.Camp"=>p.Member.Camp,"Member.Image"=>Image(p.Member.Image),"Member.IsOnField"=>p.Member.IsOnField,"Member.CanOnFieldChange"=>p.Member.CanOnFieldChange,"Talent.BorrowedTime"=>p.Talent.BorrowedTime,"Talent.FlywheelEffect"=>p.Talent.FlywheelEffect,"Talent.KneeJerkReflex"=>p.Talent.KneeJerkReflex,"Talent.TideTurner"=>p.Talent.TideTurner,"Talent.ConfinedSpace"=>p.Talent.ConfinedSpace,"Talent.Detention"=>p.Talent.Detention,"Talent.Insolence"=>p.Talent.Insolence,"Talent.TrumpCard"=>p.Talent.TrumpCard,"Trait.TraitName"=>p.Trait.TraitName,"Trait.Image"=>Image(p.Trait.Image),"PictureShown"=>Image(p.PictureShown),"PictureShownWithFullCharacter"=>Image(p.PictureShownWithFullCharacter),"PictureShownHeader"=>Image(p.PictureShownHeader),"Data.DecodingProgress"=>p.Data.DecodingProgress,"Data.PalletStrikes"=>p.Data.PalletStrikes,"Data.Rescues"=>p.Data.Rescues,"Data.Heals"=>p.Data.Heals,"Data.ContainmentTime"=>p.Data.ContainmentTime,"Data.RemainingCipher"=>p.Data.RemainingCipher,"Data.PalletsDestroyed"=>p.Data.PalletsDestroyed,"Data.SurvivorHits"=>p.Data.SurvivorHits,"Data.TerrorShocks"=>p.Data.TerrorShocks,"Data.Knockdowns"=>p.Data.Knockdowns,_=>null};
      static object? TeamValue(Team team,string tail){
        if(tail=="Logo")return Image(team.Logo);if(tail=="Name")return team.Name;if(tail=="Camp")return team.Camp;if(tail=="ColorHex")return team.ColorHex;
        if(Index(tail,"GlobalBannedSurList",out int i,out var rest)&&i<team.GlobalBannedSurList.Count)return CharacterValue(team.GlobalBannedSurList[i],rest);
        if(Index(tail,"GlobalBannedHunList",out i,out rest)&&i<team.GlobalBannedHunList.Count)return CharacterValue(team.GlobalBannedHunList[i],rest);
        return null;}
      object? Score(string key){var s=(preview?.Game??owner.game).MatchScore;return key switch{
        "HalfByProgress"=>s.HalfByProgress,
        "HomeMajorWin"=>s.HomeMajorWin,
        "HomeMajorTie"=>s.HomeMajorTie,
        "AwayMajorWin"=>s.AwayMajorWin,
        "AwayMajorTie"=>s.AwayMajorTie,
        "HomeCurrentMinorScoreText"=>s.HomeCurrentMinorScoreText,
        "AwayCurrentMinorScoreText"=>s.AwayCurrentMinorScoreText,
        "CurrentGameScore.FirstHalf.Progress"=>s.CurrentGameScore?.FirstHalf?.Progress,
        "CurrentGameScore.FirstHalf.HalfKind"=>s.CurrentGameScore?.FirstHalf?.HalfKind,
        "CurrentGameScore.FirstHalf.Result"=>s.CurrentGameScore?.FirstHalf?.Result,
        "CurrentGameScore.FirstHalf.SurTeamTypeWhenRecorded"=>s.CurrentGameScore?.FirstHalf?.SurTeamTypeWhenRecorded,
        "CurrentGameScore.FirstHalf.HunTeamTypeWhenRecorded"=>s.CurrentGameScore?.FirstHalf?.HunTeamTypeWhenRecorded,
        "CurrentGameScore.FirstHalf.HasResult"=>s.CurrentGameScore?.FirstHalf?.HasResult,
        "CurrentGameScore.FirstHalf.SurMinorScore"=>s.CurrentGameScore?.FirstHalf?.SurMinorScore,
        "CurrentGameScore.FirstHalf.HunMinorScore"=>s.CurrentGameScore?.FirstHalf?.HunMinorScore,
        "CurrentGameScore.FirstHalf.HomeMinorScore"=>s.CurrentGameScore?.FirstHalf?.HomeMinorScore,
        "CurrentGameScore.FirstHalf.AwayMinorScore"=>s.CurrentGameScore?.FirstHalf?.AwayMinorScore,
        "CurrentGameScore.FirstHalf.HomeDisplayText"=>s.CurrentGameScore?.FirstHalf?.HomeDisplayText,
        "CurrentGameScore.FirstHalf.AwayDisplayText"=>s.CurrentGameScore?.FirstHalf?.AwayDisplayText,
        "CurrentGameScore.SecondHalf.Progress"=>s.CurrentGameScore?.SecondHalf?.Progress,
        "CurrentGameScore.SecondHalf.HalfKind"=>s.CurrentGameScore?.SecondHalf?.HalfKind,
        "CurrentGameScore.SecondHalf.Result"=>s.CurrentGameScore?.SecondHalf?.Result,
        "CurrentGameScore.SecondHalf.SurTeamTypeWhenRecorded"=>s.CurrentGameScore?.SecondHalf?.SurTeamTypeWhenRecorded,
        "CurrentGameScore.SecondHalf.HunTeamTypeWhenRecorded"=>s.CurrentGameScore?.SecondHalf?.HunTeamTypeWhenRecorded,
        "CurrentGameScore.SecondHalf.HasResult"=>s.CurrentGameScore?.SecondHalf?.HasResult,
        "CurrentGameScore.SecondHalf.SurMinorScore"=>s.CurrentGameScore?.SecondHalf?.SurMinorScore,
        "CurrentGameScore.SecondHalf.HunMinorScore"=>s.CurrentGameScore?.SecondHalf?.HunMinorScore,
        "CurrentGameScore.SecondHalf.HomeMinorScore"=>s.CurrentGameScore?.SecondHalf?.HomeMinorScore,
        "CurrentGameScore.SecondHalf.AwayMinorScore"=>s.CurrentGameScore?.SecondHalf?.AwayMinorScore,
        "CurrentGameScore.SecondHalf.HomeDisplayText"=>s.CurrentGameScore?.SecondHalf?.HomeDisplayText,
        "CurrentGameScore.SecondHalf.AwayDisplayText"=>s.CurrentGameScore?.SecondHalf?.AwayDisplayText,
        "CurrentGameScore.IsComplete"=>s.CurrentGameScore?.IsComplete,
        "CurrentGameScore.HomeMinorScore"=>s.CurrentGameScore?.HomeMinorScore,
        "CurrentGameScore.AwayMinorScore"=>s.CurrentGameScore?.AwayMinorScore,
        "CurrentGameScore.MajorResult"=>s.CurrentGameScore?.MajorResult,
        "CurrentHalf.Progress"=>s.CurrentHalf?.Progress,
        "CurrentHalf.HalfKind"=>s.CurrentHalf?.HalfKind,
        "CurrentHalf.Result"=>s.CurrentHalf?.Result,
        "CurrentHalf.SurTeamTypeWhenRecorded"=>s.CurrentHalf?.SurTeamTypeWhenRecorded,
        "CurrentHalf.HunTeamTypeWhenRecorded"=>s.CurrentHalf?.HunTeamTypeWhenRecorded,
        "CurrentHalf.HasResult"=>s.CurrentHalf?.HasResult,
        "CurrentHalf.SurMinorScore"=>s.CurrentHalf?.SurMinorScore,
        "CurrentHalf.HunMinorScore"=>s.CurrentHalf?.HunMinorScore,
        "CurrentHalf.HomeMinorScore"=>s.CurrentHalf?.HomeMinorScore,
        "CurrentHalf.AwayMinorScore"=>s.CurrentHalf?.AwayMinorScore,
        "CurrentHalf.HomeDisplayText"=>s.CurrentHalf?.HomeDisplayText,
        "CurrentHalf.AwayDisplayText"=>s.CurrentHalf?.AwayDisplayText,
        "HomeMajorText"=>s.HomeMajorText,"AwayMajorText"=>s.AwayMajorText,"HomeTotalMinorScore"=>s.HomeTotalMinorScore,"AwayTotalMinorScore"=>s.AwayTotalMinorScore,
        "CurrentHunTeamMajorText"=>s.CurrentHunTeamMajorText,"CurrentSurTeamMajorText"=>s.CurrentSurTeamMajorText,
        "CurrentHunTeamMajorWin"=>s.CurrentHunTeamMajorWin,"CurrentHunTeamMajorTie"=>s.CurrentHunTeamMajorTie,"CurrentSurTeamMajorWin"=>s.CurrentSurTeamMajorWin,"CurrentSurTeamMajorTie"=>s.CurrentSurTeamMajorTie,
        "CurrentHunTeamMinorHalfScoreText"=>s.CurrentHunTeamMinorHalfScoreText,"CurrentSurTeamMinorHalfScoreText"=>s.CurrentSurTeamMinorHalfScoreText,
        "CurrentHunTeamMinorScoreText"=>s.CurrentHunTeamMinorScoreText,"CurrentSurTeamMinorScoreText"=>s.CurrentSurTeamMinorScoreText,
        "CurrentHunTeamTotalMinorScore"=>s.CurrentHunTeamTotalMinorScore,"CurrentSurTeamTotalMinorScore"=>s.CurrentSurTeamTotalMinorScore,_=>null};}
      public string GetLocalizedText(string key,string fallback)=>AppLocale.Key(key,fallback);
      public string GetGameProgressText(JsonElement config)=>owner.ProgressName((preview?.Game??owner.game).GameProgress);
      public string GetMapNameText(JsonElement config)=>(preview?.Game??owner.game).PickedMap is {} m?MapNames[(int)m]:"";
      public FrontedScoreCell? ResolveScore(string teamType,string cellId)=>owner.ResolveFrontedScore(teamType,cellId,preview?.Game);
      public IReadOnlyList<FrontedImage> ResolveTalent(string kind,int playerIndex)=>owner.ResolveFrontedTalent(kind,playerIndex,preview?.Game);
      public FrontedMapDisplay? ResolveMap(string key){if(!(preview?.Game??owner.game).MapV2Dictionary.TryGetValue(key,out var map))return null;return new(map.MapName is {} m?MapNames[(int)m]:key,map.OperationTeam?.Name,map.IsCampVisible?map.OperationTeam?.Camp?.ToString():null,Image(map.ImageSource),map.IsVisuallyBanned,map.IsBreathing);}
    }
}





























