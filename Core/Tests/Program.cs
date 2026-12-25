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
Run("Original real catalog multilingual aliases share canonical identity",()=>{
    var settings=new Settings{Language=LanguageKey.zh_Hans};
    using var shared=new PortableSharedDataService(settings,Path.Combine(AppContext.BaseDirectory,"fixtures"));
    var select=new PortableCharacterSelectionService(shared);
    var perfumer=select.ResolveCharacterDetailed("Perfumer",Camp.Sur);
    Assert.True(perfumer.IsAutoApplySafe);
    Assert.Equal("\u8c03\u9999\u5e08",perfumer.CanonicalName);
    Assert.True(ReferenceEquals(perfumer.Character,select.ResolveCharacter("tiaoxiangshi",Camp.Sur)));
    var doctor=select.ResolveCharacterDetailed("ishi",Camp.Sur);
    Assert.True(doctor.IsAutoApplySafe);
    Assert.Equal("\u533b\u751f",doctor.CanonicalName);
    Assert.Equal("\u8c03\u9999\u5e08",select.ResolveCharacterName("Perfumr",Camp.Sur));
    settings.Language=LanguageKey.en_US;
    Assert.Equal("Perfumer",select.ResolveCharacterName("\u8c03\u9999\u5e08",Camp.Sur));
    var en=select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Sur);
    Assert.True(en.IsAutoApplySafe);
    Assert.Equal(perfumer.Character!.ImageFileName,en.Character!.ImageFileName);
    Assert.True(ReferenceEquals(en.Character,shared.SurCharaDict[en.CanonicalName!]));
    Assert.False(select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Hun).IsAutoApplySafe);
    settings.Language=LanguageKey.ja_JP;
    var ja=select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Sur);
    Assert.True(ja.IsAutoApplySafe);
    Assert.Equal(perfumer.Character.ImageFileName,ja.Character!.ImageFileName);
    Assert.True(ReferenceEquals(ja.Character,shared.SurCharaDict[ja.CanonicalName!]));
    Assert.False(select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Hun).IsAutoApplySafe);
    Assert.True(select.ResolveCharacterDetailed("Doctor",Camp.Sur).IsAutoApplySafe);
});
Run("Character selection commit, empty and survivor swap",()=>{
    using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());
    shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
    var survivor=new Character("Fixture A",Camp.Sur,"a.png","fa","fixturea");
    shared.SurCharaDict.Add(survivor.Name,survivor);
    var selector=new PortableCharacterSelectionService(shared);
    int events=0; selector.CharacterSelected+=(_,_)=>events++;
    var applied=selector.SelectSurvivorFromTextAsync(0,"fixturea").GetAwaiter().GetResult();
    Assert.True(applied.Applied);
    selector.CommitEmptySurvivorPickAsync(1).GetAwaiter().GetResult();
    selector.SwapSurvivorsAsync(0,1).GetAwaiter().GetResult();
    Assert.Null(shared.CurrentGame.SurPlayerList[0].Character);
    Assert.True(ReferenceEquals(survivor,shared.CurrentGame.SurPlayerList[1].Character));
    Assert.Equal(BpSlotCommitState.CommittedEmpty,shared.CurrentGame.BpSlotCommitState.SurvivorPicks[0]);
    Assert.Equal(BpSlotCommitState.CommittedCharacter,shared.CurrentGame.BpSlotCommitState.SurvivorPicks[1]);
    Assert.True(ReferenceEquals(survivor,shared.CurrentGame.SurTeam.GlobalBannedSurRecordList[1]));
    Assert.Equal(4,events);
    selector.BanCharacterAsync(Camp.Sur,0,survivor).GetAwaiter().GetResult();
    Assert.Equal(BpSlotCommitState.CommittedCharacter,shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]);
    selector.CommitEmptyBanAsync(Camp.Sur,0).GetAwaiter().GetResult();
    Assert.Equal(BpSlotCommitState.CommittedEmpty,shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]);
    selector.BanCharacterAsync(Camp.Sur,0,null).GetAwaiter().GetResult();
    Assert.Equal(BpSlotCommitState.Pending,shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]);
});
Run("Ambiguous alias never applies",()=>{
    using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());
    shared.SurCharaDict.Add("Fixture A",new Character("Fixture A",Camp.Sur,"a.png","fx","fixturea"));
    shared.SurCharaDict.Add("Fixture B",new Character("Fixture B",Camp.Sur,"b.png","fx","fixtureb"));
    var selector=new PortableCharacterSelectionService(shared);
    var resolve=selector.SelectSurvivorFromTextAsync(0,"fx").GetAwaiter().GetResult();
    Assert.False(resolve.Applied); Assert.Null(resolve.ResolveResult.Character);
    shared.SurCharaDict.Add("DuplicateKey1",new Character("Duplicate",Camp.Sur,"one.png")); shared.SurCharaDict.Add("DuplicateKey2",new Character("Duplicate",Camp.Sur,"two.png"));
    Assert.False(selector.ResolveCharacterDetailed("Duplicate",Camp.Sur).IsAutoApplySafe);
});
Run("Portable configuration and timestamped match archive",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-awaui-fixture-"+Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try {
        using var host=new PortableSettingsHostService(Path.Combine(root,"Config.json"));
        host.LoadConfig().GetAwaiter().GetResult();
        host.Settings.Language=LanguageKey.ja_JP;
        host.Settings.IsNextGameConfirmationSuppressed=true;
        host.SaveConfigAsync().GetAwaiter().GetResult();
        host.LoadConfig().GetAwaiter().GetResult();
        Assert.Equal(LanguageKey.ja_JP,host.Settings.Language);
        Assert.True(host.Settings.IsNextGameConfirmationSuppressed);
        using var shared=new PortableSharedDataService(host.Settings,Path.GetTempPath());
        var archive=new PortableMatchArchiveService(shared);
        archive.ConfigureSaveDirectory(root,true);
        Assert.Equal(root,archive.GetReusableSaveDirectory());
        var guid=shared.CurrentGame.Guid;
        string file=archive.SaveGameInfoAsync(root).GetAwaiter().GetResult();
        Assert.True(File.Exists(file)); shared.NewGame();
        archive.ImportGameInfoAsync(file).GetAwaiter().GetResult();
        Assert.Equal(guid,shared.CurrentGame.Guid);
    } finally { Directory.Delete(root,true); }
});
Run("Selected legacy v2 copy migrates safely, deterministic reuse, preserves layouts",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-legacy-fixture-"+Guid.NewGuid().ToString("N"));
    string source=Path.Combine(root,"source"),output=Path.Combine(root,"output");
    Directory.CreateDirectory(source);
    try {
        string config=Path.Combine(source,"Config.json"),layout=Path.Combine(source,"BpWindowConfig-BaseCanvas.json");
        File.Copy(Path.Combine(AppContext.BaseDirectory,"LegacyV2Config.fixture.json"),config);
        File.Copy(Path.Combine(AppContext.BaseDirectory,"BpWindowConfig-BaseCanvas.fixture.json"),layout);
        File.WriteAllText(Path.Combine(source,"ScoreWindowConfig-Unselected.json"),"{}");
        var original=File.ReadAllBytes(config);var oldLayout=File.ReadAllBytes(layout);
        var service=new PortableLegacyV2MigrationService();
        var result=service.MigrateAsync(config,[layout],output).GetAwaiter().GetResult();
        Assert.True(result.Success);Assert.False(result.FrontedConverted);Assert.False(result.ReusedExistingPackage);
        var migrated=GameJson.ReadSettings(File.ReadAllText(result.ConfigPath));
        Assert.Equal(3,migrated.Version);Assert.Equal(LanguageKey.en_US,migrated.Language);Assert.False(migrated.IsRecordGlobalBan);
        Assert.Equal("https://example.invalid/",migrated.ReleaseAssetGhProxyMirror);
        Assert.True(original.SequenceEqual(File.ReadAllBytes(config)));
        Assert.True(original.SequenceEqual(File.ReadAllBytes(result.OriginalConfigBackupPath)));
        Assert.True(oldLayout.SequenceEqual(File.ReadAllBytes(Path.Combine(result.OutputDirectory,"legacy-input","BpWindowConfig-BaseCanvas.json"))));
        Assert.False(File.Exists(Path.Combine(result.OutputDirectory,"legacy-input","ScoreWindowConfig-Unselected.json")));
        var reused=service.MigrateAsync(config,[layout],output).GetAwaiter().GetResult();
        Assert.True(reused.ReusedExistingPackage);Assert.Equal(result.PackageId,reused.PackageId);
        bool failed=false;
        try { service.MigrateAsync(config,[layout],Path.Combine(source,"forbidden")).GetAwaiter().GetResult(); }
        catch(InvalidOperationException){failed=true;}
        Assert.True(failed);Assert.False(Directory.Exists(Path.Combine(source,"forbidden")));
        failed=false;
        string failedOutput=Path.Combine(root,"failed-output");
        try { service.MigrateAsync(config,[layout],failedOutput,(_,_)=>throw new InvalidDataException("fixture converter failure")).GetAwaiter().GetResult(); }
        catch(InvalidDataException){failed=true;}
        Assert.True(failed);Assert.True(original.SequenceEqual(File.ReadAllBytes(config)));
        Assert.True(!Directory.Exists(failedOutput)||!Directory.EnumerateFileSystemEntries(failedOutput).Any());
    } finally { Directory.Delete(root,true); }
});
Run("Original v2 blueprint conversion outputs eight real v3 layouts and hashed BPUI resource",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-legacy-fronted-"+Guid.NewGuid().ToString("N"));
    string source=Path.Combine(root,"source"),output=Path.Combine(root,"output");
    Directory.CreateDirectory(source);
    try {
        string config=Path.Combine(source,"Config.json");
        File.WriteAllText(config,"""{"BpWindowSettings":{"WindowSize":{"Width":1280,"Height":720},"BgImageUri":"legacy-bp.png","TextSettings":{"TeamName":{"FontSize":34,"Color":"#FF112233","FontWeight":700}}},"ScoreWindowSettings":{"ScoreGlobalWindowSize":{"Width":900,"Height":120}}}""");
        var fixtures=new Dictionary<string,string>{
            ["BpWindowConfig-BaseCanvas.json"]="""{"SurTeamName":{"Left":321,"Top":654,"Width":222,"Height":30},"MapName":{"Left":45,"Top":56,"Width":130,"Height":25},"SurBanCurrentLock0":{"Left":20}}""",
            ["CutSceneWindowConfig-BaseCanvas.json"]="""{"HunTeamMajorPoint":{"Left":444},"MapMask":{"Width":333},"GameProgress":{"Top":33}}""",
            ["GameDataWindowConfig-BaseCanvas.json"]="""{"SurTeamName":{"Left":456}}""",
            ["ScoreSurWindowConfig-BaseCanvas.json"]="""{"SurTeamName":{"Left":11}}""",
            ["ScoreHunWindowConfig-BaseCanvas.json"]="""{"HunTeamName":{"Left":22}}""",
            ["ScoreGlobalWindowConfig-BaseCanvas.json"]="""{"MainTeamName":{"Left":13,"Top":96},"MainScoreTotal":{"Left":1303},"MainTeamGame1FirstHalf":{"Left":200,"Top":80,"Width":70,"Height":32},"MainTeamGame1SecondHalf":{"Left":280,"Top":80,"Width":72,"Height":32}}""",
            ["WidgetsWindowConfig-BpOverViewCanvas.json"]="""{"SurTeamNameInOverview":{"Left":10}}""",
            ["WidgetsWindowConfig-MapV2Canvas.json"]="""{"Arms_Factory":{"Left":77}}""",
            ["WidgetsWindowConfig-MapBpCanvas.json"]="""{"PickedMap":{"Left":99}}"""
        };
        foreach(var (name,json) in fixtures)File.WriteAllText(Path.Combine(source,name),json);
        string resource=Path.Combine(source,"legacy-bp.png");
        File.WriteAllBytes(resource,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQImWNgYGD4DwABBAEAHnOcQAAAAABJRU5ErkJggg=="));
        var original=File.ReadAllBytes(config);
        var converter=new PortableLegacyFrontedConverter(Path.Combine(AppContext.BaseDirectory,"fixtures","templates"));
        var service=new PortableLegacyV2MigrationService();
        var result=service.MigrateAsync(config,fixtures.Keys.Select(name=>Path.Combine(source,name)),output,converter.ConvertAsync,selectedResourcePaths:[resource]).GetAwaiter().GetResult();
        Assert.True(result.FrontedConverted);Assert.True(original.SequenceEqual(File.ReadAllBytes(config)));
        string fronted=Path.Combine(result.OutputDirectory,"FrontedLayouts");
        var manifest=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fronted,"manifest.json")))!;
        Assert.Equal(8,manifest["Content"]!["Layouts"]!.AsArray().Count);Assert.Equal(1,manifest["Content"]!["Resources"]!.AsArray().Count);
        var bp=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fronted,"FrontedLayouts","BpWindow.json")))!;
        Assert.Equal(1280d,bp["WindowSettings"]!["WindowWidth"]!.GetValue<double>());
        var text=bp["ControlLayout"]!["Controls"]!["SurTeamName"]!;
        Assert.Equal(321d,text["Left"]!.GetValue<double>());Assert.Equal(654d,text["Top"]!.GetValue<double>());
        Assert.Equal(34d,text["FontSize"]!.GetValue<double>());Assert.Equal("Bold",text["FontWeight"]!.GetValue<string>());
        Assert.Equal("CurrentGame.SurTeam.Name",text["TextBinding"]!["Sources"]![0]!["Path"]!.GetValue<string>());
        Assert.True(bp["CanvasSettings"]!["BackgroundImage"]!.GetValue<string>().StartsWith("bpui://"));
        var score=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fronted,"FrontedLayouts","ScoreGlobalWindow.json")))!;
        var scoreControls=score["ControlLayout"]!["Controls"]!;
        Assert.Equal("HomeTeam.Name",scoreControls["HomeTeamName"]!["TextBinding"]!["Sources"]![0]!["Path"]!.GetValue<string>());
        var row=scoreControls["HomeGlobalScoreRow"]!;
        Assert.Equal(2,row["Cells"]!.AsArray().Count);Assert.Equal(80d,row["Cells"]![1]!["X"]!.GetValue<double>());
        Assert.True(File.Exists(Path.Combine(fronted,"converted.bpui")));
        using var zip=System.IO.Compression.ZipFile.OpenRead(Path.Combine(fronted,"converted.bpui"));
        Assert.NotNull(zip.GetEntry("FrontedLayouts/BpWindow.json"));
        Assert.True(zip.Entries.Count(e=>e.FullName.StartsWith("resources/"))==1);
        Assert.True(File.ReadAllText(Path.Combine(fronted,"conversion-diagnostics.json")).Contains("MapBpV1"));
        if(OperatingSystem.IsWindows()){
            var archiveService=new neo_bpsys_wpf.Core.Services.Archives.SevenZipArchiveService();
            var tool=new neo_bpsys_wpf.Core.Services.Archives.SevenZipToolLocator();
            var seven=Path.Combine(root,"converted-7z.bpui");
            var info=new System.Diagnostics.ProcessStartInfo(tool.GetExecutablePath()){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=fronted,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(var argument in new[]{"a","-t7z","-mx=1",seven,"manifest.json","FrontedLayouts","resources"})info.ArgumentList.Add(argument);
            using(var process=System.Diagnostics.Process.Start(info)!){var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();process.WaitForExit();if(process.ExitCode!=0)throw new Exception(stdout.Result+stderr.Result);}
            var normalized=Path.Combine(root,"converted-normalized.zip");
            archiveService.NormalizeToZipAsync(seven,normalized).GetAwaiter().GetResult();
            using(var normalizedArchive=System.IO.Compression.ZipFile.OpenRead(normalized))
                Assert.Equal(8,normalizedArchive.Entries.Count(e=>e.FullName.StartsWith("FrontedLayouts/")&&e.FullName.EndsWith(".json")));
            if(Environment.GetEnvironmentVariable("NEO_LEGACY_FIXTURE_EXPORT") is string archivedExport&&archivedExport.Length>0){
                Directory.CreateDirectory(archivedExport); File.Copy(seven,Path.Combine(archivedExport,"converted-fixture-7z.bpui"),true);
                File.Copy(normalized,Path.Combine(archivedExport,"converted-fixture-normalized.zip"),true);}
        }
        if(Environment.GetEnvironmentVariable("NEO_LEGACY_FIXTURE_EXPORT") is string export && export.Length>0){Directory.CreateDirectory(export);File.Copy(Path.Combine(fronted,"converted.bpui"),Path.Combine(export,"converted-fixture.bpui"),true);File.Copy(Path.Combine(fronted,"conversion-diagnostics.json"),Path.Combine(export,"conversion-diagnostics.json"),true);}
    } finally { Directory.Delete(root,true); }
});
Run("Original tutorial registry texts, first-run flow, completion and isolated sandbox",()=>{
    var catalog=PortableTourCatalog.Load();
    Assert.Equal(52,catalog.Packages.Length);Assert.Equal(96,catalog.Packages.Sum(p=>p.Steps.Length));Assert.Equal(29,catalog.Flow.Length);
    Assert.Equal(3,catalog.Texts.Count);
    foreach(var lang in new[]{"zh-CN","en-US","ja-JP"})
    {
        Assert.Equal(528,catalog.Texts[lang].Count);
        foreach(var p in catalog.Packages)foreach(var step in p.Steps)
        {
            if(step.TitleKey.Length>0)Assert.True(catalog.Resolve(lang,step.TitleKey)!=step.TitleKey);
            if(step.TextKey.Length>0)Assert.True(catalog.Resolve(lang,step.TextKey)!=step.TextKey);
        }
    }
    Assert.True(catalog.ExpandFirstRun().Count>25);
    string root=Path.Combine(Path.GetTempPath(),"neo-tour-fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var store=new PortableTourStateStore(Path.Combine(root,"TutorialState.json"));
        var state=store.LoadAsync().GetAwaiter().GetResult();
        state.Progress[catalog.FlowId]=3;state.ReviewedFlows.Add(catalog.FlowId);
        state.CompletedPackages[catalog.Packages[0].Id]=new(){Version=1,CompletionKind=PortableTourCompletionKind.Completed};
        store.SaveAsync(state).GetAwaiter().GetResult();
        state=store.LoadAsync().GetAwaiter().GetResult();Assert.Equal(3,state.Progress[catalog.FlowId]);Assert.True(state.ReviewedFlows.Contains(catalog.FlowId));
        Assert.Equal(PortableTourCompletionKind.Completed,state.CompletedPackages[catalog.Packages[0].Id].CompletionKind);
        store.ResetAsync().GetAwaiter().GetResult();Assert.Equal(0,store.LoadAsync().GetAwaiter().GetResult().CompletedPackages.Count);
        using var live=new PortableSharedDataService(new Settings(),Path.GetTempPath());
        var liveGuid=live.CurrentGame.Guid;live.HomeTeam.Name="Live Match";
        using var sandbox=new PortableTutorialSandbox(Path.Combine(AppContext.BaseDirectory,"fixtures"),Path.Combine(AppContext.BaseDirectory,"GameRule.fixture.json"));
        Assert.True(sandbox.PracticeAsync("TeamNameConfirmed").GetAwaiter().GetResult());Assert.True(sandbox.PracticeAsync("TeamJsonImported.Home").GetAwaiter().GetResult());
        Assert.True(sandbox.PracticeAsync("GameProgressSelected.Bo1FirstHalf").GetAwaiter().GetResult());Assert.True(sandbox.PracticeAsync("GameGuidanceStarted").GetAwaiter().GetResult());
        Assert.True(sandbox.PracticeAsync("GuidanceNextClicked").GetAwaiter().GetResult());Assert.True(sandbox.PracticeAsync("PickSurvivorSlotsCompleted").GetAwaiter().GetResult());
        Assert.True(sandbox.PracticeAsync("ScoreChanged").GetAwaiter().GetResult());Assert.False(sandbox.PracticeAsync("DesignerV3.Opened").GetAwaiter().GetResult());
        Assert.Equal("Live Match",live.HomeTeam.Name);Assert.Equal(liveGuid,live.CurrentGame.Guid);Assert.Equal(GameProgress.Free,live.CurrentGame.GameProgress);
    }finally{Directory.Delete(root,true);}
});
Run("Official 7z and ZIP signature, exact streamed data and normalized BPUI",()=>{
    if(!OperatingSystem.IsWindows())return;
    string root=Path.Combine(Path.GetTempPath(),"neo-archive-fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var service=new neo_bpsys_wpf.Core.Services.Archives.SevenZipArchiveService();
        var locator=new neo_bpsys_wpf.Core.Services.Archives.SevenZipToolLocator();
        string input=Path.Combine(root,"input");Directory.CreateDirectory(input);
        File.WriteAllText(Path.Combine(input,"manifest.json"),"{\"Format\":\"neo-bpsys-bpui\"}");
        Directory.CreateDirectory(Path.Combine(input,"nested"));File.WriteAllText(Path.Combine(input,"nested","data.json"),"{\"hello\":\"世界\"}");
        string source=Path.Combine(root,"archive.bpui");
        void Tool(params string[] arguments)
        {var info=new System.Diagnostics.ProcessStartInfo(locator.GetExecutablePath()){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=input,RedirectStandardOutput=true,RedirectStandardError=true};
         foreach(var arg in arguments)info.ArgumentList.Add(arg);
         using var process=System.Diagnostics.Process.Start(info)!;
         var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();process.WaitForExit();
         if(process.ExitCode!=0)throw new Exception(output.Result+error.Result);}
        Tool("a","-t7z","-mx=1",source,"*");
        Assert.Equal(neo_bpsys_wpf.Core.Models.Archives.ArchiveFormat.SevenZip,service.DetectFormatAsync(source).GetAwaiter().GetResult());
        string dest=Path.Combine(root,"extract");
        Assert.Equal(neo_bpsys_wpf.Core.Models.Archives.ArchiveFormat.SevenZip,service.ExtractToDirectoryAsync(source,dest).GetAwaiter().GetResult());
        Assert.Equal(File.ReadAllText(Path.Combine(input,"nested","data.json")),File.ReadAllText(Path.Combine(dest,"nested","data.json")));
        string normalized=Path.Combine(root,"normalized.zip");service.NormalizeToZipAsync(source,normalized).GetAwaiter().GetResult();
        Assert.Equal(neo_bpsys_wpf.Core.Models.Archives.ArchiveFormat.Zip,service.DetectFormatAsync(normalized).GetAwaiter().GetResult());
        using(var zip=System.IO.Compression.ZipFile.OpenRead(normalized)){Assert.NotNull(zip.GetEntry("manifest.json"));Assert.NotNull(zip.GetEntry("nested/data.json"));}
        string malicious=Path.Combine(root,"traversal.7z");File.Copy(source,malicious);Tool("rn",malicious,"manifest.json","..\\escape.txt");
        bool rejected=false;try{service.ExtractToDirectoryAsync(malicious,Path.Combine(root,"rejected")).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}
        Assert.True(rejected);Assert.False(Directory.Exists(Path.Combine(root,"rejected")));Assert.False(File.Exists(Path.Combine(root,"escape.txt")));
        rejected=false;try{service.ExtractToDirectoryAsync(source,dest).GetAwaiter().GetResult();}catch(IOException){rejected=true;}Assert.True(rejected);
    }finally{Directory.Delete(root,true);}
});
Run("Reject malicious ZIP traversal, duplicate, link, absolute, device, ADS, size and cancellation",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-archive-malicious-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var service=new neo_bpsys_wpf.Core.Services.Archives.SevenZipArchiveService();
        int n=0;
        void Reject(params (string Name,int? Attributes,string Content)[] entries)
        {
            n++;string zipPath=Path.Combine(root,"fixture"+n+".zip"),dest=Path.Combine(root,"output"+n);
            using(var stream=File.Create(zipPath))using(var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create))
                foreach(var item in entries){var entry=zip.CreateEntry(item.Name,System.IO.Compression.CompressionLevel.Fastest);if(item.Attributes.HasValue)entry.ExternalAttributes=item.Attributes.Value;using var writer=new StreamWriter(entry.Open());writer.Write(item.Content);}
            bool rejected=false;try{service.ExtractToDirectoryAsync(zipPath,dest).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}catch(IOException){rejected=true;}
            Assert.True(rejected);Assert.False(Directory.Exists(dest));
        }
        Reject(("../escape.txt",null,"x"));Reject(("C:/escape.txt",null,"x"));Reject(("/absolute",null,"x"));
        Reject(("file.txt",null,"a"),("FILE.TXT",null,"b"));Reject(("CON.txt",null,"a"));Reject(("file:stream",null,"a"));
        Reject(("link",unchecked((int)0xA0000000),"../victim"));Reject(("folder",null,"a"),("folder/child",null,"b"));Reject(("trailing. ",null,"a"));
        Assert.False(File.Exists(Path.Combine(root,"escape.txt")));
        // High compression ratio but declared uncompressed entry over 64 MiB must be rejected before extraction.
        string big=Path.Combine(root,"oversized.zip");using(var stream=File.Create(big))using(var z=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create))
        using(var entry=z.CreateEntry("big.bin").Open()){var chunk=new byte[1024*1024];for(int i=0;i<65;i++)entry.Write(chunk);}
        bool oversized=false;try{service.ExtractToDirectoryAsync(big,Path.Combine(root,"oversized-output")).GetAwaiter().GetResult();}catch(InvalidDataException){oversized=true;}Assert.True(oversized);
        using var cancel=new CancellationTokenSource();cancel.Cancel();bool cancelled=false;
        try{service.ExtractToDirectoryAsync(big,Path.Combine(root,"cancel-output"),cancel.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){cancelled=true;}
        Assert.True(cancelled);Assert.False(Directory.Exists(Path.Combine(root,"cancel-output")));
        int last=0;var progress=neo_bpsys_wpf.Core.Services.Archives.SevenZipProgressParser.Parse("1% 25% 2",ref last);
        Assert.Equal(new[]{1,25},progress.NewPercentages);Assert.Equal("2",progress.RemainingBuffer);
    }finally{Directory.Delete(root,true);}
});
Run("Team media real Skia validation, compression, content dedupe and source preservation",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-teammedia-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var service=new PortableTeamMediaService(Path.Combine(root,"output"));
        string selected=Path.Combine(root,"oversize.png");
        using(var bitmap=new SkiaSharp.SKBitmap(3000,1000)){bitmap.Erase(SkiaSharp.SKColors.CornflowerBlue);using var image=SkiaSharp.SKImage.FromBitmap(bitmap);using var data=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);File.WriteAllBytes(selected,data.ToArray());}
        var sourceHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(selected)));
        var result=service.PrepareImageAsync(selected).GetAwaiter().GetResult();
        Assert.True(result.Compression!.WasCompressed);Assert.True(result.Validation.IsValid);Assert.True(result.Validation.PixelWidth<=2048);Assert.True(result.Validation.FileBytes<=1024*1024);
        Assert.Equal(sourceHash,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(selected))));
        Assert.Equal(result.FilePath,service.PrepareImageAsync(selected).GetAwaiter().GetResult().FilePath);
        Assert.True(ImageHelper.TryLoadTrustedLocalImage(result.FilePath,out _));
        bool rejected=false;try{service.PrepareImageAsync(selected,allowCompression:false).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}Assert.True(rejected);
        string disguised=Path.Combine(root,"disguised.jpg");File.Copy(selected,disguised);
        rejected=false;try{service.PrepareImageAsync(disguised).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}Assert.True(rejected);
        string invalid=Path.Combine(root,"wrong.png");File.WriteAllText(invalid,"not an image");rejected=false;
        try{service.PrepareImageAsync(invalid).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}Assert.True(rejected);
        Assert.Equal(1,Directory.GetFiles(Path.Combine(root,"output")).Length);
    }finally{Directory.Delete(root,true);}
});
Run("Validated original team import keeps away identity, default color and malformed roster isolated",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-teamimport-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var service=new PortableTeamMediaService(Path.Combine(root,"output"));var target=new Team(Camp.Hun,TeamType.AwayTeam){Name="Before"};
        var from=new Team(Camp.Sur,TeamType.HomeTeam){Name="Imported"};from.SurMemberList[0].GameId="g1";from.SurMemberList[0].IsOnField=true;
        var node=System.Text.Json.Nodes.JsonNode.Parse(GameJson.WriteTeam(from))!.AsObject();node.Remove("ColorHex");
        string path=Path.Combine(root,"roster.json");File.WriteAllText(path,node.ToJsonString());
        var prepared=service.PrepareImportAsync(path,target).GetAwaiter().GetResult();Assert.Equal("Before",target.Name);Assert.Equal(Team.DefaultAwayColorHex,prepared.ColorHex);
        PortableTeamMediaService.ApplyImportedTeam(target,prepared);Assert.Equal("Imported",target.Name);Assert.Equal(TeamType.AwayTeam,target.TeamType);Assert.Equal(Camp.Hun,target.Camp);Assert.Equal("g1",target.SurMemberList[0].GameId);
        node["SurMemberList"]!.AsArray().Clear();File.WriteAllText(path,node.ToJsonString());
        bool rejected=false;try{service.PrepareImportAsync(path,target).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}Assert.True(rejected);Assert.Equal("Imported",target.Name);Assert.Equal(4,target.SurMemberList.Count);
    }finally{Directory.Delete(root,true);}
});
Run("Historical archive restores side, swapped actual roster members, player data and deferred global bans",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-history-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        string assets=Path.Combine(AppContext.BaseDirectory,"fixtures");
        using var shared=new PortableSharedDataService(new Settings(),assets);
        using var score=new PortableMatchScoreService(shared);
        var home=shared.HomeTeam;var away=shared.AwayTeam;
        home.Name="Home historical";away.Name="Away historical";
        for(int i=0;i<4;i++){var m=away.SurMemberList[i];m.Name="Away S"+i;m.GameId="AS"+i;Assert.True(away.MemberOnField(m));m.IsOnField=true;}
        var hunter=home.HunMemberList[0];hunter.Name="Home Hunter";hunter.GameId="HH";Assert.True(home.MemberOnField(hunter));hunter.IsOnField=true;
        var game=shared.CurrentGame;game.Swap();game.GameProgress=GameProgress.Game3SecondHalf;game.SwapMembersInPlayers(0,3);
        var character=shared.SurCharaDict.Values.First(c=>!string.IsNullOrWhiteSpace(c.ImageFileName));
        var previous=shared.SurCharaDict.Values.First(c=>!string.IsNullOrWhiteSpace(c.ImageFileName)&&c.ImageFileName!=character.ImageFileName);
        game.SurPlayerList[0].Character=character;game.SurPlayerList[0].Data.DecodingProgress="112";game.HunPlayer.Data.Knockdowns="9";
        away.GlobalBannedSurList[8]=previous;away.GlobalBannedSurRecordList[8]=character;
        score.SetCurrentHalfResult(GameResult.Escape3);
        string file=Path.Combine(root,"fixture.json");File.WriteAllText(file,GameJson.WriteGame(game));
        var raw=GameJson.ReadGame(File.ReadAllText(file));Assert.Equal("AS3",raw.SurPlayerList[0].Member.GameId);Assert.Equal(previous.ImageFileName,raw.SurTeam.GlobalBannedSurList[8]!.ImageFileName);Assert.Equal(character.ImageFileName,raw.SurTeam.GlobalBannedSurRecordList[8]!.ImageFileName);
        shared.CurrentGame.Swap();shared.NewGame();Assert.True(ReferenceEquals(home,shared.CurrentGame.SurTeam));
        var oldGame=shared.CurrentGame;var oldMember=oldGame.SurPlayerList[0].Member;
        shared.ImportGameAsync(file).GetAwaiter().GetResult();var restored=shared.CurrentGame;
        Assert.True(ReferenceEquals(away,restored.SurTeam));Assert.True(ReferenceEquals(home,restored.HunTeam));Assert.Equal(Camp.Sur,away.Camp);Assert.Equal(Camp.Hun,home.Camp);
        Assert.Equal("AS3",restored.SurPlayerList[0].Member.GameId);Assert.True(ReferenceEquals(away.SurMemberList[3],restored.SurPlayerList[0].Member));
        Assert.True(ReferenceEquals(character,restored.SurPlayerList[0].Character));Assert.Equal("112",restored.SurPlayerList[0].Data.DecodingProgress);Assert.Equal("9",restored.HunPlayer.Data.Knockdowns);
        Assert.Equal(previous.ImageFileName,away.GlobalBannedSurList[8]!.ImageFileName);Assert.True(ReferenceEquals(character,away.GlobalBannedSurRecordList[8]));
        Assert.Equal(TeamType.AwayTeam,score.CurrentHalf!.SurTeamTypeWhenRecorded);Assert.Equal(3,score.CurrentHalf!.AwayMinorScore);
        var guid=restored.Guid;shared.NewGame();Assert.True(guid!=shared.CurrentGame.Guid);Assert.True(ReferenceEquals(character,away.GlobalBannedSurList[8]));
        // Old game subscription detached; subsequent team roster changes no longer mutate it.
        var retired=restored.SurPlayerList[0].Member;away.MemberOffField(away.SurMemberList[0]);away.SurMemberList[0].IsOnField=false;
        Assert.True(ReferenceEquals(retired,restored.SurPlayerList[0].Member));
        // Invalid duplicate team identity must fail without replacing target state.
        var invalid=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();invalid["HunTeam"]!["TeamType"]="AwayTeam";File.WriteAllText(file,invalid.ToJsonString());
        var before=shared.CurrentGame;bool rejected=false;try{shared.ImportGameAsync(file).GetAwaiter().GetResult();}catch(InvalidDataException){rejected=true;}Assert.True(rejected);Assert.True(ReferenceEquals(before,shared.CurrentGame));
    }finally{Directory.Delete(root,true);}
});
Run("BO3 overtime archive records explicit mode across BO5 alias and retains legacy compatibility",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-bomode-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        using var shared=new PortableSharedDataService(new Settings(),Path.GetTempPath());using var score=new PortableMatchScoreService(shared);
        shared.IsBo3Mode=true;shared.CurrentGame.GameProgress=GameProgress.Game3OvertimeFirstHalf;score.SetCurrentHalfResult(GameResult.Escape4);
        string file=Path.Combine(root,"bo3.json");File.WriteAllText(file,GameJson.WriteGame(shared.CurrentGame));
        var standalone=GameJson.ReadGame(File.ReadAllText(file));Assert.Equal(true,standalone.ArchivedIsBo3Mode);Assert.Equal(GameResult.Escape4,standalone.MatchScore.CurrentHalf!.Result);
        shared.IsBo3Mode=false;shared.NewGame();Assert.False(shared.IsBo3Mode);
        shared.ImportGameAsync(file).GetAwaiter().GetResult();Assert.True(shared.IsBo3Mode);Assert.Equal(GameResult.Escape4,score.CurrentHalf!.Result);
        Assert.Equal(null,shared.CurrentGame.MatchScore.GetHalf(GameProgress.Game4FirstHalf,false)!.Result);
        shared.NewGame();Assert.Equal(true,shared.CurrentGame.ArchivedIsBo3Mode);
        // A v3 archive without mode cannot distinguish aliases; preserve operator-selected mode rather than inventing one.
        var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();json.Remove("ArchivedIsBo3Mode");File.WriteAllText(file,json.ToJsonString());
        shared.IsBo3Mode=false;shared.ImportGameAsync(file).GetAwaiter().GetResult();Assert.False(shared.IsBo3Mode);
    }finally{Directory.Delete(root,true);}
});
Run("Live language change rebinds all selected character slots and deferred records by stable resource identity",()=>{
    var settings=new Settings{Language=LanguageKey.zh_Hans};using var shared=new PortableSharedDataService(settings,Path.Combine(AppContext.BaseDirectory,"fixtures"));
    var select=new PortableCharacterSelectionService(shared);var game=shared.CurrentGame;game.GameProgress=GameProgress.Game2FirstHalf;
    var s=select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Sur).Character!;var h=shared.HunCharaDict.Values.First(c=>!string.IsNullOrWhiteSpace(c.ImageFileName));
    select.SelectSurvivorAsync(0,s,false,true).GetAwaiter().GetResult();select.SelectHunterAsync(h,false,true).GetAwaiter().GetResult();select.BanCharacterAsync(Camp.Sur,0,s,false).GetAwaiter().GetResult();select.BanCharacterAsync(Camp.Hun,0,h,false).GetAwaiter().GetResult();
    shared.AwayTeam.GlobalBannedSurList[1]=s;shared.HomeTeam.GlobalBannedHunList[1]=h;shared.AwayTeam.GlobalBannedSurRecordList[1]=s;shared.HomeTeam.GlobalBannedHunRecordList[1]=h;
    var commit=game.BpSlotCommitState;var characterName=s.Name;var guid=game.Guid;shared.HomeTeam.Name="\u786e\u8ba4";game.SurPlayerList[0].Data.DecodingProgress="123";
    int events=0;shared.CharacterCatalogChanged+=(_,_)=>events++;
    void Verify(string expected){Assert.Equal(expected,shared.ActiveCharacterLanguage);var sc=shared.SurCharaDict.Values.Single(c=>c.ImageFileName==s.ImageFileName);var hc=shared.HunCharaDict.Values.Single(c=>c.ImageFileName==h.ImageFileName);
        Assert.True(ReferenceEquals(sc,game.SurPlayerList[0].Character));Assert.True(ReferenceEquals(hc,game.HunPlayer.Character));Assert.True(ReferenceEquals(sc,game.CurrentSurBannedList[0]));Assert.True(ReferenceEquals(hc,game.CurrentHunBannedList[0]));
        Assert.True(ReferenceEquals(sc,shared.AwayTeam.GlobalBannedSurList[1]));Assert.True(ReferenceEquals(hc,shared.HomeTeam.GlobalBannedHunList[1]));Assert.True(ReferenceEquals(sc,shared.AwayTeam.GlobalBannedSurRecordList[1]));Assert.True(ReferenceEquals(hc,shared.HomeTeam.GlobalBannedHunRecordList[1]));
        Assert.True(ReferenceEquals(commit,game.BpSlotCommitState));Assert.Equal(guid,game.Guid);Assert.Equal("123",game.SurPlayerList[0].Data.DecodingProgress);Assert.Equal("\u786e\u8ba4",shared.HomeTeam.Name);}
    settings.Language=LanguageKey.en_US;Verify("en-US");Assert.Equal("Perfumer",game.SurPlayerList[0].Character!.Name);
    settings.Language=LanguageKey.ja_JP;Verify("ja-JP");Assert.True(game.SurPlayerList[0].Character!.Name!="Perfumer");
    settings.Language=LanguageKey.zh_Hans;Verify("zh-CN");Assert.Equal(characterName,game.SurPlayerList[0].Character!.Name);
    shared.ReadCharaListFromFile(System.Globalization.CultureInfo.GetCultureInfo("en-GB"));Verify("en-US");shared.ReadCharaListFromFile(System.Globalization.CultureInfo.GetCultureInfo("ja"));Verify("ja-JP");
    Assert.Equal(5,events);Assert.Equal("en-US",PortableLanguagePolicy.DisplayLanguage(System.Globalization.CultureInfo.GetCultureInfo("fr-FR")));Assert.Equal("EssayText",PortableLanguagePolicy.ProductTourFontResourceKey(System.Globalization.CultureInfo.GetCultureInfo("en-GB")));
});
Run("Cross-language historical import resolves by stable resource ID instead of archived localized label",()=>{
    string root=Path.Combine(Path.GetTempPath(),"neo-localearchive-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    try{
        var settings=new Settings{Language=LanguageKey.zh_Hans};using var shared=new PortableSharedDataService(settings,Path.Combine(AppContext.BaseDirectory,"fixtures"));
        var select=new PortableCharacterSelectionService(shared);var s=select.ResolveCharacterDetailed("\u8c03\u9999\u5e08",Camp.Sur).Character!;
        shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;select.SelectSurvivorAsync(0,s,false,true).GetAwaiter().GetResult();
        var file=Path.Combine(root,"game.json");File.WriteAllText(file,GameJson.WriteGame(shared.CurrentGame));
        settings.Language=LanguageKey.en_US;shared.ImportGameAsync(file).GetAwaiter().GetResult();var english=shared.SurCharaDict.Values.Single(c=>c.ImageFileName==s.ImageFileName);
        Assert.Equal("Perfumer",english.Name);Assert.True(ReferenceEquals(english,shared.CurrentGame.SurPlayerList[0].Character));Assert.True(ReferenceEquals(english,shared.HomeTeam.GlobalBannedSurRecordList[0]));
        Assert.Equal(BpSlotCommitState.CommittedCharacter,shared.CurrentGame.BpSlotCommitState.SurvivorPicks[0]);
        var newSettings=new Settings{Language=LanguageKey.ja_JP};shared.AttachSettings(newSettings);Assert.Equal("ja-JP",shared.ActiveCharacterLanguage);Assert.True(ReferenceEquals(shared.SurCharaDict.Values.Single(c=>c.ImageFileName==s.ImageFileName),shared.CurrentGame.SurPlayerList[0].Character));
        // Old settings changes must no longer rebuild live catalogs.
        settings.Language=LanguageKey.zh_Hans;Assert.Equal("ja-JP",shared.ActiveCharacterLanguage);
    }finally{Directory.Delete(root,true);}
});
Console.WriteLine($"CORE_RESULT {pass} PASS / {fail} FAIL");
return fail == 0 ? 0 : 1;

