using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 FrontedScoreCell? ResolveFrontedScore(string teamType,string cellId,Game? preview=null)
 {
  var game=preview??this.game;
  if(!Enum.TryParse<TeamType>(teamType,out var team))return null;
  if(!cellId.StartsWith("Game",StringComparison.Ordinal))return null;
  int end=4;while(end<cellId.Length&&char.IsAsciiDigit(cellId[end]))end++;
  if(!int.TryParse(cellId.AsSpan(4,end-4),out int no))return null;
  var suffix=cellId[end..];var kind=suffix.StartsWith("Overtime",StringComparison.Ordinal)?ScoreGameKind.Overtime:ScoreGameKind.Normal;
  if(kind==ScoreGameKind.Overtime)suffix=suffix[8..];
  if(!Enum.TryParse<ScoreHalfKind>(suffix,out var halfKind))return null;
  var key=new ScoreGameKey(no,kind);
  if(game.GameProgress==GameProgress.Free)
  {
   var half=game.MatchScore.FreeScore.GetGlobalHalf(key,halfKind);
   if(half is null||!half.IsCompleted)return new("-",null);
   var score=team==TeamType.HomeTeam?half.HomeMinorScore:half.AwayMinorScore;
   var camp=team==TeamType.HomeTeam?half.HomeCamp:half.AwayCamp;
   return new(score.ToString(CultureInfo.InvariantCulture),camp.ToString());
  }
  var scoreGame=game.MatchScore.Games.FirstOrDefault(g=>g.Key==key);
  var recorded=halfKind==ScoreHalfKind.FirstHalf?scoreGame?.FirstHalf:scoreGame?.SecondHalf;
  if(recorded?.Result is null)return new("-",null);
  var text=(team==TeamType.HomeTeam?recorded.HomeMinorScore:recorded.AwayMinorScore)?.ToString(CultureInfo.InvariantCulture)??"-";
  string? side=recorded.SurTeamTypeWhenRecorded==team?"Sur":recorded.HunTeamTypeWhenRecorded==team?"Hun":null;
  return new(text,side);
 }
 IReadOnlyList<FrontedImage> ResolveFrontedTalent(string kind,int playerIndex,Game? preview=null)
 {
  var game=preview??this.game;
  Player? player=kind=="SurvivorTalent"?(playerIndex>=0&&playerIndex<game.SurPlayerList.Count?game.SurPlayerList[playerIndex]:null):game.HunPlayer;
  if(player is null)return [];
  var result=new List<FrontedImage>();
  void Append(AssetImage? image){if(image is not null)result.Add(new(image.FilePath,image.Grayscale,image.OverlayPath));}
  if(kind=="HunterTrait"){if(preview is not null||MatchTraitVisible)Append(ImageHelper.GetTraitImageSource(player.Trait.TraitName,false));return result;}
  var t=player.Talent;bool sur=kind=="SurvivorTalent";
  var list=sur?new (string,bool)[]{(nameof(t.BorrowedTime),t.BorrowedTime),(nameof(t.TideTurner),t.TideTurner),(nameof(t.FlywheelEffect),t.FlywheelEffect),(nameof(t.KneeJerkReflex),t.KneeJerkReflex)}:
   new (string,bool)[]{(nameof(t.TrumpCard),t.TrumpCard),(nameof(t.Detention),t.Detention),(nameof(t.ConfinedSpace),t.ConfinedSpace),(nameof(t.Insolence),t.Insolence)};
  foreach(var (name,value) in list)if(value)Append(ImageHelper.GetTalentImageSource(sur?Camp.Sur:Camp.Hun,name,false));
  return result;
 }
}


