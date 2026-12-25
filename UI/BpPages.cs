using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Helpers;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly State<string> bpSearch=new("");
    readonly State<int> bpSlot=new(0),pickCamp=new(0),mapTeam=new(0);
    readonly State<bool> globalBanView=new(false), showUnavailable=new(false);
    static readonly string[] MapNames=["军工厂","红教堂","圣心医院","里奥的回忆","月亮河公园","湖景村","永眠镇","唐人街","不归林"];
    readonly State<int> mapBanTeam=new(1);
    readonly MapBpOperations mapOps=new();
    // Built-in map artwork uses fixed trusted resource paths; cache only these lazy-loaded sources.
    // A retained page can reuse these without re-opening image sources on each map operation.
    readonly Dictionary<string,ImageSource> mapImageSources=new(StringComparer.OrdinalIgnoreCase);
    Node MapAssetPic(AssetImage? asset,float width,float height)
    {
      string w=width.ToString(System.Globalization.CultureInfo.InvariantCulture),h=height.ToString(System.Globalization.CultureInfo.InvariantCulture);
      if(asset is null)return new Div{Style=$"width:{w}px;height:{h}px;flex-shrink:0;"};
      ImageSource? Source(string path){
        if(mapImageSources.TryGetValue(path,out var cached))return cached;
        if(!File.Exists(path))return null;
        if(mapImageSources.Count>=32)mapImageSources.Clear();
        return mapImageSources[path]=ImageSource.FromFile(path);
      }
      if(Source(asset.FilePath) is not {} image)return new Div{Style=$"width:{w}px;height:{h}px;flex-shrink:0;"};
      var children=new List<Node>{new Image{Source=image,Style="width:100%;height:100%;object-fit:cover;"+(asset.Grayscale?"filter:grayscale(100%);":"")}};
      if(asset.OverlayPath is {} overlay&&Source(overlay) is {} mark)children.Add(new Image{Source=mark,Style="position:absolute;left:0;top:0;width:100%;height:100%;object-fit:fill;"});
      return new Div{Style=$"position:relative;width:{w}px;height:{h}px;flex-shrink:0;overflow:hidden;",Children=[..children]};
    }
    Node MapPage()
    {
      string MapLabel(MapV2 m)=>m.MapName is {} n?AppLocale.Key("Game."+n,n.ToString()):"";
      string TeamLabel(Team team)=>AppLocale.Key("Common."+team.TeamType,team.TeamType==TeamType.HomeTeam?"主队":"客队")+" - "+team.Name;
      string Label(string key,string fallback)=>AppLocale.Key("Bp."+key,fallback);
      Team TeamFrom(int index)=>index==0?home:away;
      var maps=new[]{new MapV2(null)}.Concat(game.MapV2Dictionary.Values).ToArray();
      Node TeamSelector(State<int> state,string id)=>new AwA.FluentUI.ComboBox(TeamLabel(home),TeamLabel(away)){Id=id,Style="width:93px;min-width:93px;max-width:230px;height:35px;",SelectedIndex=state.Value,SelectedIndexChanged=i=>{if(i>=0&&i<=1)state.Value=i;}};
      Node TeamRow(State<int> state,string id)=>Styled("row","flex-wrap:nowrap;justify-content:flex-end;align-items:center;gap:8px;",RawText(Label("OperateTeam","操作队伍：")),TeamSelector(state,id));
      Node MapSwitch(string label,bool value,Action<bool> set)=>new AwA.FluentUI.ToggleSwitch{OnContent=label,OffContent=label,IsOn=value,Style="width:auto;min-width:0;",IsOnChanged=v=>{set(v);Refresh();}};
      Node MapIconButton(string label,AwA.FluentUI.Symbol icon,Action click)=>new AwA.FluentUI.Button{Style="height:31px;",Children=[Styled("row","flex-wrap:nowrap;gap:8px;",new AwA.FluentUI.SymbolIcon(icon){Size=16},RawText(label))],OnClick=_=>click()};
      AssetImage? NormalPreview(MapV2 m)=>m.MapName is {} n?ImageHelper.GetImageSourceFromName(ImageSourceKey.map,n.ToString()):null;
      AssetImage? BanPreview(MapV2 m){var image=NormalPreview(m);var mark=ImageHelper.GetImageSourceFromName(ImageSourceKey.map,"BanMark");return image is null?null:image with {Grayscale=true,OverlayPath=mark?.FilePath};}
      void SetMap(MapV2 map){if(!mapOps.Pick(game,map.MapName,TeamFrom(mapTeam.Value)))return;Refresh();}
      Node MapBanButton(MapV2 map,bool global=false)=>new AwA.FluentUI.ToggleButton{
         Key=(global?"global-":"ban-")+map.MapName,Id=(global?"GlobalMap-":"BanMap-")+map.MapName,
         IsChecked=global?map.IsGloballyDisabled:map.IsBanned,IsEnabled=global?map.CanBeGloballyDisabled:map.CanBeBanned,Style="width:300px;height:108px;flex-shrink:0;margin:0;padding:5px 11px;",
         Children=[Styled("column","gap:5px;align-items:center;width:276px;",MapAssetPic(BanPreview(map),276,73),new Text(MapLabel(map)){Style="font-size:14px;text-align:center;width:276px;"})],
         IsCheckedChanged=v=>{if(global)mapOps.GlobalDisable(game,map.MapName,v==true);else mapOps.Ban(game,map.MapName,v==true,TeamFrom(mapBanTeam.Value));Refresh();}
      };
      Node GlobalDialog()=>Box("column",new Text(Label("GlobalDisableMap","全局禁用地图")){Class="heading"},Styled("wrap","gap:10px;max-height:500px;overflow-y:auto;",game.MapV2Dictionary.Values.Select(m=>MapBanButton(m,true)).ToArray()),Btn("关闭",CloseModal));
      var first=Styled("card","height:50px;padding:10px;margin-bottom:10px;margin-right:16px;justify-content:center;gap:0;",Styled("row","align-items:center;flex-wrap:nowrap;gap:10px;",MapSwitch(Label("ShowPickingBorder","待选框开关"),shared.IsMapV2Breathing,v=>shared.IsMapV2Breathing=v),MapSwitch(Label("ShowCamp","显示阵营"),shared.IsMapV2CampVisible,v=>shared.IsMapV2CampVisible=v),MapIconButton(Label("ResetMapBP","重置地图BP"),AwA.FluentUI.Symbol.Undo,()=>Confirm(Label("ResetMapBP","重置地图BP"),"是否清除选图、禁图和全局禁用？",()=>{mapOps.Reset(game);Refresh();}))));
      var pick=Styled("card","height:137px;padding:10px;margin-right:6px;gap:10px;",new Text(Label("PickMap","地图选择")){Class="title"},TeamRow(mapTeam,"MapPickTeam"),new AwA.FluentUI.ComboBox{
           Id="PickMapCombobox",ItemsSource=maps,Style="width:400px;height:38px;max-width:100%;align-self:flex-start;",SelectedIndex=Array.FindIndex(maps,m=>m.MapName==game.PickedMap),IsItemEnabled=obj=>obj is MapV2 m&&m.CanBePicked,ItemText=obj=>obj is MapV2 m?MapLabel(m):"",
           ItemTemplate=obj=>obj is MapV2 m&&m.MapName!=null?Styled("row","flex-wrap:nowrap;gap:20px;",MapAssetPic(NormalPreview(m),200,53),new Text(MapLabel(m)){Style="font-size:16px;"}):new Text(""),
           SelectionChanged=obj=>{if(obj is MapV2 m)SetMap(m);}
        });
      var ban=Styled("card","padding:10px;margin-right:6px;gap:10px;",Styled("row","flex-wrap:nowrap;justify-content:space-between;gap:10px;align-items:center;",Styled("row","flex-wrap:nowrap;gap:10px;",new Text(Label("BanMap","地图禁用")){Class="title"},MapIconButton(Label("GlobalDisableMap","全局禁用地图"),AwA.FluentUI.Symbol.Cancel,()=>ShowModal(GlobalDialog))),TeamRow(mapBanTeam,"MapBanTeam")),Styled("wrap","gap:10px;",game.MapV2Dictionary.Values.Select(m=>MapBanButton(m,false)).ToArray()));
      return Box("column",first,TourTarget(pick,"MapSelectorPanel"),TourTarget(ban,"MapBanOperationBorder"));
    }
    Node CharacterTile(Character c,Action chosen,bool unavailable)
    {
        return new Div{Class="character-tile "+(unavailable?"unavailable":""),OnClick=_=>{if(!unavailable)chosen();},Children=[Pic(c.HeaderImage?.FilePath,66,66),RawText(c.Name),unavailable?Tx("不可用","subtitle"):Tx("")]};
    }
    Character[] FindCharacters(Camp camp)=>characters.Values.Where(c=>c.Camp==camp&&(string.IsNullOrWhiteSpace(bpSearch.Value)||
        (c.Name??"").Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.FullSpell.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.Abbrev.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase))).ToArray();
    static bool HasCharacter(IEnumerable<Character?> list,Character c)=>list.Any(v=>v?.ImageFileName==c.ImageFileName);
    async void BanCommit(Camp camp,int slot,Character? c,bool empty=false)
    {
      try{if(empty)await selection.CommitEmptyBanAsync(camp,slot,false);else await selection.BanCharacterAsync(camp,slot,c,false);Refresh();if(!empty&&c is not null&&camp==Camp.Sur&&slot==0)OriginalTourSignal("CharacterSelector.SelectionConfirmed");}
      catch(Exception ex){Report(ex.Message);}
    }
    sealed class SelectorDraft { readonly State<string> text=new(""); public string Text{get=>text.Value;set=>text.Value=value;} public Character? Candidate; public Character? LastCommitted; public string? Error; }
    readonly Dictionary<string,SelectorDraft> selectorDrafts=new(StringComparer.Ordinal);
    Guid selectorDraftGame;
    Dictionary<string,Character>? selectorItemsOwner;
    Character[] selectorSurItems=[],selectorHunItems=[];
    Character[] SelectorItems(Camp camp)
    {
      if(!ReferenceEquals(selectorItemsOwner,characters)){selectorItemsOwner=characters;selectorSurItems=shared.SurCharaDict.Values.ToArray();selectorHunItems=shared.HunCharaDict.Values.ToArray();}
      return camp==Camp.Sur?selectorSurItems:selectorHunItems;
    }
    string BpLabel(string key,string fallback)=>AppLocale.Key("Bp."+key,fallback);
    Node BpToggle(string label,bool value,Action<bool> change)=>new AwA.FluentUI.ToggleSwitch{OnContent=label,OffContent=label,Style="width:auto;min-width:0;",IsOn=value,IsOnChanged=v=>{change(v);Refresh();}};
    Node BpTitle(string key,string fallback)=>new Text(BpLabel(key,fallback)){Class="title"};
    // WPF CharacterSelector is a 150×35 editable combo, 10 DIP gap, 100×100 preview, matching top confirm button.
    Node SelectorCard(string key,Camp camp,Character? selected,Func<Character,bool> disabled,Action<Character?,bool> commit,bool active=true,bool simple=false,bool insidePlayer=false)
    {
      if(selectorDraftGame!=game.Guid){selectorDrafts.Clear();selectorDraftGame=game.Guid;}
      string draftKey=game.Guid.ToString("N")+":"+key;
      if(!selectorDrafts.TryGetValue(draftKey,out var draft)){draft=new(){Candidate=selected,LastCommitted=selected,Text=selected?.Name??""};selectorDrafts[draftKey]=draft;}else if(!ReferenceEquals(draft.LastCommitted,selected)){draft.LastCommitted=selected;draft.Candidate=selected;draft.Text=selected?.Name??"";draft.Error=null;}
      void Commit(){if(!active)return;if(string.IsNullOrWhiteSpace(draft.Text)){commit(null,true);draft.Candidate=null;draft.Error=null;Refresh();return;}
        var candidate=draft.Candidate?.Name==draft.Text?draft.Candidate:selection.ResolveCharacter(draft.Text,camp);
        if(candidate==null||disabled(candidate)){draft.Error=BpLabel("CharacterSelectorSearchNoMatch","未找到可用角色");Refresh();return;}
        draft.Candidate=candidate;draft.Text=candidate.Name;draft.Error=null;commit(candidate,false);Refresh();}
      var combo=new AwA.FluentUI.ComboBox{
         Id=key+"Combo",ItemsSource=SelectorItems(camp),Style="width:150px;height:35px;min-width:150px;"+(draft.Error is null?"":"border:1px solid #e6bd30;"),IsEditable=true,IsEnabled=active,MaxDropDownHeight=200,
         ItemText=obj=>(obj as Character)?.Name,ItemTemplate=obj=>obj is Character c?Styled("row","flex-wrap:nowrap;gap:5px;",Pic(c.HeaderImage?.FilePath,40,40),RawText(c.Name)):Tx(""),
         IsItemEnabled=obj=>active&&obj is Character c&&!disabled(c),
         ItemFilter=(obj,text)=>obj is Character c&&(c.Name.Contains(text,StringComparison.OrdinalIgnoreCase)||c.FullSpell.Contains(text,StringComparison.OrdinalIgnoreCase)||c.Abbrev.Contains(text,StringComparison.OrdinalIgnoreCase)),
         Text=draft.Text,PlaceholderText="",
         SelectionChanged=obj=>{if(obj is Character c){draft.Candidate=c;draft.Text=c.Name;draft.Error=null;if(simple)Commit();else Refresh();}else if(simple&&string.IsNullOrWhiteSpace(draft.Text)){commit(null,true);Refresh();}}
      };
      combo.TextChanged=text=>{
        if(text.EndsWith(' ')&&text.Trim().Length>0){
          var candidate=selection.ResolveCharacter(text.Trim(),camp);
          if(candidate!=null&&!disabled(candidate)){draft.Candidate=candidate;draft.Text=candidate.Name;draft.Error=null;combo.Text=candidate.Name;if(key=="SurC0")OriginalTourSignal("CharacterSelector.SearchCommitted");if(simple)Commit();else Refresh();return;}
          draft.Error=BpLabel("CharacterSelectorSearchNoMatch","未找到可用角色");draft.Candidate=null;draft.Text=text.TrimEnd();combo.Text=draft.Text;Refresh();return;
        }
        combo.Text=text;draft.Text=text;draft.Candidate=null;draft.Error=null;
      };
      Node comboHost=new Div{Style="width:150px;height:35px;flex-shrink:0;",Children=[combo],OnKeyDown=e=>{if(!active||e.Key!="Enter"&&e.Key!="Tab")return;if(!string.IsNullOrWhiteSpace(draft.Text)||draft.LastCommitted is not null)Commit();if(e.Key=="Enter")e.PreventDefault();}};
      var confirm=new AwA.FluentUI.Button{Id=key+"Confirm",IsEnabled=active,Style="height:31px;width:74px;flex-shrink:0;align-self:flex-start;padding:0 8px;",Children=[Styled("row","flex-wrap:nowrap;justify-content:center;gap:8px;",new Text("✓"){Style="font-size:14px;"},new Text(AppLocale.Key("Common.Confirm","确认")))],OnClick=_=>Commit()};
      Node body=simple?comboHost:Styled("row","flex-wrap:nowrap;gap:10px;align-items:flex-start;height:145px;",Styled("column","gap:10px;width:150px;align-items:center;",comboHost,AssetPic(key.StartsWith("pick",StringComparison.Ordinal)?selected?.HeaderImage:selected?.HeaderImageSingleColor,100,100,"cover")),confirm);
      return new Div{Key=draftKey,Id=key=="SurC0"?"SurC0CharacterSelector":null,Style=$"display:flex;flex-direction:column;width:{(simple?150:234)}px;flex-shrink:0;gap:2px;margin:0 10px {(insidePlayer?0:10)}px 0;",Children=[new Text(draft.Error??" "){Style="font-size:11px;color:#e6bd30;height:13px;"},body]};
    }
    Node BanPage(Camp camp)
    {
      var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
      var currentEnabled=camp==Camp.Sur?shared.CanCurrentSurBannedList:shared.CanCurrentHunBannedList;
      var team=camp==Camp.Sur?game.SurTeam:game.HunTeam;
      var global=camp==Camp.Sur?team.GlobalBannedSurList:team.GlobalBannedHunList;
      var globalEnabled=camp==Camp.Sur?shared.CanGlobalSurBannedList:shared.CanGlobalHunBannedList;
      string prefix=camp.ToString();
      Div Group(string label,Node[] selectors,int count)=>Styled("card",$"width:{Math.Min(752,20+244*count)}px;max-width:100%;padding:10px;gap:10px;margin:0 10px 10px 0;",new Text(label){Class="title"},Styled("wrap","gap:0;padding-top:4px;",selectors));
      Node CountToggle(bool enabled,int index,Action<bool> action)=>Styled("row","flex-wrap:nowrap;gap:10px;margin-right:10px;margin-bottom:10px;",BpToggle("",enabled,action),new Text(BpLabel("IndexFormat","第{0}位").Replace("{0}",(index+1).ToString())));
      return Styled("wrap","align-items:flex-start;gap:0;margin-top:-10px;",
        Group(BpLabel("CurrentBan","当局禁用"),current.Take(currentEnabled.Count).Select((c,i)=>SelectorCard(prefix+"C"+i,camp,c,ch=>HasCharacter(global,ch)||current.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),(value,empty)=>BanCommit(camp,i,value,empty),i<currentEnabled.Count&&currentEnabled[i])).ToArray(),currentEnabled.Count),
        Group(BpLabel("GlobalBan","全局禁用"),global.Select((c,i)=>SelectorCard(prefix+team.TeamType+"G"+i,camp,c,ch=>global.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),(value,empty)=>{global[i]=value;Refresh();},i<globalEnabled.Count&&globalEnabled[i])).ToArray(),global.Count),
        Styled("card","padding:10px;margin:0 10px 10px 0;gap:10px;",BpTitle("BanNumberControl","Ban位数量控制"),new Text(BpLabel("CurrentBan","当局禁用")),Styled("wrap","gap:0;",currentEnabled.Select((enabled,i)=>CountToggle(enabled,i,v=>currentEnabled[i]=v)).ToArray()),new Text(BpLabel("GlobalBan","全局禁用")),Styled("wrap","gap:0;",globalEnabled.Select((enabled,i)=>CountToggle(enabled,i,v=>globalEnabled[i]=v)).ToArray())));
    }
    async void PickCommit(Camp camp,int index,Character? c,bool empty=false)
    {
      try{
        if(camp==Camp.Sur){if(empty)await selection.CommitEmptySurvivorPickAsync(index,true);else await selection.SelectSurvivorAsync(index,c,true,recordGlobal.Value);}
        else if(empty)await selection.CommitEmptyHunterPickAsync(true);
        else await selection.SelectHunterAsync(c,true,recordGlobal.Value);
        Refresh();if(camp==Camp.Sur&&game.SurPlayerList.All(p=>p.Character!=null))OriginalTourSignal("PickSurvivorSlotsCompleted");
      }catch(Exception ex){Report(ex.Message);}
    }
    async Task SwapPicks(int from,int to){
      try{await selection.SwapSurvivorsAsync(from,to,true);Refresh();}catch(Exception ex){Report(ex.Message);}
    }
    Node PickPage()
    {
      bool Unavailable(Camp camp,int index,Character c){if(allowReselect.Value)return false;var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;var global=camp==Camp.Sur?game.SurTeam.GlobalBannedSurList:game.HunTeam.GlobalBannedHunList;return HasCharacter(current,c)||HasCharacter(global,c)||(camp==Camp.Sur&&game.SurPlayerList.Where((_,i)=>i!=index).Any(p=>p.Character?.ImageFileName==c.ImageFileName));}
      Node RecordPanel(Team team)=>Styled("column","gap:10px;",new Text(AppLocale.Key("Common."+team.TeamType,team.TeamType==TeamType.HomeTeam?"主队":"客队")+": "+team.Name),
         new Text(BpLabel("GlobalBanSurvivor","全局禁用求生者")),Styled("wrap","gap:0;",team.GlobalBannedSurRecordList.Select((c,i)=>SelectorCard(team.TeamType+"RS"+i,Camp.Sur,c,_=>false,(value,empty)=>{team.GlobalBannedSurRecordList[i]=value;Refresh();},true,true)).ToArray()),
         new Text(BpLabel("GlobalBanHunter","全局禁用监管者")),Styled("wrap","gap:0;",team.GlobalBannedHunRecordList.Select((c,i)=>SelectorCard(team.TeamType+"RH"+i,Camp.Hun,c,_=>false,(value,empty)=>{team.GlobalBannedHunRecordList[i]=value;Refresh();},true,true)).ToArray()));
      Node SurSelector(Player p,int i)=>Styled("column","gap:10px;width:234px;flex-shrink:0;margin:0 10px 10px 0;",
         new AwA.FluentUI.TextBox{Id="SurvivorName"+i,Text=p.Member.Name,IsReadOnly=true,PlaceholderText=AppLocale.Key("Team.PlayerName","队员姓名"),Style="width:234px;height:35px;"},
         SelectorCard("pickSur"+i,Camp.Sur,p.Character,c=>Unavailable(Camp.Sur,i,c),(value,empty)=>PickCommit(Camp.Sur,i,value,empty),insidePlayer:true),
         Styled("row","gap:20px;flex-wrap:nowrap;padding-left:5px;",Enumerable.Range(0,4).Where(to=>to!=i).Select(to=>(Node)new AwA.FluentUI.Button((to+1).ToString(),evt=>{_ = SwapPicks(i,to);}){Id=$"SwapSur{i}To{to}",Style="height:31px;min-width:32px;width:32px;padding:0;"}).ToArray()));
      return Styled("wrap","gap:0;align-items:flex-start;margin-top:-10px;",
        TourTarget(Styled("card","width:752px;max-width:100%;padding:10px;gap:10px;margin:0 10px 10px 0;",Styled("row","gap:10px;flex-wrap:nowrap;align-items:center;height:24px;",BpTitle("PickSurvivor","选择求生者"),BpToggle(BpLabel("AllowCharacterReselect","允许角色重选"),allowReselect.Value,v=>allowReselect.Value=v)),Styled("wrap","gap:0;",game.SurPlayerList.Select((p,i)=>SurSelector(p,i)).ToArray())),"SurvivorPickSelectorGroupBorder"),
        Styled("card","width:264px;max-width:100%;padding:10px;gap:10px;margin:0 10px 10px 0;",BpTitle("PickHunter","选择监管者"),SelectorCard("pickHun",Camp.Hun,game.HunPlayer.Character,c=>Unavailable(Camp.Hun,0,c),(value,empty)=>PickCommit(Camp.Hun,0,value,empty))),
        TourTarget(Styled("card","width:752px;max-width:100%;padding:10px;gap:10px;margin:0 10px 10px 0;",Styled("row","gap:10px;flex-wrap:nowrap;align-items:center;height:24px;",BpTitle("GlobalBanRecord","全局禁用记录"),BpToggle(BpLabel("AutoRecord","自动记录"),recordGlobal.Value,v=>recordGlobal.Value=v)),RecordPanel(home),RecordPanel(away)),"GlobalBanRecordPanel"));
    }
}



