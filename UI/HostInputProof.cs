using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    // Deliberate isolated test mode; never activates user input or writes normal settings.
    void BeginHostInputProof()
    {
        if(!NeoApplication.CaptureTest||InitialPage!="input-proof"||Environment.GetEnvironmentVariable("NEOBP_INPUT_FIXTURE_ROOT") is not {} output||Root?.Host?.Dispatcher is not {} dispatcher)return;
        Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task OnUi(Action action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception ex){t.SetException(ex);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(12));}
            void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);}
            InputElement FindInput(string label){var root=Root!;return FindTourElement(root.RootElement,e=>e is InputElement&&(e.GetAttribute("aria-label")==label||e.GetAttribute("placeholder")==label)) as InputElement??throw new InvalidOperationException("Input not found: "+label);}
            void Click(InputElement input){var root=Root!;var r=input.GetBoundingClientRect();var c=new Point(r.X+r.Width/2,r.Y+r.Height/2);if(root.Input.HitTester?.HitTest(c)is null)throw new InvalidOperationException("Input not hit-testable");root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,c,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));Check(input.IsFocused,"real editable control focused by pointer");}
            void Key(string name,KeyModifiers modifiers=KeyModifiers.None){if(!Enum.TryParse<PhysicalKey>(name,out var key)&&!Enum.TryParse<PhysicalKey>("Key"+name,out key))throw new InvalidOperationException("Unsupported key "+name);Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,key,modifiers,false,0,TimeSpan.Zero));Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Up,key,modifiers,false,0,TimeSpan.FromMilliseconds(1)));}
            void Input(string text)=>Root!.Input.DispatchTextInput(text);
            try{
                await Task.Delay(700);
                await OnUi(()=>{Go("home");});await Task.Delay(300);
                await OnUi(()=>{var edit=FindInput("倒计时秒数");Click(edit);Key("A",KeyModifiers.Control);Input("4");});await Task.Delay(180);
                await OnUi(()=>{var edit=FindInput("倒计时秒数");Check(edit.Value=="4"&&timerInput.Peek()=="4","timer first character survives native redraw actual="+edit.Value+" model="+timerInput.Peek());Input("5");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("倒计时秒数").Value=="45"&&timerInput.Peek()=="45","timer sequential character entry");Key("Backspace");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("倒计时秒数").Value=="4"&&timerInput.Peek()=="4","timer Backspace");Key("A",KeyModifiers.Control);Input("60");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("倒计时秒数").Value=="60"&&timerInput.Peek()=="60","timer select all and replace");StartTimer();Check(shared.CountDownRemainingSeconds>0,"edited timer reaches actual countdown service");StopTimer();Go("pick");});await Task.Delay(400);
                await OnUi(()=>{var edit=FindInput("搜索角色");Click(edit);Input("医");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("搜索角色").Value=="医","role search first Chinese committed text survives redraw");Input("生");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("搜索角色").Value=="医生"&&selectorDrafts.Values.Any(x=>x.Text=="医生"),"role search sequential Chinese text retained and model draft updated");Key("Backspace");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("搜索角色").Value=="医","role search Backspace");Key("A",KeyModifiers.Control);Key("Delete");});await Task.Delay(180);
                await OnUi(()=>{Check(FindInput("搜索角色").Value=="","role search Ctrl+A Delete");Go("home");});await Task.Delay(300);
                await OnUi(()=>Check(FindInput("倒计时秒数").Value=="60","timer value survives navigation redraw"));
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
            finally{await OnUi(()=>HostWindow?.Close());}
        });
    }
}
