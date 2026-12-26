using AwAUI;
using AwAUI.UI;
using F=AwA.FluentUI;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Services;
using AwAUI.Platform;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView {
 readonly State<bool> settingsAboutOpen=new(true),settingsContributorsOpen=new(false),settingsSponsorOpen=new(false);
 void SetSettingsTheme(bool value){settings.AwAThemeDark=value;dark.Value=value;ApplyTheme();PersistSettings();Refresh();}
 void SetSystemSettingsTheme(){settings.AwAThemeDark=null;dark.Value=F.SystemAppearance.Current().IsDark;ApplyTheme();PersistSettings();Refresh();}
 void RestoreSettingsAppearance(){dark.Value=settings.AwAThemeDark??F.SystemAppearance.Current().IsDark;if(!string.IsNullOrWhiteSpace(settings.AwAOcrModelFolder))ocrModelFolder.Value=settings.AwAOcrModelFolder;}
 Node SHead(string name,bool first=false)=>Styled("","font-size:18px;font-weight:600;margin-top:"+(first?0:12)+"px;",Tx(name));
 Node SCard(string name,Node content,string? detail=null,int height=66)=>Styled("card","min-height:"+height+"px;padding:10px 14px;gap:0;flex-direction:row;align-items:center;",Styled("column","flex:1;gap:4px;justify-content:center;",Styled("","font-size:16px;font-weight:600;",Tx(name)),detail is null?Box("column"):Tx(detail,"subtitle")),content);
 Node SCombo(string id,string[] labels,int selected,Action<int> set,int width=300){var box=new F.ComboBox(labels){Id=id,SelectedIndex=selected,Style="width:"+width+"px;height:36px;"};box.SelectedIndexChanged=i=>{if(i<0||i>=labels.Length)return;box.SelectedIndex=i;set(i);};return box;}
 Node SToggle(string id,bool value,Action<bool> set){var box=new F.ToggleSwitch{Id=id,IsOn=value,OnContent="",OffContent=""};box.IsOnChanged=v=>{box.IsOn=v;set(v);};return box;}
 Node SExpander(string id,object title,State<bool> expanded,Node content,Node? icon=null,string? detail=null,Node? tools=null){
  var e=new F.Expander{Id=id,Header=title,HeaderIcon=icon,Description=detail,HeaderControls=tools,IsExpanded=expanded.Value,Content=content};
  e.IsExpandedChanged=v=>{e.IsExpanded=v;expanded.Value=v;};return e;
 }
 static string SLocale(string key,string fallback)=>AppLocale.Key(key,fallback);
 Node SLink(string label,string url)=>new F.HyperlinkButton(label,url){OnNavigate=uri=>_=Platform.Launcher.LaunchUriAsync(uri)};
 string AuthorDetailsText()=>locale.Value switch{"en-US"=>"Author: 哈基毅力","ja-JP"=>"作者：哈基毅力",_=>"软件作者：哈基毅力"};
 Node SettingsAboutCard(){
  var header=Styled("column","min-height:82px;justify-content:center;gap:6px;",Tx("neo-bpsys-wpf · AwAUI"),Tx(AuthorDetailsText(),"subtitle"));
  return SExpander("SettingsAbout",header,settingsAboutOpen,Styled("column","gap:12px;",
   Styled("row","justify-content:space-between;gap:10px;",Tx("neo-bpsys-wpf GPL-3.0","subtitle"),Tx("Powered by .NET 10 Native AOT & AwA.FluentUI","subtitle")),
   Styled("row","justify-content:space-between;",Tx("项目仓库："),SLink("https://github.com/PLFJY/neo-bpsys-wpf","https://github.com/PLFJY/neo-bpsys-wpf/")),
   Tx(locale.Value switch{"en-US"=>"Original author (Zero PLFJY) contact: QQ 3424127335 · Group 175741665","ja-JP"=>"原作者（零風PLFJY）連絡先：QQ 3424127335 · グループ 175741665",_=>"原作者联系方式：QQ 3424127335 · 软件反馈群 175741665"},"subtitle"),
   new Text("应用更新"){Style="font-size:16px;font-weight:600;align-self:flex-start;"},
   Row(Tx("更新源："),Tx("迁移版安全更新源（尚未配置时不显示可用发行）","subtitle"),Tx("下载预览版？"),SToggle("SettingsPrerelease",settings.IsFindPreRelease,v=>{settings.IsFindPreRelease=v;PersistSettings();Refresh();})),
   Row(TourTarget(Btn("检查更新",OpenMigrationUpdateCheck),"SettingsCheckUpdate")),
   new Text("贴图素材来自："){Style="font-size:16px;font-weight:600;align-self:flex-start;"},
   Row(SLink("第五人格BWIKI","https://wiki.biligame.com/dwrg/"),SLink("Fandom Identity V Wiki","https://identityv.fandom.com/wiki/Identity_V_Wiki"))),
   Pic(Path.Combine(AssetRoot,"icon.png"),50,50),tools:Tx("AwAUI · Native AOT","subtitle"));
 }
 Node SettingsContributor(string file,string name,string work,string? avatarPath=null)=>Styled("row","flex-wrap:nowrap;align-items:center;justify-content:flex-start;gap:14px;width:100%;padding:5px 0;",Styled("contributor-avatar","width:50px;height:50px;border-radius:10px;overflow:hidden;flex-shrink:0;",Pic(avatarPath??Path.Combine(AssetRoot,"Contributors",file),50,50)),Styled("column","gap:4px;align-items:flex-start;justify-content:center;flex:1 1 0;min-width:0;",Tx(name),Tx(work,"subtitle")));
 Node SettingsContributors(){
  string brandAvatar=Path.Combine(AppContext.BaseDirectory,"Brand","AuthorAvatar.png");
  if(!File.Exists(brandAvatar))brandAvatar=Path.Combine(AppContext.BaseDirectory,"Brand","NeoBP.png");
  string mainAuthorRole=locale.Value switch{"en-US"=>"Author · AwAUI native migration & maintenance","ja-JP"=>"作者 · AwAUI 移植とメンテナンス",_=>"软件作者 · AwAUI 原生移植与维护"};
  string originalAuthorRole=locale.Value switch{"en-US"=>"Original author · Lead WPF developer","ja-JP"=>"原作者 · 元ソフト主要開発者",_=>"原作者 · 软件主要作者"};
  return SExpander("SettingsContributors",SLocale("Settings.ContributorList","贡献者名单"),settingsContributorsOpen,
   Box("column",
    SettingsContributor("", "哈基毅力", mainAuthorRole, brandAvatar),
    SettingsContributor("plfjy.png","零风PLFJY",originalAuthorRole),
    SettingsContributor("zack.jpg","Zack","测试 · 对局引导 · 多语言 · 使用文档"),
    SettingsContributor("tianqi.jpg","天启","插件系统"),
    SettingsContributor("zhangzhilv.jpg","张之律","提供了2025秋季赛规则软件 1.3 版本的UI"),
    SettingsContributor("tp.jpg","tp","提供了 2.0 版本的默认 UI")),new F.SymbolIcon(F.Symbol.Favorite){Size=20});
 }
 Node SettingsSponsor()=>SExpander("SettingsSponsor",SLocale("Settings.Sponsor","赞助渠道"),settingsSponsorOpen,Styled("row","align-items:flex-start;gap:18px;",Styled("column","flex:1;min-width:0;gap:10px;",Tx("neo-bpsys-wpf 是完全开源、免费的软件。"),Tx("感谢大家支持原作者持续维护和开发。以下为原项目作者公开的赞助渠道，完全自愿。"),SLink("原项目说明","https://github.com/PLFJY/neo-bpsys-wpf/")),Pic(Path.Combine(AssetRoot,"donate_QR_code.png"),175,350)),new F.FontIcon{Glyph="\uEB51",Size=20});
 async Task RestartSettingsTourAsync(bool resetAll){
  try{
   tourCatalog??=PortableTourCatalog.Load();tourState??=await tourStore.LoadAsync();
   if(resetAll)tourState=new PortableTourState();
   else{
    string key=tourCatalog.FlowId;tourState.CompletedFlows.Remove(key);tourState.ReviewedFlows.Remove(key);tourState.SkippedFlows.Remove(key);tourState.Progress.Remove(key);tourState.PracticedSteps.Remove(key);
    foreach(var item in tourState.CompletedPackages.Where(x=>x.Value.SourceFlowId==key&&x.Value.CompletionKind==PortableTourCompletionKind.CoveredByFlow).Select(x=>x.Key).ToArray())tourState.CompletedPackages.Remove(item);
   }
   await SaveTourStateAsync();await OpenTourAsync(false);
  }catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>Report(e.Message));}
 }
 void SaveSettingsOcrFolder(){
  try{var path=Path.GetFullPath(ocrModelFolder.Value);if(!Directory.Exists(path)||!Directory.EnumerateFiles(path,"*.traineddata").Any())throw new InvalidDataException("请选择包含 .traineddata 模型文件的目录");settings.AwAOcrModelFolder=path;ocrModelFolder.Value=path;PersistSettings();Refresh();Report("已保存原生 OCR 模型目录。");}catch(Exception ex){Report(ex.Message);}
 }
 void ResetSettingsOcrFolder(){ocrModelFolder.Value=Path.Combine(AppContext.BaseDirectory,"OcrRuntime","tessdata");settings.AwAOcrModelFolder=null;PersistSettings();Refresh();Report("已恢复内置模型目录。");}
 Node SettingsOcrCard()=>Box("card",Styled("","font-size:16px;font-weight:600;",Tx("智慧 BP 模型目录")),Tx("用于本机 Native AOT OCR 的 Tesseract 模型；原 WPF/Python 模块不能直接作为迁移版插件安装。","subtitle"),
  Styled("row","flex-wrap:nowrap;gap:8px;",new FrontedInputField{TargetId="SettingsOcrPath",Value=ocrModelFolder.Value,InputStyle="flex:1;min-width:100px;height:36px;",Changed=v=>ocrModelFolder.Value=v},Btn("浏览文件夹",()=>_=PickOcrModelFolder())),
  Row(TourTarget(Btn("保存",SaveSettingsOcrFolder),"SettingsOcrSave"),Btn("重置为内置",ResetSettingsOcrFolder),Btn("智慧 BP 设置",()=>Go("smartbp"))));
 Node SettingsSaveDirectoryCard()=>Box("card",Styled("","font-size:16px;font-weight:600;",Tx("保存目录")),Tx("保存当前对局状态时使用的文件夹。","subtitle"),
  Styled("row","flex-wrap:nowrap;gap:8px;",new FrontedInputField{TargetId="SettingsSavePath",Value=customSaveDir.Value,InputStyle="flex:1;min-width:100px;height:36px;",Changed=v=>customSaveDir.Value=v},TourTarget(Btn("保存",PersistSettings),"SettingsSavePathCommit"),Btn("选择文件夹",()=>_=ChooseSaveDirectory())));
 Node OriginalSettingsPage()=>Styled("column","gap:8px;padding:0 0 16px;",
  SHead(SLocale("Settings.LanguageSetting","语言设置"),true),Styled("card","min-height:66px;justify-content:center;padding:10px;",SCombo("SettingsLanguage",["跟随系统","简体中文","English","日本語"],settings.Language==LanguageKey.System?0:locale.Value=="en-US"?2:locale.Value=="ja-JP"?3:1,i=>ChangeLanguage(new[]{"system","zh-CN","en-US","ja-JP"}[i]))),
  SHead(SLocale("Settings.About","关于")),SettingsAboutCard(),
  SHead("常规"),
  SCard("主题",SCombo("SettingsTheme",["跟随系统","浅色","深色"],settings.AwAThemeDark is null?0:settings.AwAThemeDark.Value?2:1,i=>{if(i==0)SetSystemSettingsTheme();else SetSettingsTheme(i==2);},160)),
  SCard("经典模式",ClassicModeStartupSettingsControl(),SLocale("Settings.ClassicModeDescription","切换模式后下次启动生效")),
  FileAssociationCard(),
  SCard("页面切换动画",SToggle("SettingsAnimation",pageAnimations.Value,v=>{pageAnimations.Value=v;PersistSettings();}),SLocale("Settings.PageTransitionAnimationDescription","是否启用页面切换过渡动画")),
  SHead("教程与引导"),
  Box("card",Styled("","font-size:16px;font-weight:600;",Tx("首次使用引导与逐页教程")),Tx("可重新开始引导或重置全部教程记录。","subtitle"),Row(Btn("重新开始首次引导",()=>Confirm("重新开始首次引导","保留独立完成的教程，清除首次流程的进度。",()=>_=RestartSettingsTourAsync(false))),Btn("重置全部教程状态",()=>Confirm("重置教程状态","将清除全部教程进度与完成记录。",()=>_=RestartSettingsTourAsync(true))))),
  SHead("智慧 BP 模型设置"),SettingsOcrCard(),
  SHead("对局状态保存"),SettingsSaveDirectoryCard(),
  SCard("保存时不再询问目录",SToggle("SettingsDirectoryPrompt",settings.IsGameStateSaveDirectoryPromptSuppressed,v=>{settings.IsGameStateSaveDirectoryPromptSuppressed=v;PersistSettings();})),
  SHead("对局设置"),
  SCard("记录全局禁选",SToggle("SettingsGlobalBan",recordGlobal.Value,v=>{recordGlobal.Value=v;PersistSettings();})),
  SCard("允许角色重选",SToggle("SettingsReselect",allowReselect.Value,v=>{allowReselect.Value=v;PersistSettings();})),
  SCard("下一局免确认",SToggle("SettingsSkipConfirm",skipNextConfirm.Value,v=>{skipNextConfirm.Value=v;PersistSettings();})),
  SHead("快捷入口"),
  Box("card",Row(Btn("打开前台配置文件目录",()=>_=OpenOwnDirectory(Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts"))),Btn("打开对局文件输出目录",()=>_=OpenOwnDirectory(string.IsNullOrWhiteSpace(customSaveDir.Value)?AppConstants.AppOutputPath:customSaveDir.Value)),Btn("打开数据目录",()=>_=OpenOwnDirectory(AppConstants.AppDataPath)),Btn("查看原版文档",()=>_=Platform.Launcher.LaunchUriAsync(new Uri("https://docs.bpsys.plfjy.top/"))))),
  SettingsContributors(),SettingsSponsor(),
  SHead("调试选项"),
  Box("card",Row(Tx("日志等级"),SCombo("SettingsLogLevel",Enum.GetNames<AppLogLevel>(),Array.IndexOf(Enum.GetValues<AppLogLevel>(),settings.LogLevel),i=>{settings.LogLevel=Enum.GetValues<AppLogLevel>()[i];PersistSettings();},220)),
   Row(Btn("手动回收内存",()=>{GC.Collect();GC.WaitForPendingFinalizers();Report("已执行内存回收。");}),Btn("打开临时提示",()=>Report("SnackBar 测试提示")),Btn("打开日志目录",()=>_=OpenOwnDirectory(AppConstants.LogPath)))));
 Node SettingsNavigationHost(Node content){
  navItems??=Navigation.Select(e=>new F.NavigationViewItem(e.Label,IconGlyph(e.Id)){Tag=e.Id}).ToArray();
  for(int i=0;i<navItems.Length;i++)navItems[i].Content=AppLocale.Text(Navigation[i].Label);
  var primary=navItems.Where(e=>e.Tag as string is not ("front" or "settings")).ToArray();
  var footer=navItems.Where(e=>e.Tag as string is "front" or "settings").ToArray();
  var selected=navItems.FirstOrDefault(e=>Equals(e.Tag,page.Value));
  var navigation=new F.NavigationView{
   MenuItems=primary,FooterMenuItems=footer,PaneTitle="",PaneDisplayMode=F.NavigationViewPaneDisplayMode.Left,
   OpenPaneLength=200,CompactPaneLength=48,IsPaneOpen=pane.Value,IsPaneOpenChanged=open=>{if(pane.Peek()!=open)pane.Value=open;},
   IsPaneToggleButtonVisible=false,IsBackButtonVisible=false,IsSettingsVisible=false,
   SelectedItem=selected,
   ItemInvoked=item=>{if(item.Tag is string key&&!string.IsNullOrWhiteSpace(key)){Go(key);NotifyTourNavigation(key);}},
   Content=content,Style="flex:1 1 0;width:100%;min-width:0;min-height:0;"
  };
  return new Div{Id="BackendNavigationHost",Class="backend-nav-view",Style="position:relative;display:flex;flex-direction:column;flex:1 1 0;min-width:0;min-height:0;overflow:hidden;",Children=[navigation,AnimatedPaneToggle()]};
 }
 Node AnimatedPaneToggle(){
  var icon=new F.AnimatedIcon(F.AnimatedVisualSource.AnimatedGlobalNavigationButtonVisualSource){Size=20,Class="backend-pane-toggle-glyph"};
  var button=new global::AwAUI.UI.Button{
   Id="SettingsPaneToggle",AriaLabel="Toggle navigation",Class="backend-pane-toggle",
   Style="position:absolute;left:6px;top:4px;width:40px;height:40px;z-index:20;display:flex;align-items:center;justify-content:center;padding:0;margin:0;border:0;border-radius:4px;background:transparent;",
   OnClick=_=>{pane.Value=!pane.Peek();},Children=[icon],
   OnPointerEnter=e=>SetPaneIconState(e.CurrentTarget,"PointerOver"),
   OnPointerLeave=e=>SetPaneIconState(e.CurrentTarget,"Normal"),
   OnPointerDown=e=>{if((int)e.Button==1)SetPaneIconState(e.CurrentTarget,"Pressed");},
   OnPointerUp=e=>SetPaneIconState(e.CurrentTarget,(int)e.PointerType==0?"PointerOver":"Normal"),
   OnPointerCancel=e=>SetPaneIconState(e.CurrentTarget,"Normal"),
   OnKeyDown=e=>{if(e.Key is " " or "Enter")SetPaneIconState(e.CurrentTarget,"Pressed");},
   OnKeyUp=e=>{if(e.Key is " " or "Enter")SetPaneIconState(e.CurrentTarget,"Normal");},
   OnBlur=e=>SetPaneIconState(e.CurrentTarget,"Normal")
  };
  return button;
 }
 void SetPaneIconState(Element? button,string state){
  if(button?.FirstChild?.Owner is not F.AnimatedIcon icon||icon.CurrentState==state)return;
  if(Root?.Host is {} host&&(host.Window.GetFeature<IReducedMotionPreference>()?.PrefersReducedMotion==true||host.Pipeline.StyleEngine.Environment.Media.PrefersReducedMotion))return;
  icon.SetState(state);
 }
 void StampBackendNavigationIds(UIRoot root){
  if(FindTourElement(root.RootElement,e=>e.Id=="BackendNavigationHost") is not {} host)return;
  void Stamp(Element element){
   foreach(var child in element.Children){
    if(child.HasClass("fl-nav-row")&&child.GetAttribute("aria-label") is string label){
     foreach(var entry in Navigation){
      if(AppLocale.Text(entry.Label)!=label)continue;
      string id=entry.Id=="front"?"FrontPinnedFooter":entry.Id=="settings"?"SettingsPinnedFooter":"BackendNav-"+entry.Id;
      if(child.GetAttribute("id")!=id)child.SetAttributeOverride("id",id);
      break;
     }
    }
    Stamp(child);
   }
  }
  Stamp(host);
 }
}



