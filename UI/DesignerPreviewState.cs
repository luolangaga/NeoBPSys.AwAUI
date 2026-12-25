// Derived from original GPL-3.0 DesignerPreviewSharedDataService (27d200c).
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed class DesignerPreviewState
 {
  public Team Home{get;}
  public Team Away{get;}
  public Game Game{get;}
  public DesignerPreviewState(string assetRoot){
   var iconPath=Path.Combine(assetRoot,"icon.png");var icon=File.Exists(iconPath)?new AssetImage(iconPath):null;
   var survivor=new Character("幸运儿",Camp.Sur,"幸运儿.png");var hunter=new Character("厂长",Camp.Hun,"厂长.png");
   Home=CreateTeam(Camp.Sur,TeamType.HomeTeam,"HomeTeam",icon,1);Away=CreateTeam(Camp.Hun,TeamType.AwayTeam,"AwayTeam",icon,5);
   Game=new Game(Home,Away,GameProgress.Game1FirstHalf,pickedMap:Map.EversleepingTown,bannedMap:Map.TheRedChurch);
   foreach(var player in Game.SurPlayerList){player.Character=survivor;player.Talent=new Talent{BorrowedTime=true,FlywheelEffect=true};player.Data=ZeroData();}
   Game.HunPlayer.Character=hunter;Game.HunPlayer.Talent=new Talent{Detention=true,TrumpCard=true};Game.HunPlayer.Trait=new Trait(TraitType.Blink);Game.HunPlayer.Data=ZeroData();
   void Fill(System.Collections.ObjectModel.ObservableCollection<Character?> list,Character value){for(int i=0;i<list.Count;i++)list[i]=value;}
   Fill(Game.CurrentSurBannedList,survivor);Fill(Game.CurrentHunBannedList,hunter);Fill(Home.GlobalBannedSurList,survivor);Fill(Home.GlobalBannedHunList,hunter);Fill(Away.GlobalBannedSurList,survivor);Fill(Away.GlobalBannedHunList,hunter);
   Game.MapV2Dictionary[Map.EversleepingTown.ToString()].IsPicked=true;Game.MapV2Dictionary[Map.EversleepingTown.ToString()].OperationTeam=Home;Game.MapV2Dictionary[Map.TheRedChurch.ToString()].IsBanned=true;
   FillPreviewMatchScore(Game.MatchScore);Game.MatchScore.RefreshCurrentDisplay(Game.GameProgress,Game.SurTeam.TeamType,Game.HunTeam.TeamType,false);
  }
  static Team CreateTeam(Camp camp,TeamType type,string name,AssetImage? logo,int first){
   var t=new Team(camp,type){Name=name,Logo=logo};
   if(camp==Camp.Sur){for(int i=0;i<4;i++){var m=t.SurMemberList[i];m.Name=$"Player {first+i}";m.IsOnField=true;t.MemberOnField(m);}}
   else{var m=t.HunMemberList[0];m.Name=$"Player {first}";m.IsOnField=true;t.MemberOnField(m);}return t;
  }
  static PlayerData ZeroData()=>new(){DecodingProgress="0",PalletStrikes="0",Rescues="0",Heals="0",ContainmentTime="0",RemainingCipher="0",PalletsDestroyed="0",SurvivorHits="0",TerrorShocks="0",Knockdowns="0"};
    private static void FillPreviewMatchScore(MatchScoreState matchScore)
    {
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(1, ScoreGameKind.Normal),
            GameResult.Escape3,
            TeamType.HomeTeam,
            TeamType.AwayTeam,
            GameResult.Out3,
            TeamType.HomeTeam,
            TeamType.AwayTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(2, ScoreGameKind.Normal),
            GameResult.Out4,
            TeamType.AwayTeam,
            TeamType.HomeTeam,
            GameResult.Tie,
            TeamType.AwayTeam,
            TeamType.HomeTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(3, ScoreGameKind.Normal),
            GameResult.Escape4,
            TeamType.HomeTeam,
            TeamType.AwayTeam,
            GameResult.Escape3,
            TeamType.HomeTeam,
            TeamType.AwayTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(3, ScoreGameKind.Overtime),
            GameResult.Escape3,
            TeamType.HomeTeam,
            TeamType.AwayTeam,
            GameResult.Out3,
            TeamType.HomeTeam,
            TeamType.AwayTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(4, ScoreGameKind.Normal),
            GameResult.Escape3,
            TeamType.AwayTeam,
            TeamType.HomeTeam,
            GameResult.Out3,
            TeamType.AwayTeam,
            TeamType.HomeTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(5, ScoreGameKind.Normal),
            GameResult.Tie,
            TeamType.HomeTeam,
            TeamType.AwayTeam,
            GameResult.Out4,
            TeamType.HomeTeam,
            TeamType.AwayTeam);
        SetPreviewGame(
            matchScore,
            new ScoreGameKey(5, ScoreGameKind.Overtime),
            GameResult.Escape3,
            TeamType.HomeTeam,
            TeamType.AwayTeam,
            GameResult.Out4,
            TeamType.HomeTeam,
            TeamType.AwayTeam);

        matchScore.Recalculate(isBo3Mode: false);
    }

    private static void SetPreviewGame(
        MatchScoreState matchScore,
        ScoreGameKey key,
        GameResult firstHalfResult,
        TeamType firstHalfSurTeamType,
        TeamType firstHalfHunTeamType,
        GameResult secondHalfResult,
        TeamType secondHalfSurTeamType,
        TeamType secondHalfHunTeamType)
    {
        var game = matchScore.Games.FirstOrDefault(item => item.Key == key);
        if (game is null)
        {
            return;
        }

        SetPreviewHalf(game.FirstHalf, firstHalfResult, firstHalfSurTeamType, firstHalfHunTeamType);
        SetPreviewHalf(game.SecondHalf, secondHalfResult, secondHalfSurTeamType, secondHalfHunTeamType);
    }

    private static void SetPreviewHalf(
        ScoreHalf half,
        GameResult result,
        TeamType surTeamType,
        TeamType hunTeamType)
    {
        half.Result = result;
        half.SurTeamTypeWhenRecorded = surTeamType;
        half.HunTeamTypeWhenRecorded = hunTeamType;
    }


 }
}
