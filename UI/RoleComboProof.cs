using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    bool roleComboProofStarted;
    void BeginRoleComboProof(string output)
    {
        if(roleComboProofStarted||!NeoApplication.CaptureTest||Root?.Host?.Dispatcher is not {} dispatcher)return;
        roleComboProofStarted=true;
        Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task Ui(Action a){var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{a();done.SetResult();}catch(Exception e){done.SetException(e);}});await done.Task.WaitAsync(TimeSpan.FromSeconds(10));}
            void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+name+Environment.NewLine);}
            Element Find(Func<Element,bool> f)=>FindTourElement(Root!.RootElement,f)??throw new InvalidOperationException("Element not found");
            string comboId="SurC0Combo";
            Element Combo()=>Find(e=>e.Id==comboId);
            InputElement Editor()=>FindTourElement(Combo(),e=>e is InputElement) as InputElement??throw new Exception("Role input missing");
            Element Popup()=>Find(e=>e.GetAttribute("part")=="popup"&&e.GetAttribute("class")?.Contains("aw-autocomplete-box-popup",StringComparison.Ordinal)==true);
            void Click(Element e){var r=e.GetBoundingClientRect();var c=new Point(r.X+r.Width/2,r.Y+r.Height/2);var root=Root!;var hit=root.Input.HitTester?.HitTest(c);bool match=false;for(var p=hit;p is not null;p=p.Parent)if(ReferenceEquals(p,e)){match=true;break;}Check(match,"native hit "+e.Id+" "+e.GetAttribute("part"));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,c,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));}
            void Key(PhysicalKey key,KeyModifiers mods=KeyModifiers.None){Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,key,mods,false,0,TimeSpan.FromMilliseconds(3)));Root.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Up,key,mods,false,0,TimeSpan.FromMilliseconds(4)));}
            try{
                await Task.Delay(1000);await Ui(()=>Go("bansur"));await Task.Delay(600);
                await Ui(()=>{var editor=Editor();Check(editor.Value=="","actual role editor initially empty");var toggle=FindTourElement(Combo(),e=>e.GetAttribute("class")?.Contains("aw-autocomplete-box-button",StringComparison.Ordinal)==true)??throw new Exception("Role arrow missing");Click(toggle);});await Task.Delay(500);
                await Ui(()=>{var popup=Popup();Check(popup.GetAttribute("data-fw-editable-combo") is not null,"actual Fluent editable popup");Check(popup.Children.Count>10&&popup.ScrollController is {} sc&&sc.MaxOffset.Y>0,"role list contains actual overflowing portraits");var r=popup.GetBoundingClientRect();File.WriteAllText(Path.Combine(output,"popup.txt"),$"{r.X},{r.Y},{r.Width},{r.Height}");SaveTourProofImage(Root!,Path.Combine(output,"RoleComboboxOpen.png"));var center=new Point(r.X+r.Width/2,r.Y+r.Height/2);Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Wheel,PointerType.Mouse,1,center,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(10),wheelDeltaY:-120,preciseWheel:true));});await Task.Delay(450);
                await Ui(()=>{Check(Popup().ScrollController?.OffsetY>0,"native wheel scrolls portrait list");SaveTourProofImage(Root!,Path.Combine(output,"RoleScrolled.png"));Click(Editor());Key(PhysicalKey.KeyA,KeyModifiers.Control);Root!.Input.DispatchTextInput("binghuan");});await Task.Delay(450);
                await Ui(()=>{var popup=Popup();Check(popup.Children.Count==1,"pinyin filter keeps only matching real role");Click(popup.Children[0]);});await Task.Delay(450);
                await Ui(()=>{Check(Editor().Value=="\u75C5\u60A3","role selection updates native editor");Click(Find(e=>e.Id=="SurC0Confirm"));});await Task.Delay(500);
                await Ui(()=>{Check(game.CurrentSurBannedList[0]?.Name=="\u75C5\u60A3","real confirm commits domain ban");SaveTourProofImage(Root!,Path.Combine(output,"RoleConfirmed.png"));});
                await Ui(()=>{SetSettingsTheme(false);comboId="SurC1Combo";});await Task.Delay(450);
                await Ui(()=>{Check(Editor().Value=="","light theme second role editor initially empty");Click(FindTourElement(Combo(),e=>e.GetAttribute("class")?.Contains("aw-autocomplete-box-button",StringComparison.Ordinal)==true)??throw new Exception("Role arrow missing"));});await Task.Delay(500);
                await Ui(()=>{Check(Popup().ScrollController?.MaxOffset.Y>0,"light mode actual overflowing popup");SaveTourProofImage(Root!,Path.Combine(output,"RoleLightOpen.png"));Click(Editor());Key(PhysicalKey.Escape);});await Task.Delay(250);
                await Ui(()=>Check(Editor().GetAttribute("aria-expanded")!="true","Escape closes actual role popup"));
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}finally{await Ui(()=>HostWindow?.Close());}
        });
    }
}