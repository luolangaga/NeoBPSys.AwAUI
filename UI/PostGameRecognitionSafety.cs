using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Enums;
using NeoBPSys.AwAUI.Ocr;
using System.ComponentModel;
using F=AwA.FluentUI;
using Camp=neo_bpsys_wpf.Core.Enums.Camp;
namespace NeoBPSys.AwAUI;

internal sealed class PostGameDataRequestStamp
{
    internal sealed record Slot(Player Player,Member Member,PlayerData Data,Character? Character,string Name,string GameId,Camp Camp,bool OnField,bool Hunter);
    readonly Game source;
    readonly Guid guid;
    readonly GameProgress progress;
    readonly Team surTeam,hunTeam;
    readonly Camp? surCamp,hunCamp;
    readonly TeamType surType,hunType;
    readonly bool bo3;
    readonly Slot[] slots;
    int invalid;
    internal IReadOnlyList<Slot> Slots=>slots;
    internal bool Invalid=>Volatile.Read(ref invalid)!=0;
    internal void Invalidate()=>Interlocked.Exchange(ref invalid,1);
    internal PostGameDataRequestStamp(Game game,bool isBo3)
    {
        source=game;guid=game.Guid;progress=game.GameProgress;surTeam=game.SurTeam;hunTeam=game.HunTeam;
        surCamp=surTeam.Camp;hunCamp=hunTeam.Camp;surType=surTeam.TeamType;hunType=hunTeam.TeamType;bo3=isBo3;
        slots=game.SurPlayerList.Select(p=>Capture(p,false)).Append(Capture(game.HunPlayer,true)).ToArray();
    }
    static Slot Capture(Player p,bool hunter)=>new(p,p.Member,p.Data,p.Character,p.Member.Name,p.Member.GameId,p.Member.Camp,p.Member.IsOnField,hunter);
    internal bool IsCurrent(Game game,bool isBo3)
    {
        if(Invalid||!ReferenceEquals(source,game)||guid!=game.Guid||progress!=game.GameProgress||bo3!=isBo3||
            !ReferenceEquals(surTeam,game.SurTeam)||!ReferenceEquals(hunTeam,game.HunTeam)||
            surCamp!=surTeam.Camp||hunCamp!=hunTeam.Camp||surType!=surTeam.TeamType||hunType!=hunTeam.TeamType||
            game.SurPlayerList.Count+1!=slots.Length)return false;
        for(int i=0;i<slots.Length;i++)
        {
            var slot=slots[i];var p=i==slots.Length-1?game.HunPlayer:game.SurPlayerList[i];
            if(!ReferenceEquals(slot.Player,p)||!ReferenceEquals(slot.Member,p.Member)||!ReferenceEquals(slot.Data,p.Data)||
               !ReferenceEquals(slot.Character,p.Character)||slot.Name!=p.Member.Name||slot.GameId!=p.Member.GameId||
               slot.Camp!=p.Member.Camp||slot.OnField!=p.Member.IsOnField||slot.Hunter!=(i==slots.Length-1))return false;
        }
        return true;
    }
    // Stage rows by immutable slot index; nothing writes until explicit final apply.
    internal bool TryApply(Game game,bool isBo3,IReadOnlyDictionary<int,GameDataTableRow> mapped)
    {
        if(!IsCurrent(game,isBo3)||mapped.Count==0||mapped.Keys.Any(i=>i<0||i>=slots.Length)||
            mapped.Values.Select(r=>r.RowIndex).Distinct().Count()!=mapped.Count)return false;
        foreach(var pair in mapped)MatchDataActions.ApplyStats(slots[pair.Key].Data,slots[pair.Key].Hunter,pair.Value.Values);
        return true;
    }
}
public sealed partial class MainView
{
    sealed class PostGameDataRequest(PostGameDataRequestStamp stamp)
    {
        internal readonly PostGameDataRequestStamp Stamp=stamp;
        readonly CancellationTokenSource source=new();
        internal CancellationToken Token=>source.Token;
        internal bool WorkerDone,Retired;
        internal Func<Node>? Preview;
        internal Window? Owner;
        internal readonly Dictionary<int,GameDataTableRow> Mapping=new();
        internal readonly List<Action> DetachActions=new();
        internal void Retire(){
            if(Retired)return;Retired=true;Stamp.Invalidate();
            foreach(var detach in DetachActions)detach();DetachActions.Clear();
            source.Cancel();if(WorkerDone)source.Dispose();
        }
        internal void Finish(){if(WorkerDone)return;WorkerDone=true;if(Retired)source.Dispose();}
    }
    PostGameDataRequest? postGameDataRequest;
    bool StartPostGameDataRequest(out PostGameDataRequest request)
    {
        if(postGameDataRequest is not null){request=postGameDataRequest;return false;}
        var current=new PostGameDataRequest(new(game,IsBo3())){Owner=classicWindows.LastOrDefault(w=>w.Host?.Window.IsActive==true)};
        postGameDataRequest=current;request=current;dataOcrRunning.Value=true;
        void Invalidate()
        {
            // Invalidate synchronously, even if transient changes are reversed before the UI post.
            current.Stamp.Invalidate();
            Root?.Host?.Dispatcher?.Post(()=>{
                if(!ReferenceEquals(postGameDataRequest,current))return;
                CancelPostGameRecognition(true);Report("对局、阵营或上场成员已变化，本次识别结果已取消。");
            });
        }
        void Watch(INotifyPropertyChanged source,params string[] names)
        {
            PropertyChangedEventHandler onChange=(_,e)=>{if(string.IsNullOrEmpty(e.PropertyName)||names.Contains(e.PropertyName,StringComparer.Ordinal))Invalidate();};
            source.PropertyChanged+=onChange;current.DetachActions.Add(()=>source.PropertyChanged-=onChange);
        }
        void OnSharedChange(object? sender,EventArgs e)=>Invalidate();
        shared.CurrentGameChanged+=OnSharedChange;shared.TeamSwapped+=OnSharedChange;
        shared.GameProgressChanged+=OnSharedChange;shared.IsBo3ModeChanged+=OnSharedChange;
        current.DetachActions.Add(()=>{shared.CurrentGameChanged-=OnSharedChange;shared.TeamSwapped-=OnSharedChange;shared.GameProgressChanged-=OnSharedChange;shared.IsBo3ModeChanged-=OnSharedChange;});
        Watch(game,nameof(Game.GameProgress),nameof(Game.SurTeam),nameof(Game.HunTeam));
        Watch(game.SurTeam,nameof(Team.Camp),nameof(Team.TeamType));Watch(game.HunTeam,nameof(Team.Camp),nameof(Team.TeamType));
        foreach(var slot in current.Stamp.Slots)
        {
            Watch(slot.Player,nameof(Player.Member),nameof(Player.Data),nameof(Player.Character));
            Watch(slot.Member,nameof(Member.Name),nameof(Member.GameId),nameof(Member.Camp),nameof(Member.IsOnField));
        }
        return true;
    }
    bool IsCurrentPostGameRequest(PostGameDataRequest request)
        =>ReferenceEquals(postGameDataRequest,request)&&!request.Retired&&request.Stamp.IsCurrent(game,IsBo3());
    // Parent lifecycle hook: call on page departure/close/unmount. It never cancels independent SmartBP.
    void CancelPostGameRecognition(bool closeOwnedPreview=false)
    {
        var request=postGameDataRequest;if(request is null)return;
        postGameDataRequest=null;
        bool owned=ReferenceEquals(modalContent,request.Preview)&&request.Preview is not null&&modalOpen.Peek();
        request.Mapping.Clear();request.Retire();dataOcrRunning.Value=false;
        if(owned&&closeOwnedPreview)CloseModal();
    }
    // Any unrelated modal replaces/cancels our pending work; opening our result is explicitly exempt.
    void OnPostGameModalOpening(Func<Node> content)
    {
        if(postGameDataRequest is {} r&&!ReferenceEquals(r.Preview,content))CancelPostGameRecognition();
    }
    // Parent modal hook: only dismiss the result modal belonging to the active request.
    void OnPostGameModalClosed()
    {
        if(postGameDataRequest is {} r&&r.Preview is not null&&ReferenceEquals(modalContent,r.Preview))CancelPostGameRecognition();
    }
    // A Classic secondary window owns the request even before its result dialog exists.
    void OnPostGameClassicWindowClosed(Window window)
    {
        if(postGameDataRequest is {} r&&ReferenceEquals(r.Owner,window))CancelPostGameRecognition(true);
    }
    // Parent navigation hook: called before navigating away from whichever page launched recognition.
    void OnPostGameNavigating(string target)
    {
        if(postGameDataRequest is not null&&target!=page.Peek())CancelPostGameRecognition(true);
    }
    void ShowPostGameRecognition(PostGameDataRequest request,PostGameRecognition recognition)
    {
        if(!IsCurrentPostGameRequest(request)){if(ReferenceEquals(postGameDataRequest,request))CancelPostGameRecognition();return;}
        if(recognition.Table.Rows.Count==0){CancelPostGameRecognition();Report("未识别有效统计行，请选择清晰的赛后结算图片。");return;}
        void Reject(){CancelPostGameRecognition(true);Report("对局、阵营或上场成员已变化，本次识别结果已取消。");}
        void Select(int slot,GameDataTableRow row)
        {
            if(!IsCurrentPostGameRequest(request)){Reject();return;}
            if(request.Mapping.ContainsKey(slot)||request.Mapping.Values.Any(r=>r.RowIndex==row.RowIndex))return;
            request.Mapping[slot]=row;Refresh();
        }
        request.Preview=()=>Box("column",Tx("识别结果 · 核对后统一写入","heading"),
            RawText($"已识别 {recognition.Table.Rows.Count} 行 · {recognition.Provider}"),
            Tx("请为识别行选择实际选手。空白字段保留原值。确认前不会修改数据或比分。"),
            Box("column",recognition.Table.Rows.Select(row=>{
                var assigned=request.Mapping.FirstOrDefault(p=>p.Value.RowIndex==row.RowIndex);
                bool mapped=assigned.Value is not null;
                return (Node)new F.Border(DataStack(RawText($"{AppLocale.Text("第")} {row.RowIndex+1} {AppLocale.Text("行")} · {row.PlayerName} {row.CharacterName}","title"),
                    RawText(string.Join(" / ",row.Values.Select(x=>string.IsNullOrWhiteSpace(x)?"—":x))),
                    mapped?Row(RawText(MemberLabel(request.Stamp.Slots[assigned.Key].Player)),
                        new F.Button(AppLocale.Text("取消对应"),_=>{request.Mapping.Remove(assigned.Key);Refresh();}){Id="PostGameUnmap-"+row.RowIndex}):
                        DataWrap(request.Stamp.Slots.Select((s,i)=>(Node)new F.Button((s.Hunter?"监管 ":"求生 ")+MemberLabel(s.Player),_=>Select(i,row)){Id=$"PostGameMap-{row.RowIndex}-{i}",IsEnabled=!request.Mapping.ContainsKey(i)}).ToArray()))){Padding=10,CornerRadius=8,BorderThickness=0,Style=$"background-color:{(dark.Value?"#303030":"#f2f2f2")};"};
            }).ToArray()),
            Row(new F.Button(AppLocale.Text("取消"),_=>CancelPostGameRecognition(true)){Id="PostGameCancel"},
                new F.Button(AppLocale.Text("确认写入"),_=>{
                    if(!IsCurrentPostGameRequest(request)||!request.Stamp.TryApply(game,IsBo3(),request.Mapping)){Reject();return;}
                    int count=request.Mapping.Count;CancelPostGameRecognition(true);Refresh();Report($"已写入 {count} 名选手的赛后数据，比分未更改。");
                }){Id="PostGameApply",IsAccent=true,IsEnabled=request.Mapping.Count>0}));
        ShowModal(request.Preview);
        classicModalOwner=request.Owner;Refresh();
        Report("识别完成，等待手动确认。");
    }
    async Task DataRecognizeImage()
    {
        if(!StartPostGameDataRequest(out var request)){Report("正在识别，请先完成或取消本次任务。");return;}
        try
        {
            var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择赛后统计图片（PNG/BMP）",AllowMultiple=false});
            if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path||request.Token.IsCancellationRequested||!IsCurrentPostGameRequest(request))return;
            Report("正在本地识别赛后数据。");
            var recognition=await RecognizePostGameSelectedAsync(path,request.Token);
            Root?.Host?.Dispatcher?.Post(()=>ShowPostGameRecognition(request,recognition));
        }
        catch(OperationCanceledException) when(request.Token.IsCancellationRequested){}
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>{if(IsCurrentPostGameRequest(request))Report("OCR 识别失败："+ex.Message);});}
        finally{
            Root?.Host?.Dispatcher?.Post(()=>{
                request.Finish();
                if(!ReferenceEquals(postGameDataRequest,request))return;
                dataOcrRunning.Value=false;
                if(request.Preview is null)CancelPostGameRecognition();
            });
        }
    }
}


