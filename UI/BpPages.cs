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
    Node MapPage()
    {
        Team operatorTeam=mapTeam.Value==0?home:away;
        return Box("column",Tx("地图BP","heading"),
            Row(Tx("操作方："),Btn(home.Name,()=>mapTeam.Value=0,mapTeam.Value==0?"btn btn-primary":"btn"),Btn(away.Name,()=>mapTeam.Value=1,mapTeam.Value==1?"btn btn-primary":"btn"),
                Btn("重置地图BP",()=>Confirm("重置地图BP","清除本局所有地图选禁及全局禁用。",()=>{game.ResetMapBp();Refresh();}))),
            Card("当前地图",Row(Tx(game.PickedMap is {} m?MapNames[(int)m]:"尚未选择"),Btn("取消选择",()=>{game.PickMap(null,operatorTeam);game.PickedMap=null;Refresh();}))),
            Box("wrap",game.MapV2Dictionary.Values.Select(m=>Box("card",Pic(m.ImageSource?.FilePath,186,104,"cover"),
                Tx(m.MapName is {} n?MapNames[(int)n]:"未知地图","title"),
                Tx(m.IsGloballyDisabled?"全局禁用":m.IsPicked?"已选用":m.IsBanned?"已禁用":"可用","subtitle"),
                Tx(m.OperationTeam?.Name??""),
                Row(Btn("选择",()=>{if(!m.CanBePicked)return;game.PickMap(m.MapName,operatorTeam);game.PickedMap=m.MapName;Refresh();}),Btn(m.IsBanned?"取消禁用":"禁用",()=>{if(m.IsBanned){m.IsBanned=false;m.OperationTeam=null;}else if(m.CanBeBanned){m.IsBanned=true;m.OperationTeam=operatorTeam;}Refresh();})),
                Row(Btn(m.IsGloballyDisabled?"取消全局禁用":"全局禁用",()=>{if(m.CanBeGloballyDisabled){m.IsGloballyDisabled=!m.IsGloballyDisabled;if(m.IsGloballyDisabled){m.IsBanned=false;m.OperationTeam=null;}Refresh();}}),Btn(m.IsBreathing?"取消高亮":"高亮",()=>{m.IsBreathing=!m.IsBreathing;Refresh();})),
                m.IsPicked?Row(Btn("换边",()=>{game.Swap();Refresh();}),Btn("显示/隐藏阵营",()=>{m.IsCampVisible=!m.IsCampVisible;Refresh();})):Tx(""))).ToArray()));
    }
    Node CharacterTile(Character c,Action chosen,bool unavailable)
    {
        return new Div{Class="character-tile "+(unavailable?"unavailable":""),OnClick=_=>{if(!unavailable)chosen();},Children=[Pic(c.HeaderImage?.FilePath,66,66),Tx(c.Name),unavailable?Tx("不可用","subtitle"):Tx("")]};
    }
    Character[] FindCharacters(Camp camp)=>characters.Values.Where(c=>c.Camp==camp&&(string.IsNullOrWhiteSpace(bpSearch.Value)||
        c.Name.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.FullSpell.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase)||c.Abbrev.Contains(bpSearch.Value,StringComparison.OrdinalIgnoreCase))).ToArray();
    static bool HasCharacter(IEnumerable<Character?> list,Character c)=>list.Any(v=>v?.ImageFileName==c.ImageFileName);
    void BanCommit(Camp camp,int slot,Character? c,bool empty=false)
    {
        var list=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
        var states=camp==Camp.Sur?game.BpSlotCommitState.SurvivorBans:game.BpSlotCommitState.HunterBans;
        if(slot<0||slot>=list.Count)return;
        list[slot]=c;states[slot]=c is not null?BpSlotCommitState.CommittedCharacter:empty?BpSlotCommitState.CommittedEmpty:BpSlotCommitState.Pending;Refresh();
    }
    Node BanPage(Camp camp)
    {
        var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
        var team=camp==Camp.Sur?game.SurTeam:game.HunTeam;
        var records=camp==Camp.Sur?team.GlobalBannedSurRecordList:team.GlobalBannedHunRecordList;
        var global=camp==Camp.Sur?team.GlobalBannedSurList:team.GlobalBannedHunList;
        var slots=globalBanView.Value?records:current;
        var index=Math.Clamp(bpSlot.Value,0,slots.Count-1);
        void Commit(Character? c,bool empty=false){if(globalBanView.Value){records[index]=c;team.UpdateGlobalBanFromRecord();Refresh();}else BanCommit(camp,index,c,empty);}
        return Box("column",Tx(camp==Camp.Sur?"禁用求生者":"禁用监管者","heading"),
          Row(Tx("当前操作："+team.Name),Btn("本局禁用",()=>{globalBanView.Value=false;bpSlot.Value=0;},!globalBanView.Value?"btn btn-primary":"btn"),Btn("全局禁用记录",()=>{globalBanView.Value=true;bpSlot.Value=0;},globalBanView.Value?"btn btn-primary":"btn")),
          Card("禁选槽位",Box("wrap",slots.Select((c,i)=>new Div{Class=i==index?"character-slot selected":"character-slot",OnClick=_=>bpSlot.Value=i,Children=[Pic(c?.HeaderImage?.FilePath,72,72),Tx((i+1)+". "+(c?.Name??"未提交"))]}).ToArray()),
          Row(Btn("清除槽位",()=>Commit(null)),Btn("确认空禁用",()=>Commit(null,true)),Btn("清空全部",()=>Confirm("清空禁用记录","是否清除当前列表？",()=>{for(int i=0;i<slots.Count;i++){if(globalBanView.Value)slots[i]=null;else BanCommit(camp,i,null);}team.UpdateGlobalBanFromRecord();Refresh();})))),
          Card("角色列表",Row(Field(bpSearch.Value,s=>bpSearch.Value=s,"width:240px;"),Btn("清空搜索",()=>bpSearch.Value=""),Btn(showUnavailable.Value?"隐藏不可用":"显示不可用",()=>showUnavailable.Value=!showUnavailable.Value)),
          Box("wrap",FindCharacters(camp).Where(c=>showUnavailable.Value||globalBanView.Value||!HasCharacter(global,c)).Select(c=>CharacterTile(c,()=>Commit(c),!globalBanView.Value&&(HasCharacter(global,c)||current.Where((_,i)=>i!=index).Any(x=>x?.ImageFileName==c.ImageFileName)))).ToArray())));
    }
    void PickCommit(Camp camp,int index,Character? c,bool empty=false)
    {
       var state=c is not null?BpSlotCommitState.CommittedCharacter:empty?BpSlotCommitState.CommittedEmpty:BpSlotCommitState.Pending;
       if(camp==Camp.Sur){game.SurPlayerList[index].Character=c;game.BpSlotCommitState.SurvivorPicks[index]=state;}
       else{game.HunPlayer.Character=c;game.BpSlotCommitState.HunterPick=state;}
       if(recordGlobal.Value&&(int)game.GameProgress>=0&&(int)game.GameProgress<(int)GameProgress.Game4FirstHalf){
          if(camp==Camp.Sur)game.SurTeam.GlobalBannedSurRecordList[(int)game.GameProgress/2*4+index]=c;
          else game.HunTeam.GlobalBannedHunRecordList[(int)game.GameProgress/2]=c;
       }
       Refresh();
    }
    Node PickPage()
    {
       var camp=pickCamp.Value==0?Camp.Sur:Camp.Hun;
       var index=Math.Clamp(bpSlot.Value,0,3);
       var players=camp==Camp.Sur?game.SurPlayerList.ToArray():new[]{game.HunPlayer};
       if(camp==Camp.Hun)index=0;
       var current=camp==Camp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
       var global=camp==Camp.Sur?game.SurTeam.GlobalBannedSurList:game.HunTeam.GlobalBannedHunList;
       bool Unavailable(Character c)=>(!allowReselect.Value&&(HasCharacter(current,c)||HasCharacter(global,c)||players.Where((_,i)=>i!=index).Any(p=>p.Character?.ImageFileName==c.ImageFileName)));
       return Box("column",Tx("选择角色","heading"),
          Row(Btn("求生者",()=>{pickCamp.Value=0;bpSlot.Value=0;},camp==Camp.Sur?"btn btn-primary":"btn"),Btn("监管者",()=>{pickCamp.Value=1;bpSlot.Value=0;},camp==Camp.Hun?"btn btn-primary":"btn"),
              Btn(allowReselect.Value?"允许重选 ✓":"允许重选",()=>allowReselect.Value=!allowReselect.Value),Btn(recordGlobal.Value?"记录全局禁用 ✓":"记录全局禁用",()=>recordGlobal.Value=!recordGlobal.Value)),
          Card("上场选手",Box("wrap",players.Select((p,i)=>new Div{Class=i==index?"character-slot selected":"character-slot",OnClick=_=>bpSlot.Value=i,Children=[Pic(p.PictureShown?.FilePath,100,126),Tx(p.Member.Name),Tx(p.Character?.Name??"未选择")]}).ToArray()),
              Row(Btn("清除角色",()=>PickCommit(camp,index,null)),Btn("确认空选择",()=>PickCommit(camp,index,null,true)),
              Btn("交换求生者位置",()=>{if(camp!=Camp.Sur)return;var from=index;ShowModal(()=>Box("column",Tx("选择交换的目标槽位"),Row(Enumerable.Range(0,4).Select(i=>Btn((i+1).ToString(),()=>{game.SwapCharactersInPlayers(from,i);(game.BpSlotCommitState.SurvivorPicks[from],game.BpSlotCommitState.SurvivorPicks[i])=(game.BpSlotCommitState.SurvivorPicks[i],game.BpSlotCommitState.SurvivorPicks[from]);CloseModal();Refresh();})).ToArray())));}))),
          Card("角色库",Row(Field(bpSearch.Value,s=>bpSearch.Value=s,"width:240px;"),Btn("清空搜索",()=>bpSearch.Value=""),Btn(showUnavailable.Value?"隐藏不可用":"显示不可用",()=>showUnavailable.Value=!showUnavailable.Value)),
            Box("wrap",FindCharacters(camp).Where(c=>showUnavailable.Value||!Unavailable(c)).Select(c=>CharacterTile(c,()=>PickCommit(camp,index,c),Unavailable(c))).ToArray())));
    }
}
