using neo_bpsys_wpf.Tests.Models;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Helpers;
using Xunit;
using neo_bpsys_wpf.Core.Services;
var t = new ScoreSystemModelTest();
int pass=0,fail=0;
void Run(string name,Action action) { try { action(); Console.WriteLine($"PASS {name}"); pass++; } catch(Exception ex) { Console.WriteLine($"FAIL {name}: {ex}"); fail++; } }
foreach(var arr in ScoreSystemModelTest.MinorScoreCases){Run("MinorScore "+arr[0],()=>t.ScoreHalfMapsGameResultToSurAndHunMinorScore((GameResult)arr[0],(int)arr[1],(int)arr[2]));}
Run(nameof(t.ScoreHalfMapsRecordedSurAndHunTeamTypesToHomeAndAway),t.ScoreHalfMapsRecordedSurAndHunTeamTypesToHomeAndAway);
Run(nameof(t.ScoreHalfWithoutResultDoesNotCalculate),t.ScoreHalfWithoutResultDoesNotCalculate);
Run(nameof(t.ScoreGameDerivesMinorScoreAndMajorResult),t.ScoreGameDerivesMinorScoreAndMajorResult);
Run(nameof(t.MatchScoreStateCreateDefaultCreatesExpectedScoreGames),t.MatchScoreStateCreateDefaultCreatesExpectedScoreGames);
Run(nameof(t.MatchScoreStateMapsGameProgressExplicitly),t.MatchScoreStateMapsGameProgressExplicitly);
Run(nameof(t.Bo3RecalculateIncludesGame3Overtime),t.Bo3RecalculateIncludesGame3Overtime);
Run(nameof(t.Bo3RecalculateExcludesBo5OnlyGames),t.Bo3RecalculateExcludesBo5OnlyGames);
Run(nameof(t.Bo5RecalculateIncludesGame5Overtime),t.Bo5RecalculateIncludesGame5Overtime);
Run(nameof(t.Bo5RecalculateExcludesGame3Overtime),t.Bo5RecalculateExcludesGame3Overtime);
Run(nameof(t.SwitchingBo5ToBo3RecalculatesTotals),t.SwitchingBo5ToBo3RecalculatesTotals);
Run(nameof(t.SwitchingBo3ToBo5RecalculatesTotals),t.SwitchingBo3ToBo5RecalculatesTotals);
Run(nameof(t.CurrentCampTotalMinorScoresFollowCurrentTeamMapping),t.CurrentCampTotalMinorScoresFollowCurrentTeamMapping);
Run(nameof(t.FreeProgressDoesNotLeaveStaleTotals),t.FreeProgressDoesNotLeaveStaleTotals);
Run(nameof(t.GameConstructedWithoutMatchScoreGetsDefaultMatchScore),t.GameConstructedWithoutMatchScoreGetsDefaultMatchScore);
Run(nameof(t.FreeGameInitializesAndTracksFreeDerivedDisplayWithoutService),t.FreeGameInitializesAndTracksFreeDerivedDisplayWithoutService);
Run(nameof(t.GameDeserializesFromJsonWithoutMatchScore),t.GameDeserializesFromJsonWithoutMatchScore);
Run(nameof(t.GameDeserializesFromJsonWithMatchScoreRoundData),t.GameDeserializesFromJsonWithMatchScoreRoundData);
Run(nameof(t.MatchScoreStateDeserializesOldJsonWithoutFreeScoreAsEmptyState),t.MatchScoreStateDeserializesOldJsonWithoutFreeScoreAsEmptyState);
Run(nameof(t.FreeScoreRoundTripsWithNegativeAndIndependentGlobalValues),t.FreeScoreRoundTripsWithNegativeAndIndependentGlobalValues);
Run(nameof(t.MatchScoreStateCloneCreatesIndependentMutableCopy),t.MatchScoreStateCloneCreatesIndependentMutableCopy);

Run("Original Team JSON color normalized and roster restored",()=>{
    var team=GameJson.ReadTeam("""{"Name":"Old","ImageUri":"","ColorHex":"#80abcdef"}""");
    Assert.Equal("#80ABCDEF",team.ColorHex);
    team.SurMemberList[0].Name="Fixture";
    team.SurMemberList[0].IsOnField = true;
    team.MemberOnField(team.SurMemberList[0]);
    var copy=GameJson.ReadTeam(GameJson.WriteTeam(team));
    Assert.Equal("Fixture",copy.SurMemberOnFieldCollection[0]?.Name);
    Assert.Equal("#80ABCDEF",copy.ColorHex);
});
Run("Map pick disable exclusivity and reset",()=>{
    var game=new Game(new Team(Camp.Sur,TeamType.HomeTeam),new Team(Camp.Hun,TeamType.AwayTeam),GameProgress.Free);
    var a=game.MapV2Dictionary.Values.First();
    var b=game.MapV2Dictionary.Values.Skip(1).First();
    game.PickMap(a.MapName,game.SurTeam); Assert.True(a.IsPicked);
    game.PickMap(b.MapName,game.HunTeam); Assert.False(a.IsPicked); Assert.True(b.IsPicked);
    b.IsGloballyDisabled=true; Assert.False(b.CanBePicked);
    game.ResetMapBp(); Assert.False(b.IsPicked); Assert.False(b.IsGloballyDisabled);
});
Run("BP commit state resets on next game progress",()=>{
    var game=new Game(new Team(Camp.Sur,TeamType.HomeTeam),new Team(Camp.Hun,TeamType.AwayTeam),GameProgress.Game1FirstHalf);
    game.BpSlotCommitState.SurvivorBans[0]=BpSlotCommitState.CommittedCharacter;
    game.GameProgress=GameProgress.Game1SecondHalf;
    Assert.Equal(BpSlotCommitState.Pending,game.BpSlotCommitState.SurvivorBans[0]);
});
Run("Asset traversal rejects unsafe paths",()=>{
    Assert.False(ImageHelper.TryResolveResourcePath("map","../secret",out _));
    Assert.False(ImageHelper.TryResolveResourcePath("../map","safe.png",out _));
    Assert.False(ImageHelper.TryResolveResourcePath("map","C:\\secret.png",out _));
});
Run("Original guidance rule navigation and timer",()=>{
    using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());
    shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
    var navigated=new List<GameAction>();
    var guidance=new PortableGameGuidanceService(shared,Path.Combine(AppContext.BaseDirectory,"GameRule.fixture.json"),navigated.Add);
    var step=guidance.StartGuidance().GetAwaiter().GetResult();
    Assert.True(guidance.IsGuidanceStarted);
    Assert.Equal(GameAction.BanMap,guidance.GetRuntimeSnapshot().CurrentAction);
    Assert.Equal(0,shared.CanGlobalSurBannedList.Count(x=>x));
    Assert.Equal(4,shared.CanCurrentSurBannedList.Count(x=>x));
    guidance.NextStepAsync().GetAwaiter().GetResult();
    Assert.Equal(GameAction.PickMap,guidance.GetRuntimeSnapshot().CurrentAction);
    guidance.MoveToStepAsync(3).GetAwaiter().GetResult();
    Assert.Equal(GameAction.BanSur,guidance.GetRuntimeSnapshot().CurrentAction);
    Assert.Equal(60,shared.CountDownTotalSeconds);
    guidance.StopGuidance();
    Assert.False(guidance.IsGuidanceStarted);
});
Run("Shared match import preserves canonical character and BP state",()=>{
    using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());
    shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
    var character=new Character("Fixture Survivor",Camp.Sur,"fixture.png","fs","fixture");
    shared.SurCharaDict.Add(character.Name,character);
    shared.CurrentGame.CurrentSurBannedList[0]=character;
    shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]=BpSlotCommitState.CommittedCharacter;
    string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
    try {
        File.WriteAllText(path,GameJson.WriteGame(shared.CurrentGame));
        shared.NewGame();
        shared.ImportGameAsync(path).GetAwaiter().GetResult();
        Assert.True(ReferenceEquals(character,shared.CurrentGame.CurrentSurBannedList[0]));
        Assert.Equal(BpSlotCommitState.CommittedCharacter,shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]);
    } finally {File.Delete(path);}
});
Run("Original match score service free settlement and recorded half",()=>{
    using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());
    using var score=new PortableMatchScoreService(shared);
    score.ApplyFreeResultPreset(GameResult.Escape4);
    Assert.Equal(5,score.FreeScore.Home.CurrentMinorScore);
    Assert.Equal(0,score.FreeScore.Away.CurrentMinorScore);
    score.SettleFreeMajorScore();
    Assert.Equal(1,score.FreeScore.Home.MajorWin);
    Assert.Equal(0,score.FreeScore.Home.CurrentMinorScore);
    shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
    score.SetCurrentHalfResult(GameResult.Tie);
    Assert.Equal(GameResult.Tie,score.CurrentHalf?.Result);
    score.ClearCurrentHalfResult();
    Assert.Null(score.CurrentHalf?.Result);
});
Console.WriteLine($"CORE_RESULT {pass} PASS / {fail} FAIL");
return fail == 0 ? 0 : 1;

