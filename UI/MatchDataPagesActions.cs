using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;

namespace NeoBPSys.AwAUI;

// These operations are shared by native UI entry points and a deterministic test fixture.
internal static class MatchDataActions
{
    internal static bool ToggleMember(Team team,Member member)
    {
        var roster=member.Camp==Camp.Sur?team.SurMemberList:team.HunMemberList;
        if(!roster.Contains(member))return false;
        if(member.IsOnField){team.MemberOffField(member);member.IsOnField=false;return true;}
        member.IsOnField=team.MemberOnField(member);return member.IsOnField;
    }
    internal static bool RemoveMember(Team team,Member member)
    {
        var roster=member.Camp==Camp.Sur?team.SurMemberList:team.HunMemberList;
        if(roster.Count<=(member.Camp==Camp.Sur?4:1)||!roster.Contains(member))return false;
        team.MemberOffField(member);member.IsOnField=false;return roster.Remove(member);
    }
    internal static void ApplyResult(Game game,bool isBo3,GameResult result,ScoreHalf? target=null)
    {
        if(game.GameProgress==GameProgress.Free&&target==null)
        {
            var (surPoints,hunPoints)=result switch
            {
                GameResult.Escape4=>(5,0), GameResult.Escape3=>(3,1), GameResult.Tie=>(2,2), GameResult.Out3=>(1,3),GameResult.Out4=>(0,5),_=>throw new ArgumentOutOfRangeException(nameof(result))
            };
            var free=game.MatchScore.FreeScore;
            var sur=game.SurTeam.TeamType==TeamType.HomeTeam?free.Home:free.Away;
            var hun=game.HunTeam.TeamType==TeamType.HomeTeam?free.Home:free.Away;
            sur.CurrentMinorScore=checked(sur.CurrentMinorScore+surPoints);sur.TotalMinorScore=checked(sur.TotalMinorScore+surPoints);
            hun.CurrentMinorScore=checked(hun.CurrentMinorScore+hunPoints);hun.TotalMinorScore=checked(hun.TotalMinorScore+hunPoints);
        }
        else if((target??game.MatchScore.GetHalf(game.GameProgress,isBo3)) is {} half)
        {
            half.SurTeamTypeWhenRecorded=game.SurTeam.TeamType;half.HunTeamTypeWhenRecorded=game.HunTeam.TeamType;half.Result=result;
        }
    }
    internal static void ResetHalf(ScoreHalf? half)
    {
        if(half==null)return;
        half.Result=null;half.SurTeamTypeWhenRecorded=null;half.HunTeamTypeWhenRecorded=null;
    }
    internal static void ClearScore(Game game,bool isBo3)
    {
        if(game.GameProgress==GameProgress.Free)
        {game.MatchScore.FreeScore.Home.CurrentMinorScore=0;game.MatchScore.FreeScore.Away.CurrentMinorScore=0;}
        else ResetHalf(game.MatchScore.GetHalf(game.GameProgress,isBo3));
    }
    internal static void ApplyStats(PlayerData data,bool hunter,IReadOnlyList<string> values)
    {
        void Set(int i,Action<string> assign){if(i<values.Count&&!string.IsNullOrWhiteSpace(values[i])&&values[i]!="-")assign(values[i]);}
        if(hunter){Set(0,s=>data.RemainingCipher=s);Set(1,s=>data.PalletsDestroyed=s);Set(2,s=>data.SurvivorHits=s);Set(3,s=>data.TerrorShocks=s);Set(4,s=>data.Knockdowns=s);}
        else{Set(0,s=>data.DecodingProgress=s);Set(1,s=>data.PalletStrikes=s);Set(2,s=>data.Rescues=s);Set(3,s=>data.Heals=s);Set(4,s=>data.ContainmentTime=s);}
    }
    internal static void Settle(Game game)
    {
        if(game.GameProgress!=GameProgress.Free)return;
        var s=game.MatchScore.FreeScore;
        if(s.Home.CurrentMinorScore>s.Away.CurrentMinorScore)s.Home.MajorWin++;
        else if(s.Home.CurrentMinorScore<s.Away.CurrentMinorScore)s.Away.MajorWin++;
        else{s.Home.MajorTie++;s.Away.MajorTie++;}
        ClearScore(game,false);
    }
}

internal static class MatchDataPagesFixture
{
    public static int Run()
    {
        int checks=0;
        void Expect(bool value,string label){checks++;if(!value)throw new InvalidOperationException(label);}
        Team home=new(Camp.Sur,TeamType.HomeTeam),away=new(Camp.Hun,TeamType.AwayTeam);
        Game game=new(home,away,GameProgress.Free);
        var fifth=new Member(Camp.Sur){Name="Bench"};home.SurMemberList.Add(fifth);
        foreach(var member in home.SurMemberList.Take(4))Expect(MatchDataActions.ToggleMember(home,member),"survivor roster capacity");
        Expect(!MatchDataActions.ToggleMember(home,fifth),"survivor cannot exceed four");
        Expect(MatchDataActions.ToggleMember(home,home.SurMemberList[0]),"survivor off-field");
        Expect(MatchDataActions.ToggleMember(home,fifth),"substitute joins");
        Expect(MatchDataActions.RemoveMember(home,fifth),"remove optional member");
        Expect(!MatchDataActions.RemoveMember(home,home.SurMemberList[0]),"minimum survivor roster");
        var hunter=away.HunMemberList[0];Expect(MatchDataActions.ToggleMember(away,hunter),"hunter on-field");
        var reserve=new Member(Camp.Hun);away.HunMemberList.Add(reserve);
        Expect(!MatchDataActions.ToggleMember(away,reserve),"one active hunter");
        Expect(MatchDataActions.RemoveMember(away,reserve),"remove reserve hunter");
        Expect(!MatchDataActions.RemoveMember(away,hunter),"minimum hunter roster");
        home.Name="Team Alpha";home.ColorHex="#FF1478AA";home.SurMemberList[0].GameId="example";
        var roundtrip=GameJson.ReadTeam(GameJson.WriteTeam(home));
        Expect(roundtrip.Name==home.Name&&roundtrip.ColorHex==home.ColorHex&&roundtrip.SurMemberList.Count==4,"team source-gen JSON");
        MatchDataActions.ApplyResult(game,false,GameResult.Escape4);
        Expect(game.MatchScore.FreeScore.Home.CurrentMinorScore==5&&game.MatchScore.FreeScore.Away.CurrentMinorScore==0,"free four escape");
        MatchDataActions.ApplyResult(game,false,GameResult.Escape3);
        Expect(game.MatchScore.FreeScore.Home.TotalMinorScore==8&&game.MatchScore.FreeScore.Away.TotalMinorScore==1,"free cumulative");
        MatchDataActions.Settle(game);
        Expect(game.MatchScore.FreeScore.Home.MajorWin==1&&game.MatchScore.FreeScore.Home.CurrentMinorScore==0,"settle and clear current");
        MatchDataActions.ApplyResult(game,false,GameResult.Tie);MatchDataActions.Settle(game);
        Expect(game.MatchScore.FreeScore.Home.MajorTie==1&&game.MatchScore.FreeScore.Away.MajorTie==1,"tie both");
        game.GameProgress=GameProgress.Game1FirstHalf;
        MatchDataActions.ApplyResult(game,false,GameResult.Out4);
        var half=game.MatchScore.GetHalf(game.GameProgress,false)!;
        Expect(half.HomeMinorScore==0&&half.AwayMinorScore==5,"mapped standard half");
        game.Swap();Expect(half.HomeMinorScore==0&&half.AwayMinorScore==5,"preserve recorded camp after swap");
        MatchDataActions.ClearScore(game,false);
        Expect(!half.HasResult&&half.SurTeamTypeWhenRecorded==null&&half.HunTeamTypeWhenRecorded==null,"clear result and mapping");
        var data=game.SurPlayerList[0].Data;data.DecodingProgress=" 112% ";Expect(data.DecodingProgress=="112","stat percent normalization");
        MatchDataActions.ApplyStats(data,false,["","2","3","","46"]);Expect(data.DecodingProgress=="112"&&data.PalletStrikes=="2"&&data.Rescues=="3"&&data.ContainmentTime=="46","OCR field order and missing value preservation");
        MatchDataActions.ApplyStats(game.HunPlayer.Data,true,["2","4","6","8","10"]);Expect(game.HunPlayer.Data.Knockdowns=="10"&&game.HunPlayer.Data.TerrorShocks=="8","hunter OCR field order");
        var talent=game.SurPlayerList[0].Talent;talent.BorrowedTime=true;Expect(talent.BorrowedTime,"survivor talent binding");
        game.HunPlayer.Trait=new Trait(TraitType.Blink);Expect(game.HunPlayer.Trait.TraitName==TraitType.Blink,"hunter trait");
        Console.WriteLine($"MatchDataPages: {checks} checks passed");
        return 0;
    }
}
