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
    readonly State<int> mapBanTeam=new(0);
    Node MapPage()
    {
      string MapLabel(MapV2 m)=>m.MapName is {} n?MapNames[(int)n]:"未选择";
      Team TeamFrom(int index)=>index==0?home:away;
      var maps=new[]{new MapV2(null)}.Concat(game.MapV2Dictionary.Values).ToArray();
      Node TeamSelector(State<int> state)=>new AwA.FluentUI.ComboBox(home.Name,away.Name){Style="width:180px;",SelectedIndex=state.Value,SelectedIndexChanged=i=>{if(i>=0&&i<=1)state.Value=i;}};
      void SetMap(MapV2 map){if(!map.CanBePicked)return;game.PickMap(map.MapName,TeamFrom(mapTeam.Value));game.PickedMap=map.MapName;Refresh();}
      void BanMap(MapV2 map,bool value){if(!map.CanBeBanned&&value)return;map.IsBanned=value;map.OperationTeam=value?TeamFrom(mapBanTeam.Value):null;Refresh();}
      Node MapBanButton(MapV2 map,bool global=false)=>new AwA.FluentUI.ToggleButton{
         IsChecked=global?map.IsGloballyDisabled:map.IsBanned,IsEnabled=global?map.CanBeGloballyDisabled:map.CanBeBanned,Style="margin:0 10px 10px 0;",
         Children=[Box("column",Pic(map.ImageSource?.FilePath,276,73,"cover"),Tx(MapLabel(map)))],
         IsCheckedChanged=v=>{if(global){if(!map.CanBeGloballyDisabled)return;map.IsGloballyDisabled=v==true;if(map.IsGloballyDisabled){map.IsBanned=false;map.OperationTeam=null;}Refresh();}else BanMap(map,v==true);}
      };
      return Box("column",
        Card("地图BP",Row(new AwA.FluentUI.ToggleSwitch{Header="显示选图边框",IsOn=shared.IsMapV2Breathing,IsOnChanged=v=>{shared.IsMapV2Breathing=v;Refresh();}},
          new AwA.FluentUI.ToggleSwitch{Header="显示阵营",IsOn=shared.IsMapV2CampVisible,IsOnChanged=v=>{shared.IsMapV2CampVisible=v;Refresh();}},
          Btn("重置地图BP",()=>Confirm("重置地图BP","是否清除选图、禁图及全局禁用？",()=>{game.ResetMapBp();Refresh();})))),
        Card("选择地图",Row(Tx("操作队伍"),TeamSelector(mapTeam)),new AwA.FluentUI.ComboBox{
           ItemsSource=maps,Style="width:400px;",SelectedIndex=Array.FindIndex(maps,m=>m.MapName==game.PickedMap),IsItemEnabled=obj=>obj is MapV2 m&&m.CanBePicked,ItemText=obj=>obj is MapV2 m?MapLabel(m):"",
           ItemTemplate=obj=>obj is MapV2 m?Row(Pic(m.ImageSource?.FilePath,200,53,"cover"),Tx(MapLabel(m))):Tx(""),
           SelectionChanged=obj=>{if(obj is MapV2 m)SetMap(m);}
        }),
        Card("禁用地图",Row(Btn("全局禁用地图",()=>ShowModal(()=>Box("column",Tx("全局禁用地图","heading"),Box("wrap",game.MapV2Dictionary.Values.Select(m=>MapBanButton(m,true)).ToArray()),Btn("关闭",CloseModal)))),Tx("操作队伍"),TeamSelector(mapBanTeam)),
           Box("wrap",game.MapV2Dictionary.Values.Select(m=>MapBanButton(m,false)).ToArray())));
    }
    Node CharacterTile(Character c,Action chosen,bool unavailable)
    {
        return new Div{Class="character-tile "+(unavailable?"unavailable":""),OnClick=_=>{if(!unavailable)chosen();},Children=[Pic(c.HeaderImage?.FilePath,66,66),Tx(c.Name),unavailable?Tx("不可用","subtitle"):Tx("")]};
    }
    Character[] FindCharacters(Camp camp)=>characters.Values.Where(c=>c.Camp==camp&&(string.IsNullOrWhiteSpace(bpSearch.Value)||
        (c.Name??"").Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.FullSpell.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.Abbrev.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase))).ToArray();
    static bool HasCharacter(IEnumerable<Character?> list,Character c)=>list.Any(v=>v?.ImageFileName==c.ImageFileName);
    async void BanCommit(Camp camp,int slot,Character? c,bool empty=false)
    {
      try{if(empty)await selection.CommitEmptyBanAsync(camp,slot,false);else await selection.BanCharacterAsync(camp,slot,c,false);Refresh();}
      catch(Exception ex){Report(ex.Message);}
    }
    sealed class SelectorDraft { public string Text=""; public Character? Candidate; public Character? LastCommitted; public string? Error; }
    readonly Dictionary<string,SelectorDraft> selectorDrafts=new(StringComparer.Ordinal);
    Node SelectorCard(string key,Camp camp,Character? selected,Func<Character,bool> disabled,Action<Character?,bool> commit,bool active=true,bool simple=false)
    {
      string draftKey=game.Guid.ToString("N")+":"+key;
      if(!selectorDrafts.TryGetValue(draftKey,out var draft)){draft=new(){Candidate=selected,LastCommitted=selected,Text=selected?.Name??""};selectorDrafts[draftKey]=draft;}else if(!ReferenceEquals(draft.LastCommitted,selected)){draft.LastCommitted=selected;draft.Candidate=selected;draft.Text=selected?.Name??"";draft.Error=null;}
      void Commit(){if(string.IsNullOrWhiteSpace(draft.Text)){commit(null,true);draft.Candidate=null;draft.Error=null;Refresh();return;}
        var candidate=draft.Candidate?.Name==draft.Text?draft.Candidate:selection.ResolveCharacter(draft.Text,camp);
        if(candidate==null||disabled(candidate)){draft.Error="未找到可用角色";Refresh();return;}
        draft.Candidate=candidate;draft.Text=candidate.Name;draft.Error=null;commit(candidate,false);Refresh();}
      var items=characters.Values.Where(c=>c.Camp==camp).ToArray(); 
      var combo=new AwA.FluentUI.ComboBox{
         ItemsSource=items,Style="width:150px;height:35px;",IsEditable=true,IsEnabled=active,MaxDropDownHeight=200,
         ItemText=obj=>(obj as Character)?.Name,ItemTemplate=obj=>obj is Character c?Row(Pic(c.HeaderImage?.FilePath,26,26),Tx(c.Name)):Tx(""),
         IsItemEnabled=obj=>obj is Character c&&!disabled(c),
         ItemFilter=(obj,text)=>obj is Character c&&(c.Name.Contains(text,StringComparison.OrdinalIgnoreCase)||c.FullSpell.Contains(text,StringComparison.OrdinalIgnoreCase)||c.Abbrev.Contains(text,StringComparison.OrdinalIgnoreCase)),
         Text=draft.Text,TextChanged=text=>{draft.Text=text;draft.Candidate=null;draft.Error=null;},
         SelectionChanged=obj=>{if(obj is Character c){draft.Candidate=c;draft.Text=c.Name;draft.Error=null;if(simple)Commit();else Refresh();}else if(simple&&string.IsNullOrWhiteSpace(draft.Text)){commit(null,true);Refresh();}}
      };
      Node body=simple?combo:Row(Box("column",combo,Pic((draft.Candidate??selected)?.HeaderImage?.FilePath,100,100,"cover")),new AwA.FluentUI.Button("✓ 确认",_=>Commit()){IsEnabled=active,Style="align-self:flex-start;margin-left:2px;"});
      return new Div{Key=draftKey,Style="display:flex;flex-direction:column;gap:2px;margin:0 10px 10px 0;",Children=[new Text(draft.Error??" "){Style="font-size:11px;color:#d3a900;height:13px;"},body]};
    }
    Node BanPage(Camp camp)
    {
      var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
      var currentEnabled=camp==Camp.Sur?shared.CanCurrentSurBannedList:shared.CanCurrentHunBannedList;
      var team=camp==Camp.Sur?game.SurTeam:game.HunTeam;
      var global=camp==Camp.Sur?team.GlobalBannedSurList:team.GlobalBannedHunList;
      var globalEnabled=camp==Camp.Sur?shared.CanGlobalSurBannedList:shared.CanGlobalHunBannedList;
      string prefix=camp.ToString();
      return Box("wrap",
        Card("本局禁选",Box("wrap",current.Select((c,i)=>SelectorCard(prefix+"C"+i,camp,c,ch=>HasCharacter(global,ch)||current.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),(value,empty)=>BanCommit(camp,i,value,empty),i<currentEnabled.Count&&currentEnabled[i])).ToArray())),
        Card("全局禁选",Box("wrap",global.Select((c,i)=>SelectorCard(prefix+"G"+i,camp,c,ch=>global.Where((_,j)=>i!=j).Any(x=>x?.ImageFileName==ch.ImageFileName),(value,empty)=>{global[i]=value;Refresh();},i<globalEnabled.Count&&globalEnabled[i])).ToArray())),
        Card("禁选数量控制",Tx("本局禁选"),Box("wrap",currentEnabled.Select((enabled,i)=>Row(new AwA.FluentUI.ToggleSwitch{IsOn=enabled,OnContent="",OffContent="",IsOnChanged=v=>{currentEnabled[i]=v;Refresh();}},Tx((i+1).ToString()))).ToArray()),
          Tx("全局禁选"),Box("wrap",globalEnabled.Select((enabled,i)=>Row(new AwA.FluentUI.ToggleSwitch{IsOn=enabled,OnContent="",OffContent="",IsOnChanged=v=>{globalEnabled[i]=v;Refresh();}},Tx((i+1).ToString()))).ToArray())));
    }
    async void PickCommit(Camp camp,int index,Character? c,bool empty=false)
    {
      try{
        bool hadOld=(camp==Camp.Sur?game.SurPlayerList[index].Character:game.HunPlayer.Character)!=null;
        if(camp==Camp.Sur){if(empty)await selection.CommitEmptySurvivorPickAsync(index,false);else await selection.SelectSurvivorAsync(index,c,false,recordGlobal.Value);}
        else if(empty)await selection.CommitEmptyHunterPickAsync(false);
        else await selection.SelectHunterAsync(c,false,recordGlobal.Value);
        PublishBehavior("Selection.CharacterPick",new Dictionary<string,object?>{["Camp"]=camp.ToString(),["PlayerIndex"]=camp==Camp.Sur?index:-1,["HasOldCharacter"]=hadOld});
        Refresh();
      }catch(Exception ex){Report(ex.Message);}
    }
    async Task SwapPicks(int from,int to){
      try{await selection.SwapSurvivorsAsync(from,to,false);PublishBehavior("Selection.CharacterSwap",new Dictionary<string,object?>{["Camp"]="Sur",["SourceIndex"]=from,["TargetIndex"]=to});CloseModal();Refresh();}catch(Exception ex){Report(ex.Message);}
    }
    Node PickPage()
    {
      bool Unavailable(Camp camp,int index,Character c){if(allowReselect.Value)return false;var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;var global=camp==Camp.Sur?game.SurTeam.GlobalBannedSurList:game.HunTeam.GlobalBannedHunList;return HasCharacter(current,c)||HasCharacter(global,c)||(camp==Camp.Sur&&game.SurPlayerList.Where((_,i)=>i!=index).Any(p=>p.Character?.ImageFileName==c.ImageFileName));}
      Node RecordPanel(Team team)=>Box("column",Tx(team.Name,"title"),Tx("全局禁用求生者"),Box("wrap",team.GlobalBannedSurRecordList.Select((c,i)=>SelectorCard(team.TeamType+"RS"+i,Camp.Sur,c,_=>false,(value,empty)=>{team.GlobalBannedSurRecordList[i]=value;Refresh();},true,true)).ToArray()),
         Tx("全局禁用监管者"),Box("wrap",team.GlobalBannedHunRecordList.Select((c,i)=>SelectorCard(team.TeamType+"RH"+i,Camp.Hun,c,_=>false,(value,empty)=>{team.GlobalBannedHunRecordList[i]=value;Refresh();},true,true)).ToArray()));
      void ShowSwap(int from)
      {
         var targets=Enumerable.Range(0,4).Select(to=>Btn((to+1).ToString(),()=>_ = SwapPicks(from,to))).ToArray();
         ShowModal(()=>Box("column",Tx("请选择目标位置"),Row(targets)));
      }
      Node SurSelector(Player p,int i)=>Box("column",Tx(p.Member.Name),
         SelectorCard("pickSur"+i,Camp.Sur,p.Character,c=>Unavailable(Camp.Sur,i,c),(value,empty)=>PickCommit(Camp.Sur,i,value,empty)),Btn("交换位置",()=>ShowSwap(i)));
      return Box("wrap",
        Card("选择求生者",new AwA.FluentUI.CheckBox{Content="允许角色重选",IsChecked=allowReselect.Value,IsCheckedChanged=v=>allowReselect.Value=v==true},
          Box("wrap",game.SurPlayerList.Select((p,i)=>SurSelector(p,i)).ToArray())),
        Card("选择监管者",Tx(game.HunPlayer.Member.Name),SelectorCard("pickHun",Camp.Hun,game.HunPlayer.Character,c=>Unavailable(Camp.Hun,0,c),(value,empty)=>PickCommit(Camp.Hun,0,value,empty))),
        Card("全局禁用记录",new AwA.FluentUI.CheckBox{Content="自动记录",IsChecked=recordGlobal.Value,IsCheckedChanged=v=>recordGlobal.Value=v==true},RecordPanel(home),RecordPanel(away)));
    }
}


