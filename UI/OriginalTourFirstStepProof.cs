using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core.Services;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 async Task OriginalTourFirstStepProofAsync()
 {
  if(!NeoApplication.CaptureTest||InitialPage!="original-tour-proof"||Environment.GetEnvironmentVariable("NEOBP_ORIGINAL_TOUR_PROOF")!="1")return;
  if(AppContext.GetData("NeoBPSys.CaptureProfileRoot") is not string profile)return;
  string path=Path.GetFullPath(profile);
  string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
  if(!string.Equals(Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar)),temp,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(path).StartsWith("NeoBPSys.AwAUI-Capture-",StringComparison.Ordinal))return;
  Directory.CreateDirectory(path);
  var dispatcher=Root?.Host?.Dispatcher??throw new InvalidOperationException("Missing proof dispatcher.");
  async Task Ui(Action a){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{a();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(15));}
  IEnumerable<Element> All(Element e){yield return e;foreach(var c in e.Children)foreach(var x in All(c))yield return x;}
  Element Find(UIRoot root,string id)=>All(root.RootElement).FirstOrDefault(x=>x.Id==id&&x.IsVisible)??throw new Exception("missing "+id);
   void Click(UIRoot root,string id){var e=Find(root,id);var r=e.GetBoundingClientRect();var pt=new Point(r.Left+r.Width/2,r.Top+r.Height/2);var hit=root.Input.HitTester?.HitTest(pt);bool match=false;for(var x=hit;x!=null;x=x.Parent)if(x==e){match=true;break;}if(!match)throw new Exception("actual pointer not on "+id+" "+r);void P(RawPointerEventType k,PointerButtons c,PointerButtons h)=>root.Input.DispatchPointer(new RawPointerEvent(k,PointerType.Mouse,62,pt,c,h,KeyModifiers.None,TimeSpan.FromMilliseconds(Environment.TickCount64)));P(RawPointerEventType.Move,PointerButtons.None,PointerButtons.None);P(RawPointerEventType.Down,PointerButtons.Left,PointerButtons.Left);P(RawPointerEventType.Up,PointerButtons.Left,PointerButtons.None);root.RunFrame();}

  try{
   await Task.Delay(600);
   await Ui(()=>{Go("home",false);tourCatalog=PortableTourCatalog.Load();tourState=new();OriginalTourShowWelcome();});
   await Task.Delay(500);await Ui(()=>Click(Root!,"OriginalTourStart"));
   await Task.Delay(500);
   for(int i=0;i<30;i++){bool finished=false;await Ui(()=>{if(originalTourStage.Peek()==OriginalTourStage.Dialogue){Click(Root!,"OriginalTourDialogue");}else if(tourSpotlightOpen.Peek()&&originalTourRunMode)finished=true;});if(finished)break;await Task.Delay(150);}
   await Task.Delay(550);
   await Ui(()=>{
    if(!(originalTourRunMode&&OriginalTourActive&&tourSpotlightOpen.Peek()&&tourSteps[tourIndex].Step.Target=="FrontManagePage"))throw new InvalidOperationException("Welcome did not reach first actual navigation step");
    if(ResolveOriginalTourTarget(Root!,tourSteps[tourIndex].Step)==null||Find(Root!,"OriginalTourStepCard")==null)throw new InvalidOperationException("Actual navigation target/card missing");
    SaveTourProofImage(Root!,Path.Combine(path,"AwA-Step-FrontManage.png"));OriginalTourEndRunner();
   });
   File.WriteAllText(Path.Combine(path,"TOUR_SAFETY_PASS"),"2/2 actual Welcome/dialogue/first spotlight");
  }
  catch(Exception e){File.WriteAllText(Path.Combine(path,"TOUR_SAFETY_FAIL"),e.ToString());}
  finally{await Ui(()=>{if(OriginalTourActive)EndOriginalTourSandbox();});}
 }
}
