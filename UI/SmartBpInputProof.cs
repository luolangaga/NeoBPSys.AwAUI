using AwAUI;
using AwAUI.UI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    bool smartBpInputProofStarted;
    // Only runs from the app's offscreen capture-test harness, never the user's actual window.
    void BeginSmartBpInputProof()
    {
       if(InitialPage=="smartbp-reactive-proof"){BeginSmartBpReactiveProof();return;}
       if(smartBpInputProofStarted||!NeoApplication.CaptureTest||InitialPage!="smartbp-input-proof"||Environment.GetEnvironmentVariable("NEOBP_SMARTBP_INPUT_FIXTURE_ROOT") is not {} output||Root?.Host?.Dispatcher is not {} dispatcher)return;
       smartBpInputProofStarted=true;Directory.CreateDirectory(output);
       _=Task.Run(async()=>{
          async Task Invoke(Action action){var task=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();task.SetResult();}catch(Exception ex){task.SetException(ex);}});await task.Task.WaitAsync(TimeSpan.FromSeconds(12));}
          var fields=new (string Id,OcrTextDraft Draft,string A,string B)[]{
             ("SmartBpInputModelFolder",ocrModelFolder,"model","Path"),("SmartBpInputLibrary",ocrLibraryPath,"file",".dll"),("SmartBpInputLanguages",ocrLanguages,"chi_sim","+eng"),("SmartBpInputImagePath",ocrImagePath,"test",".png"),
             ("SmartBpInputSampling",ocrSamplingMilliseconds,"15","00"),("SmartBpInputHistorySteps",ocrHistoryStepLimit,"1","2"),
             ("SmartBpInputRegionX",regionX,"1","2.5"),("SmartBpInputRegionY",regionY,"2","3"),("SmartBpInputRegionWidth",regionWidth,"3","4"),("SmartBpInputRegionHeight",regionHeight,"4","5")};
          try{
            await Task.Delay(600);
            await Invoke(()=>{showOcrRegions.Value=true;foreach(var f in fields)f.Draft.Value="";Go("smartbp");Refresh();});
            await Task.Delay(600);
            foreach(var f in fields){
                await Invoke(()=>{var root=Root!;var element=FindTourElement(root.RootElement,e=>e.Id==f.Id)??throw new InvalidOperationException("Missing input "+f.Id);
                   var editor=FindTourElement(element,e=>e.IsFocusable)??throw new InvalidOperationException("Missing focus "+f.Id);editor.Focus();root.Input.DispatchTextInput(f.A);});
                await Task.Delay(80);
                await Invoke(()=>{if(f.Draft.Value!=f.A)throw new InvalidOperationException("First text input failed "+f.Id+" "+f.Draft.Value);Root!.Input.DispatchTextInput(f.B);});
                await Task.Delay(80);
                await Invoke(()=>{if(f.Draft.Value!=f.A+f.B)throw new InvalidOperationException("Focus/second text input failed "+f.Id+" "+f.Draft.Value);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS two actual focused keyboard text events "+f.Id+Environment.NewLine);});
            }
            File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
          }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
          finally{await Invoke(()=>HostWindow?.Close());}
       });
    }
}
