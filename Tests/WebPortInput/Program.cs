using AwAUI;
using AwAUI.UI;
using AwAUI.Desktop;
using AwAUI.Platform;
using F=AwA.FluentUI;
sealed class Probe:Component
{
    readonly State<string> webPort=new("19527");F.TextBox? field;Func<string?>? readActual;Func<bool>? stillFocused;
    // Exactly the shared MainView.Field body and WebStreamPage's controlled webPort call site.
    static F.TextBox Field(string text,Action<string> change,string style=""){var box=new F.TextBox{Style=style,Text=text};box.TextChanged=value=>{box.Text=value;change(value);};return box;}
    protected override Node Build(){
        field=Field(webPort.Value,t=>webPort.Value=t,"width:120px;");field.Id="WebPort";
        return new F.StackPanel(new Text("Web Renderer"),field,new F.Button("Start")){Spacing=10,Style="padding:30px;"};
    }
    protected override void OnMount(){
        if(Root?.Host is not {} host)return;F.FluentControls.UseFluentUI(host);var dispatcher=host.Dispatcher;
        _=Task.Run(async()=>{
            async Task Do(Action action){var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();done.SetResult();}catch(Exception ex){done.SetException(ex);}});await done.Task.WaitAsync(TimeSpan.FromSeconds(8));}
            void Check(string expected){var actual=readActual is null?field?.Editor?.Value:readActual();if(webPort.Value!=expected||actual!=expected||(stillFocused is not null&&!stillFocused()))throw new Exception($"expected {expected} actual model={webPort.Value} editor={actual} focused={stillFocused?.Invoke()}");Console.WriteLine("PASS actual port editor + State value = "+expected);}
            void Click(){
                var input=field!.Editor??throw new Exception("actual editor missing");var r=input.GetBoundingClientRect();var p=new Point(r.X+r.Width/2,r.Y+r.Height/2);
                Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,p,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
                Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,p,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
                Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,p,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));
                if(!input.IsFocused)throw new Exception("input was not focused");readActual=()=>input.Value;stillFocused=()=>input.IsFocused;
            }
            try{
                await Task.Delay(700);
                await Do(()=>{Check("19527");Click();Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,PhysicalKey.KeyA,KeyModifiers.Control,false,0,TimeSpan.Zero));Root.Input.DispatchTextInput("2");});
                await Task.Delay(150);await Do(()=>{Check("2");Root!.Input.DispatchTextInput("4");});
                await Task.Delay(150);await Do(()=>{Check("24");Root!.Input.DispatchTextInput("8");});
                await Task.Delay(150);await Do(()=>{Check("248");Root!.Input.DispatchTextInput("0");});
                await Task.Delay(150);await Do(()=>{Check("2480");Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,PhysicalKey.Backspace,KeyModifiers.None,false,0,TimeSpan.Zero));});
                await Task.Delay(150);await Do(()=>Check("248"));
                Console.WriteLine("PASS WebPort actual continuous numeric input with State-triggered re-render and Backspace");
            }catch(Exception ex){Console.WriteLine("FAIL "+ex);Environment.ExitCode=1;}
            finally{await Do(()=>HostWindow?.Close());}
        });
    }
}
sealed class ProbeApp:Application{
    protected override Node CreateMainView()=>new Probe();
    protected override void ConfigureMainWindow(WindowOptions o){o.Size=new Size(450,260);o.ShowInTaskbar=false;o.ShowActivated=false;o.Position=new Point(-3500,-2000);o.StartupLocation=WindowStartupLocation.Manual;}
}
class Program{static int Main(string[] args)=>AwAppBuilder.Create().Run<ProbeApp>(args);}
