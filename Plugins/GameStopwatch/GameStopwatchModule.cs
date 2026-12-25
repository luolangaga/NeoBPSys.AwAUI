// GPL-3.0 static native adaptation of original GameStopwatch backend/FrontedWindow.
using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using F=AwA.FluentUI;
using SkiaSharp;
using PropertyChangedEventArgs=System.ComponentModel.PropertyChangedEventArgs;
using System.Globalization;
namespace NeoBPSys.AwAUI.Plugins.GameStopwatch;

public sealed class GameStopwatchModule:IDisposable
{
    public const string PluginId="neo_bpsys_wpf.GameStopwatch";
    public const string WindowCanonicalId="plugin:neo_bpsys_wpf.GameStopwatch/A6B4CB0B-354B-4B66-8AB8-2E94C3F0E5D2";
    public const string BackendPageId="B4A6C6B0-5D54-4F43-9E6F-1F5D4BDA7F38";
    readonly bool captureTest;
    Window? overlay;
    OverlayCanvas? canvas;
    bool showing,disposed;
    string locale="zh-CN";
    string[]? fonts;
    public GameStopwatchService Service{get;}
    public Window? OverlayWindow=>overlay;
    public UIRoot? OverlayRoot=>canvas?.RenderRoot;
    public bool IsShowing=>showing;
    public event Action? VisibilityChanged;
    public GameStopwatchModule(string settingsPath,bool captureTest=false){
        Service=new GameStopwatchService(settingsPath);this.captureTest=captureTest;
        Service.PropertyChanged+=OnServiceChanged;
    }
    public Node CreateSettingsPage(string locale="zh-CN"){ObjectDisposedException.ThrowIf(disposed,this);this.locale=locale;return new SettingsView{Module=this,Locale=locale};}
    public string[] FontFamilies(){
        if(fonts!=null)return fonts;
        try{fonts=SKFontManager.Default.FontFamilies.Append("Arial").Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();}
        catch(Exception){fonts=["Arial","Segoe UI","Microsoft YaHei UI"];}
        if(!fonts.Contains(Service.FontFamilyName,StringComparer.OrdinalIgnoreCase))fonts=fonts.Append(Service.FontFamilyName).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
        return fonts;
    }
    static string L(string lang,string key){
        int i=lang.StartsWith("ja",StringComparison.OrdinalIgnoreCase)?2:lang.StartsWith("en",StringComparison.OrdinalIgnoreCase)?1:0;
        string[] texts=key switch{
          "Title"=>["比赛秒表","Game Stopwatch","ゲームストップウォッチ"],
          "Description"=>["控制比赛秒表，并设置前台窗口的显示样式。","Control the game stopwatch and configure the front window appearance.","ストップウォッチを操作し、前面表示を設定します。"],
          "Start"=>["开始","Start","開始"],"Pause"=>["暂停","Pause","一時停止"],"Reset"=>["重置","Reset","リセット"],
          "Open"=>["打开前台窗口","Open Front Window","前面ウィンドウを開く"],"Hide"=>["隐藏前台窗口","Hide Front Window","前面ウィンドウを隠す"],
          "Color"=>["字体颜色","Text color","文字色"],"Font"=>["字体","Font","フォント"],"Size"=>["字号","Font size","フォントサイズ"],
          "Width"=>["窗口尺寸","Window width","ウィンドウ幅"],"Running"=>["计时中","Running","計測中"],"Paused"=>["已暂停","Paused","停止中"],
          "Close"=>["完成","Done","完了"],_=>[key,key,key]};
        return texts[i];
    }
    static Size OverlaySize(GameStopwatchSettings s)=>new((float)s.WindowSize!.Value,(float)Math.Ceiling(s.FontSize*1.25+16));
    public void ShowOverlay(){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(overlay==null){
            var opts=new WindowOptions{Title=L(locale,"Title"),Size=OverlaySize(Service.Snapshot),TransparentBackground=true,
                Decorations=WindowDecorations.None,Resizable=false,ShowInTaskbar=false,ShowActivated=!captureTest,CanActivate=!captureTest,
                StartupLocation=captureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterScreen,Position=captureTest?new Point(-7200,-4800):null};
            var win=new Window(opts);var view=new OverlayCanvas{Module=this};overlay=win;canvas=view;win.Content=view;
            win.NonClientHitTest=_=>WindowHitTestKind.Caption;
            win.Closing+=()=>{if(disposed)return true;HideOverlay();return false;};
            win.Closed+=_=>{view.SetVisible(false);if(ReferenceEquals(overlay,win)){overlay=null;canvas=null;showing=false;VisibilityChanged?.Invoke();}};
        }
        if(showing){overlay.Show();return;}
        showing=true;overlay.Title=L(locale,"Title");overlay.Resize(OverlaySize(Service.Snapshot));
        canvas?.SetVisible(true);overlay.Show();VisibilityChanged?.Invoke();
    }
    public void HideOverlay(){if(!showing)return;showing=false;canvas?.SetVisible(false);overlay?.Hide();VisibilityChanged?.Invoke();}
    void OnServiceChanged(object? sender,PropertyChangedEventArgs e){
        if(disposed||!showing)return;if(e.PropertyName==nameof(Service.DisplayText)||e.PropertyName==nameof(Service.IsRunning))return;
        if(overlay is {} w&&(e.PropertyName==nameof(Service.WindowSize)||e.PropertyName==nameof(Service.FontSize)))w.Resize(OverlaySize(Service.Snapshot));
        canvas?.RefreshAppearance();
    }
    public void Dispose(){if(disposed)return;disposed=true;Service.PropertyChanged-=OnServiceChanged;canvas?.SetVisible(false);showing=false;var win=overlay;overlay=null;canvas=null;win?.Close();Service.Dispose();}
    static (byte A,byte R,byte G,byte B) ReadColor(string text){
        var hex=GameStopwatchService.NormalizeColor(text);
        uint n=uint.Parse(hex.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        return ((byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n);
    }
    static string CssColor(string text){var c=ReadColor(text);return string.Create(CultureInfo.InvariantCulture,$"rgba({c.R},{c.G},{c.B},{c.A/255.0:0.###})");}
    static global::AwAUI.Color PickerColor(string text){var c=ReadColor(text);return global::AwAUI.Color.FromRgba(c.R,c.G,c.B,c.A);}
    static string PickerHex(global::AwAUI.Color c)=>$"#{(byte)Math.Clamp(Math.Round(c.A*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.R*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.G*255),0,255):X2}{(byte)Math.Clamp(Math.Round(c.B*255),0,255):X2}";
    static string SafeFont(string? value)=>"\""+(value??"Arial").Replace("\\","\\\\").Replace("\"","\\\"").Replace(";","").Replace("{","").Replace("}","")+"\"";
    sealed partial class OverlayCanvas:Component
    {
        public required GameStopwatchModule Module{get;init;}
        public UIRoot? RenderRoot=>Root;
        readonly State<string> text=new("00:00");
        readonly State<int> appearance=new(0);
        IDisposable? lease;bool visible,mounted;long generation;
        protected override void OnMount(){
            mounted=true;
            if(Root?.RootElement is {} root){root.SetStyleOverride("background-color","transparent");root.SetStyleOverride("background","transparent");}
            Connect();
        }
        protected override void OnUnmount(){mounted=false;generation++;lease?.Dispose();lease=null;}
        public void SetVisible(bool value){if(value==visible)return;visible=value;generation++;if(!visible){lease?.Dispose();lease=null;return;}appearance.Value++;Connect();}
        public void RefreshAppearance(){if(visible&&mounted)appearance.Value++;}
        void Connect(){
            if(!mounted||!visible||lease!=null||Root?.Host?.Dispatcher is not {} dispatcher)return;
            long g=generation;lease=Module.Service.ObserveDisplay(value=>dispatcher.Post(()=>{if(mounted&&visible&&g==generation)text.Value=value;}));
        }
        protected override Node Build(){
            _=appearance.Value;var s=Module.Service.Snapshot;
            return new Div{Style="width:100%;height:100%;padding:8px;background-color:transparent;overflow:hidden;",Children=[
              new Text(text.Value){Id="GameStopwatchOverlayDisplay",Style=string.Create(CultureInfo.InvariantCulture,$"font-family:{SafeFont(s.FontFamilyName)};font-size:{s.FontSize}px;line-height:{s.FontSize*1.25}px;color:{CssColor(s.TextColor!)};white-space:nowrap;")} ]};
        }
    }
    sealed partial class SettingsView:Component
    {
        public required GameStopwatchModule Module{get;init;}
        public string Locale{get;init;}="zh-CN";
        readonly State<int> revision=new(0);
        readonly State<bool> colorOpen=new(false);
        bool mounted;F.ColorPicker? picker;
        protected override void OnMount(){mounted=true;Module.Service.PropertyChanged+=Changed;Module.VisibilityChanged+=Visibility;}
        protected override void OnUnmount(){mounted=false;Module.Service.PropertyChanged-=Changed;Module.VisibilityChanged-=Visibility;picker=null;}
        void Changed(object? sender,PropertyChangedEventArgs e){
            // The original settings page has no live clock display; no 250ms rebuilds.
            if(e.PropertyName==nameof(GameStopwatchService.DisplayText)||e.PropertyName==nameof(GameStopwatchService.TextColor)&&colorOpen.Peek())return;Visibility();
        }
        void Visibility(){if(mounted)Root?.Host?.Dispatcher?.Post(()=>{if(mounted)revision.Value++;});}
        string T(string key)=>L(Locale,key);
        static F.Button Button(string label,string id,Action action,string style="")=>new(label,_=>action()){Id=id,Style=style};
        static Text Label(string text,string style="")=>new(text){Style=style};
        static Div Row(params Node[] children)=>new(){Style="display:flex;flex-direction:row;flex-wrap:wrap;gap:8px;align-items:center;",Children=[..children]};
        static Div Column(params Node[] children)=>new(){Style="display:flex;flex-direction:column;align-items:flex-start;gap:6px;",Children=[..children]};
        void ToggleColor(){if(colorOpen.Peek()){colorOpen.Value=false;picker=null;revision.Value++;return;}picker=new F.ColorPicker{Id="GameStopwatchColorPicker",DefaultColor=PickerColor(Module.Service.TextColor),ColorChanged=value=>Module.Service.TextColor=PickerHex(value),IsAlphaEnabled=true,IsHexInputVisible=true,IsColorChannelTextInputVisible=true};colorOpen.Value=true;}
        protected override Node Build(){
            _=revision.Value;var s=Module.Service;var open=colorOpen.Value;
            var names=Module.FontFamilies();var selected=Array.FindIndex(names,f=>string.Equals(f,s.FontFamilyName,StringComparison.OrdinalIgnoreCase));
            var font=new F.ComboBox(names){Id="GameStopwatchFont",Style="width:260px;max-width:100%;",SelectedIndex=Math.Max(0,selected),MaxDropDownHeight=280};
            font.SelectedIndexChanged=i=>{if(i>=0&&i<names.Length){font.SelectedIndex=i;s.FontFamilyName=names[i];}};
            var size=new F.NumberBox{Id="GameStopwatchFontSize",Style="width:160px;",Minimum=12,Maximum=300,SmallChange=1,LargeChange=10,Value=s.FontSize,SpinButtonPlacementMode=F.NumberBoxSpinButtonPlacementMode.Inline};
            size.ValueChanged=n=>{s.FontSize=n;size.Value=s.FontSize;};
            var width=new F.NumberBox{Id="GameStopwatchWidth",Style="width:160px;",Minimum=80,Maximum=4096,SmallChange=1,LargeChange=10,Value=s.WindowSize,SpinButtonPlacementMode=F.NumberBoxSpinButtonPlacementMode.Inline};
            width.ValueChanged=n=>{s.WindowSize=n;width.Value=s.WindowSize;};
            var pickerButton=Button(open?T("Close"):s.TextColor,"GameStopwatchColor",ToggleColor,"height:30px;min-width:60px;");
            pickerButton.Children=[new Div{Style="width:25px;height:16px;border:1px solid #888;background-color:"+CssColor(s.TextColor)+";"},Label(open?T("Close"):s.TextColor)];
            var controls=new List<Node>{Label(T("Title"),"font-size:20px;font-weight:600;"),Label(T("Description"),"margin:0 0 8px 0;white-space:normal;"),
              Row(Button(T("Start"),"GameStopwatchStart",s.Start),Button(T("Pause"),"GameStopwatchPause",s.Pause),Button(T("Reset"),"GameStopwatchReset",s.Reset),
                Label(s.IsRunning?T("Running"):T("Paused"),"opacity:.75;")),
              Button(Module.IsShowing?T("Hide"):T("Open"),"GameStopwatchFrontWindow",()=>{if(Module.IsShowing)Module.HideOverlay();else Module.ShowOverlay();}),
              Label(T("Color"),"margin-top:8px;"),pickerButton};
            if(open&&picker!=null)controls.Add(picker);
            controls.AddRange([Label(T("Font"),"margin-top:12px;"),font,Label(T("Size"),"margin-top:12px;"),size,Label(T("Width"),"margin-top:12px;"),width]);
            if(!string.IsNullOrWhiteSpace(s.LastSettingsError))controls.Add(Label(s.LastSettingsError,"color:#c42b1c;"));
            return new Div{Style="padding:10px;overflow:auto;min-height:0;max-height:100%;",Children=[Column(controls.ToArray())]};
        }
    }
}
