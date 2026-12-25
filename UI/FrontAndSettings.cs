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
    static readonly (string Key,string Title)[] WindowTypes=[("BpWindow","BP 主窗口"),("CutSceneWindow","过场窗口"),("ScoreGlobalWindow","全局比分"),("ScoreSurWindow","求生者比分"),("ScoreHunWindow","监管者比分"),("GameDataWindow","赛后数据"),("MapV2Window","地图BP"),("BpOverviewWindow","BP 总览")];
    string LayoutFile(string key)=>Path.Combine(ResourceRoot,"FrontedLayouts",key+".json");
    FrontBindings Bindings=>bindings??=new(this);
    Node FrontPage()=>Box("column",Tx("前台管理","heading"),
      Card("前台窗口",Tx("导播输出与控制窗口独立，数据由当前对局实时驱动。","subtitle"),
       Box("wrap",WindowTypes.Select(item=>Box("card",Tx(item.Title,"title"),
          Row(Btn("打开",()=>OpenFront(item.Key)),Btn("关闭",()=>CloseFront(item.Key)),Btn("配置",()=>{selectedLayout.Value=item.Key;OpenLayoutEditor(item.Key);})),
          Tx(frontWindows.ContainsKey(item.Key)?"已打开":"未打开","subtitle"))).ToArray()),Row(Btn("全部关闭",()=>{foreach(var key in frontWindows.Keys.ToArray())CloseFront(key);})) ),
       Card("前台 UI 包",Tx("导入原版 v3 .bpui 包，保留原窗口布局和资源。"),Row(Btn("导入 .bpui",()=>_ = ImportFrontPackage()),Btn("恢复默认布局",()=>{packageDir.Value="";Report("恢复默认布局；下次打开窗口时生效。");})),Tx(packageDir.Value,"subtitle")),WebStreamingCard());
    void OpenFront(string key){try{if(frontWindows.TryGetValue(key,out var w)){w.Show();return;}var dir=packageDir.Value;
         if(string.IsNullOrWhiteSpace(dir))frontWindows[key]=FrontedWindowHost.Open(EditedLayoutPath(key),ResourceRoot,Bindings,isBo3.Value);
         else {var pkg=FrontedPackage.LoadDirectory(dir);frontWindows[key]=FrontedWindowHost.Open(pkg.OpenLayout(key,isBo3.Value),pkg.CreateResourceResolver(ResourceRoot),Bindings);}
         Refresh();}catch(Exception ex){Report("前台窗口打开失败："+ex.Message);}}
    void CloseFront(string key){if(frontWindows.Remove(key,out var w)){try{w.Close();}catch(Exception ex){Report(ex.Message);}}Refresh();}
    async Task ImportFrontPackage(){
       try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入 .bpui 布局包",AllowMultiple=false});if(!result.IsOk||result.Value?.FirstOrDefault() is not {} file)return;
       var dir=Path.Combine(AppConstants.AppDataPath,"FrontedPackages",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
       var archive=Path.Combine(dir,"source.bpui");await using(var input=await file.OpenReadAsync()){await using var output=File.Create(archive);await input.CopyToAsync(output);}
       var extracted=Path.Combine(dir,"layout");FrontedPackage.Extract(archive,extracted);
       packageDir.Value=extracted;Report("已导入布局包。重新打开前台窗口可应用。");}catch(Exception ex){Report("导入失败："+ex.Message);}
    }
    void OpenLayoutEditor(string key)=>OpenNativeLayoutEditor(key);
    Node SettingsPage()=>Box("column",Tx("设置","heading"),
      Card("外观",Row(Tx("主题"),Btn("浅色",()=>dark.Value=false,!dark.Value?"btn btn-primary":"btn"),Btn("深色",()=>dark.Value=true,dark.Value?"btn btn-primary":"btn")),
        Row(Tx("页面动画"),Btn(pageAnimations.Value?"已启用":"已关闭",()=>{pageAnimations.Value=!pageAnimations.Value;settings.IsPageTransitionAnimationEnabled=pageAnimations.Value;PersistSettings();})),
        Row(Tx("语言"),Btn("简体中文",()=>ChangeLanguage("zh-CN")),Btn("English",()=>ChangeLanguage("en-US")),Btn("日本語",()=>ChangeLanguage("ja-JP")))),
      Card("比赛设置",Row(Btn(recordGlobal.Value?"记录全局禁用 ✓":"记录全局禁用",()=>{recordGlobal.Value=!recordGlobal.Value;PersistSettings();}),Btn(allowReselect.Value?"允许角色重选 ✓":"允许角色重选",()=>{allowReselect.Value=!allowReselect.Value;PersistSettings();})),
        Row(Btn(skipNextConfirm.Value?"下局免确认 ✓":"下局免确认",()=>{skipNextConfirm.Value=!skipNextConfirm.Value;PersistSettings();})),
        Row(Tx("存档目录"),Tx(customSaveDir.Value),Btn("选择目录",()=>_ = ChooseSaveDirectory()))),
      Card("关于",Tx("neo-bpsys-wpf · AwAUI Migration","title"),Tx("原作者：零风PLFJY · GPL-3.0"),Tx("Native AOT 版本：取消动态插件市场，保留静态前台和比赛流程。"),Btn("项目主页",()=>_ = Platform.Launcher.LaunchUriAsync(new Uri("https://github.com/PLFJY/neo-bpsys-wpf/")))));
    void ChangeLanguage(string value){try{locale.Value=value;AppLocale.Load(ResolveFolder("Locales"),value);settings.Language=value switch{"zh-CN"=>LanguageKey.zh_Hans,"en-US"=>LanguageKey.en_US,"ja-JP"=>LanguageKey.ja_JP,_=>LanguageKey.System};var file=Path.Combine(ResourceRoot,"data",value=="zh-CN"?"CharacterList.json":$"CharacterList-{value}.json");characters=GameJson.ReadCharacters(File.ReadAllText(file));PersistSettings();Refresh();}catch(Exception ex){Report(ex.Message);}}
    async Task ChooseSaveDirectory(){try{var r=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="保存目录"});if(r.IsOk&&r.Value is {} folder){customSaveDir.Value=folder.Path??"";PersistSettings();}}catch(Exception ex){Report(ex.Message);}}
    void LoadSettings(){if(NeoApplication.CaptureTest)return;try{var path=Path.Combine(AppConstants.AppDataPath,"Settings.json");if(!File.Exists(path))return;settings=GameJson.ReadSettings(File.ReadAllText(path));recordGlobal.Value=settings.IsRecordGlobalBan;allowReselect.Value=settings.IsAllowCharacterReselect;pageAnimations.Value=settings.IsPageTransitionAnimationEnabled;skipNextConfirm.Value=settings.IsNextGameConfirmationSuppressed;customSaveDir.Value=settings.GameStateSaveDirectory??"";locale.Value=settings.Language switch {LanguageKey.en_US=>"en-US",LanguageKey.ja_JP=>"ja-JP",_=>"zh-CN"};}catch(Exception ex){Report("读取设置失败："+ex.Message);}}
    void PersistSettings(){try{settings.IsRecordGlobalBan=recordGlobal.Value;settings.IsAllowCharacterReselect=allowReselect.Value;settings.IsNextGameConfirmationSuppressed=skipNextConfirm.Value;settings.IsPageTransitionAnimationEnabled=pageAnimations.Value;settings.GameStateSaveDirectory=customSaveDir.Value;Directory.CreateDirectory(AppConstants.AppDataPath);File.WriteAllText(Path.Combine(AppConstants.AppDataPath,"Settings.json"),GameJson.WriteSettings(settings));}catch(Exception ex){Report(ex.Message);}}
    sealed class FrontBindings(MainView owner):IFrontedBindingSource
    {
      public event Action? Changed {add=>owner.frontChanged+=value;remove=>owner.frontChanged-=value;}
      static FrontedImage? Image(AssetImage? i)=>i is null?null:new(i.FilePath,i.Grayscale,i.OverlayPath);
      public object? Resolve(string path)
      {
        var g=owner.game;
        if(path=="RemainingSeconds")return owner.timerValue.Value.ToString(CultureInfo.InvariantCulture);
        if(path=="CurrentGame.GameProgress")return g.GameProgress;
        if(path=="CurrentGame.PickedMap")return g.PickedMap;
        if(path=="CurrentGame.PickedMapImage")return Image(g.PickedMapImage);
        if(path=="CurrentGame.PickedMapImageLarge")return Image(g.PickedMapImageLarge);
        if(path=="CurrentGame.BannedMapImage")return Image(g.BannedMapImage);
        if(path.StartsWith("CurrentGame.MatchScore."))return Score(path["CurrentGame.MatchScore.".Length..]);
        if(path.StartsWith("HomeTeam."))return TeamValue(owner.home,path[9..]);
        if(path.StartsWith("AwayTeam."))return TeamValue(owner.away,path[9..]);
        if(path.StartsWith("CurrentGame.SurTeam."))return TeamValue(g.SurTeam,path["CurrentGame.SurTeam.".Length..]);
        if(path.StartsWith("CurrentGame.HunTeam."))return TeamValue(g.HunTeam,path["CurrentGame.HunTeam.".Length..]);
        if(path.StartsWith("CurrentGame.HunPlayer."))return PlayerValue(g.HunPlayer,path["CurrentGame.HunPlayer.".Length..]);
        if(Index(path,"CurrentGame.SurPlayerList",out int player,out var tail)&&player<g.SurPlayerList.Count)return PlayerValue(g.SurPlayerList[player],tail);
        if(Index(path,"CurrentGame.CurrentSurBannedList",out int sur,out tail)&&sur<g.CurrentSurBannedList.Count)return CharacterValue(g.CurrentSurBannedList[sur],tail);
        if(Index(path,"CurrentGame.CurrentHunBannedList",out int hun,out tail)&&hun<g.CurrentHunBannedList.Count)return CharacterValue(g.CurrentHunBannedList[hun],tail);
        if(Index(path,"CanCurrentSurBannedList",out sur,out _))return sur<owner.shared.CanCurrentSurBannedList.Count&&owner.shared.CanCurrentSurBannedList[sur];
        if(Index(path,"CanCurrentHunBannedList",out hun,out _))return hun<owner.shared.CanCurrentHunBannedList.Count&&owner.shared.CanCurrentHunBannedList[hun];
        if(Index(path,"CanGlobalSurBannedList",out sur,out _))return sur<owner.shared.CanGlobalSurBannedList.Count&&owner.shared.CanGlobalSurBannedList[sur];
        if(Index(path,"CanGlobalHunBannedList",out hun,out _))return hun<owner.shared.CanGlobalHunBannedList.Count&&owner.shared.CanGlobalHunBannedList[hun];
        return null;
      }
      static bool Index(string path,string prefix,out int index,out string tail)
      {index=-1;tail="";if(!path.StartsWith(prefix+"[",StringComparison.Ordinal))return false;int close=path.IndexOf(']',prefix.Length);if(close<0||!int.TryParse(path.AsSpan(prefix.Length+1,close-prefix.Length-1),out index)||index<0)return false;tail=path[(close+1)..].TrimStart('.');return true;}
      static object? CharacterValue(Character? c,string tail)=>tail switch{"Name"=>c?.Name,"BigImage"=>Image(c?.BigImage),"HalfImage"=>Image(c?.HalfImage),"HeaderImage"=>Image(c?.HeaderImage),"HeaderImageSingleColor"=>Image(c?.HeaderImageSingleColor),_=>null};
      static object? PlayerValue(Player p,string tail)=>tail.StartsWith("Character.")?CharacterValue(p.Character,tail[10..]):tail switch{"Member.Name"=>p.Member.Name,"PictureShown"=>Image(p.PictureShown),"PictureShownWithFullCharacter"=>Image(p.PictureShownWithFullCharacter),"PictureShownHeader"=>Image(p.PictureShownHeader),"Data.DecodingProgress"=>p.Data.DecodingProgress,"Data.PalletStrikes"=>p.Data.PalletStrikes,"Data.Rescues"=>p.Data.Rescues,"Data.Heals"=>p.Data.Heals,"Data.ContainmentTime"=>p.Data.ContainmentTime,"Data.RemainingCipher"=>p.Data.RemainingCipher,"Data.PalletsDestroyed"=>p.Data.PalletsDestroyed,"Data.SurvivorHits"=>p.Data.SurvivorHits,"Data.TerrorShocks"=>p.Data.TerrorShocks,"Data.Knockdowns"=>p.Data.Knockdowns,_=>null};
      static object? TeamValue(Team team,string tail){
        if(tail=="Logo")return Image(team.Logo);if(tail=="Name")return team.Name;if(tail=="ColorHex")return team.ColorHex;
        if(Index(tail,"GlobalBannedSurList",out int i,out var rest)&&i<team.GlobalBannedSurList.Count)return CharacterValue(team.GlobalBannedSurList[i],rest);
        if(Index(tail,"GlobalBannedHunList",out i,out rest)&&i<team.GlobalBannedHunList.Count)return CharacterValue(team.GlobalBannedHunList[i],rest);
        return null;}
      object? Score(string key){var s=owner.game.MatchScore;return key switch{
        "HomeMajorText"=>s.HomeMajorText,"AwayMajorText"=>s.AwayMajorText,"HomeTotalMinorScore"=>s.HomeTotalMinorScore,"AwayTotalMinorScore"=>s.AwayTotalMinorScore,
        "CurrentHunTeamMajorText"=>s.CurrentHunTeamMajorText,"CurrentSurTeamMajorText"=>s.CurrentSurTeamMajorText,
        "CurrentHunTeamMajorWin"=>s.CurrentHunTeamMajorWin,"CurrentHunTeamMajorTie"=>s.CurrentHunTeamMajorTie,"CurrentSurTeamMajorWin"=>s.CurrentSurTeamMajorWin,"CurrentSurTeamMajorTie"=>s.CurrentSurTeamMajorTie,
        "CurrentHunTeamMinorHalfScoreText"=>s.CurrentHunTeamMinorHalfScoreText,"CurrentSurTeamMinorHalfScoreText"=>s.CurrentSurTeamMinorHalfScoreText,
        "CurrentHunTeamMinorScoreText"=>s.CurrentHunTeamMinorScoreText,"CurrentSurTeamMinorScoreText"=>s.CurrentSurTeamMinorScoreText,
        "CurrentHunTeamTotalMinorScore"=>s.CurrentHunTeamTotalMinorScore,"CurrentSurTeamTotalMinorScore"=>s.CurrentSurTeamTotalMinorScore,_=>null};}
      public string GetLocalizedText(string key,string fallback)=>AppLocale.Key(key,fallback);
      public string GetGameProgressText(JsonElement config)=>owner.ProgressName(owner.game.GameProgress);
      public string GetMapNameText(JsonElement config)=>owner.game.PickedMap is {} m?MapNames[(int)m]:"";
      public FrontedScoreCell? ResolveScore(string teamType,string cellId)=>owner.ResolveFrontedScore(teamType,cellId);
      public IReadOnlyList<FrontedImage> ResolveTalent(string kind,int playerIndex)=>owner.ResolveFrontedTalent(kind,playerIndex);
      public FrontedMapDisplay? ResolveMap(string key){if(!owner.game.MapV2Dictionary.TryGetValue(key,out var map))return null;return new(map.MapName is {} m?MapNames[(int)m]:key,map.OperationTeam?.Name,map.IsCampVisible?map.OperationTeam?.Camp?.ToString():null,Image(map.ImageSource),map.IsVisuallyBanned,map.IsBreathing);}
    }
}







