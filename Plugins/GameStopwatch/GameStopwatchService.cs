// GPL-3.0: portable adaptation of Zero PLFJY's GameStopwatchService,
// reference/Built-inPlugins/neo-bpsys-wpf.GameStopwatch/Services/GameStopwatchService.cs.
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace NeoBPSys.AwAUI.Plugins.GameStopwatch;

public interface IGameStopwatchService : INotifyPropertyChanged
{
    string DisplayText {get;}
    bool IsRunning {get;}
    string TextColor {get;set;}
    string FontFamilyName {get;set;}
    double FontSize {get;set;}
    double WindowSize {get;set;}
    void Start();void Pause();void Reset();
}
public sealed record GameStopwatchSettings(string? TextColor="\u0023FFFFFFFF",string? FontFamilyName="Arial",double FontSize=48,double? WindowSize=320);
[JsonSerializable(typeof(GameStopwatchSettings))]
internal sealed partial class GameStopwatchJsonContext:JsonSerializerContext {}

/// <summary>Monotonic stopwatch, independent from visibility; UI observers lease visual ticks.
/// Settings persist atomically and coalesce color drags (no per-frame I/O).</summary>
public sealed class GameStopwatchService : IGameStopwatchService,IDisposable
{
    readonly object gate=new(),saveGate=new();
    readonly Stopwatch clock=new();
    readonly string settingsPath;
    readonly Timer visualTimer,saveTimer;
    readonly Dictionary<long,Action<string>> observers=[];
    GameStopwatchSettings settings=new();
    long observerId,version,savedVersion,tickCount;
    string lastVisual="";
    bool disposed,visualScheduling;
    public GameStopwatchService(string path){
        settingsPath=Path.GetFullPath(path);
        try{if(File.Exists(settingsPath)&&new FileInfo(settingsPath).Length<=65536){
            var stored=JsonSerializer.Deserialize(File.ReadAllText(settingsPath),GameStopwatchJsonContext.Default.GameStopwatchSettings);
            if(stored!=null)settings=Normalize(stored);
        }}catch(Exception e){LastSettingsError=e.Message;}
        visualTimer=new(_=>VisualTick(),null,Timeout.Infinite,Timeout.Infinite);
        saveTimer=new(_=>FlushSettings(),null,Timeout.Infinite,Timeout.Infinite);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string? LastSettingsError {get;private set;}
    public long VisualTickCount=>Interlocked.Read(ref tickCount);
    public int DisplayObserverCount{get{lock(gate)return observers.Count;}}
    public bool VisualTimerActive{get{lock(gate)return visualScheduling;}}
    public TimeSpan Elapsed{get{lock(gate)return clock.Elapsed;}}
    public static string FormatElapsed(TimeSpan elapsed)=>string.Create(CultureInfo.InvariantCulture,$"{(long)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}");
    public string DisplayText{get{lock(gate)return FormatElapsed(clock.Elapsed);}}
    public bool IsRunning{get{lock(gate)return clock.IsRunning;}}
    public GameStopwatchSettings Snapshot{get{lock(gate)return settings;}}
    static double Clamp(double n,double min,double max,double fallback)=>double.IsFinite(n)?Math.Clamp(n,min,max):fallback;
    public static string NormalizeColor(string? text,string fallback="#FFFFFFFF"){
        var value=text?.Trim();if(string.IsNullOrWhiteSpace(value))return fallback;
        if(value.Length==7&&value[0]=='#'&&value.AsSpan(1).ToString().All(Uri.IsHexDigit))return "#FF"+value[1..].ToUpperInvariant();
        return value.Length==9&&value[0]=='#'&&value.AsSpan(1).ToString().All(Uri.IsHexDigit)?value.ToUpperInvariant():fallback;
    }
    static string NormalizeFont(string? font,string fallback="Arial")=>string.IsNullOrWhiteSpace(font)||font.Length>256||font.Any(char.IsControl)?fallback:font.Trim();
    static GameStopwatchSettings Normalize(GameStopwatchSettings value)=>new(NormalizeColor(value.TextColor),NormalizeFont(value.FontFamilyName),Clamp(value.FontSize,12,300,48),Clamp(value.WindowSize??320,80,4096,320));
    public string TextColor{get=>Snapshot.TextColor!;set=>Set(s=>s with{TextColor=NormalizeColor(value,s.TextColor!)},nameof(TextColor));}
    public string FontFamilyName{get=>Snapshot.FontFamilyName!;set=>Set(s=>s with{FontFamilyName=NormalizeFont(value,s.FontFamilyName!)},nameof(FontFamilyName));}
    public double FontSize{get=>Snapshot.FontSize;set=>Set(s=>s with{FontSize=Clamp(value,12,300,s.FontSize)},nameof(FontSize));}
    public double WindowSize{get=>Snapshot.WindowSize!.Value;set=>Set(s=>s with{WindowSize=Clamp(value,80,4096,s.WindowSize!.Value)},nameof(WindowSize));}
    void Set(Func<GameStopwatchSettings,GameStopwatchSettings> update,string name){
        lock(gate){if(disposed)return;var next=update(settings);if(next==settings)return;settings=next;version++;saveTimer.Change(250,Timeout.Infinite);}
        PropertyChanged?.Invoke(this,new(name));
    }
    public void Start(){bool changed;lock(gate){if(disposed)return;changed=!clock.IsRunning;clock.Start();UpdateVisualTimerLocked();}if(changed)PropertyChanged?.Invoke(this,new(nameof(IsRunning)));PublishDisplay();}
    public void Pause(){bool changed;lock(gate){if(disposed)return;changed=clock.IsRunning;clock.Stop();UpdateVisualTimerLocked();}if(changed)PropertyChanged?.Invoke(this,new(nameof(IsRunning)));PublishDisplay();}
    public void Reset(){lock(gate){if(disposed)return;clock.Reset();UpdateVisualTimerLocked();}PropertyChanged?.Invoke(this,new(nameof(IsRunning)));PublishDisplay();}
    void UpdateVisualTimerLocked(){
        bool enable=!disposed&&clock.IsRunning&&observers.Count>0;
        if(enable==visualScheduling)return;visualScheduling=enable;visualTimer.Change(enable?250:Timeout.Infinite,enable?250:Timeout.Infinite);
    }
    void VisualTick(){lock(gate){if(disposed||!visualScheduling)return;Interlocked.Increment(ref tickCount);}PublishDisplay();}
    void PublishDisplay(){
        string value;KeyValuePair<long,Action<string>>[] targets;
        lock(gate){if(disposed||observers.Count==0)return;value=FormatElapsed(clock.Elapsed);if(value==lastVisual)return;lastVisual=value;targets=observers.ToArray();}
        PropertyChanged?.Invoke(this,new(nameof(DisplayText)));
        foreach(var target in targets){lock(gate){if(disposed||!observers.ContainsKey(target.Key))continue;}try{target.Value(value);}catch(Exception e){Debug.WriteLine(e.Message);}}
    }
    public IDisposable ObserveDisplay(Action<string> observer){
        ArgumentNullException.ThrowIfNull(observer);long id;string value;
        lock(gate){ObjectDisposedException.ThrowIf(disposed,this);id=++observerId;observers.Add(id,observer);value=FormatElapsed(clock.Elapsed);lastVisual=value;UpdateVisualTimerLocked();}
        try{observer(value);}catch{Release(id);throw;}return new Lease(this,id);
    }
    void Release(long id){lock(gate){if(observers.Remove(id)&&!disposed)UpdateVisualTimerLocked();}}
    sealed class Lease(GameStopwatchService owner,long id):IDisposable{GameStopwatchService? target=owner;public void Dispose()=>Interlocked.Exchange(ref target,null)?.Release(id);}
    public void FlushSettings(){
        lock(saveGate){
            GameStopwatchSettings snapshot;long target;
            lock(gate){target=version;if(savedVersion==target)return;snapshot=settings;}
            string? temp=null;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
                temp=settingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                File.WriteAllText(temp,JsonSerializer.Serialize(snapshot,GameStopwatchJsonContext.Default.GameStopwatchSettings));
                File.Move(temp,settingsPath,true);
                lock(gate){savedVersion=target;LastSettingsError=null;}
            }catch(Exception e){lock(gate)LastSettingsError=e.Message;Debug.WriteLine(e.Message);}
            finally{if(temp!=null&&File.Exists(temp))try{File.Delete(temp);}catch(IOException){}}
        }
    }
    public void Dispose(){
        lock(gate){if(disposed)return;disposed=true;clock.Stop();visualScheduling=false;observers.Clear();}
        visualTimer.Dispose();saveTimer.Dispose();FlushSettings();
    }
}
