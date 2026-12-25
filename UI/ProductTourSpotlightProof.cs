using AwAUI;
using AwAUI.UI;
using System.IO.Compression;
using System.Buffers.Binary;
using neo_bpsys_wpf.Core.Services;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    // Only invoked in explicitly named offscreen --capture-test --page tour-proof.
    // Inputs are dispatched inside this application's own isolated root; OS pointer is untouched.
    bool tourProofStarted;
    void BeginTourSpotlightProof()
    {
        if(tourProofStarted||!NeoApplication.CaptureTest||InitialPage!="tour-proof"||
           Environment.GetEnvironmentVariable("NEOBP_TOUR_FIXTURE_ROOT") is not {} output||
           Root?.Host?.Dispatcher is not {} dispatcher)return;
        tourProofStarted=true;Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task Invoke(Action action){
                var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception e){t.SetException(e);}});
                await t.Task.WaitAsync(TimeSpan.FromSeconds(12));
            }
            void Check(bool value,string label){if(!value)throw new InvalidOperationException(label);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);}
            void SelectStep(string target)
            {
                int package=Array.FindIndex(tourCatalog!.Packages,p=>p.Steps.Any(s=>s.Target==target&&target!="TeamInfoPage"||s.Target==target&&s.TargetKind=="Navigation"));
                if(package<0)throw new InvalidOperationException("Original step missing: "+target);
                SelectTour(package,true);
                tourIndex=Array.FindIndex(tourCatalog.Packages[package].Steps,s=>s.Target==target);
                StartTourSpotlight();
            }
            Element? HitTarget(UIRoot root,Element expected)
            {
                var r=expected.GetBoundingClientRect();
                bool Within(Element? e){for(var current=e;current is not null;current=current.Parent)if(ReferenceEquals(current,expected))return true;return false;}
                foreach(float y in new[]{.5f,.25f,.75f})
                    foreach(float x in new[]{.5f,.25f,.75f})
                    {
                        var hit=root.Input.HitTester?.HitTest(new Point(r.X+r.Width*x,r.Y+r.Height*y));
                        if(Within(hit))return hit;
                    }
                return null;
            }
            try
            {
                await Task.Delay(900);
                await Invoke(()=>{
                    tourCatalog=PortableTourCatalog.Load();tourState=new();Go("home");SelectStep("TeamInfoPage");
                });
                await Task.Delay(900);
                await Invoke(()=>{
                    var root=Root!;var step=tourSteps[tourIndex].Step;
                    Check(tourGeometry.Peek().Found,"actual navigation target geometry");
                    var target=ResolveTourTarget(root,step)!;
                    var hit=HitTarget(root,target);
                    Check(hit is not null,"highlighted navigation receives real root hit-test");
                    Check(!practicedTourSteps.Contains(tourIndex),"before click wait is not complete");
                    SaveTourProofImage(root,Path.Combine(output,"navigation-spotlight.png"));
                    root.Input.DispatchClick(hit!);
                    Check(practicedTourSteps.Contains(tourIndex)&&page.Peek()=="team","native NavigationView click emits matching signal and navigates");
                    SelectStep("HomeTeamNameInput");
                });
                await Task.Delay(900);
                await Invoke(()=>{
                    Check(tourGeometry.Peek().Found,"native team text-box original ID and layout");
                    var root=Root!;
                    SaveTourProofImage(root,Path.Combine(output,"team-input-spotlight.png"));
                    SelectStep("HomeTeamNameConfirmButton");
                });
                await Task.Delay(900);
                string liveName="";
                await Invoke(()=>{
                    var root=Root!;liveName=home.Name;
                    Check(tourGeometry.Peek().Found,"native team confirm original ID");
                    Check(!practicedTourSteps.Contains(tourIndex),"team action waits before explicit exercise");
                    var input=FindTourElement(root.RootElement,e=>e.Id=="TourPracticeTeamNameInput")??throw new InvalidOperationException("Missing sandbox text input");
                    var editor=FindTourElement(input,e=>e.IsFocusable)??throw new InvalidOperationException("Missing focusable sandbox editor");
                    editor.Focus();root.Input.DispatchTextInput("Fixture Home");
                    Check(tourPracticeName=="Fixture Home","native sandbox text input callback");
                    SaveTourProofImage(root,Path.Combine(output,"team-confirm-spotlight.png"));
                    var btn=FindTourElement(root.RootElement,e=>e.Id=="TourPractice-TeamNameConfirmed")??throw new InvalidOperationException("Missing sandbox confirm");
                    var hit=HitTarget(root,btn);
                    Check(hit is not null,"visible sandbox button hit-tests");
                    root.Input.DispatchClick(hit!);
                });
                await Task.Delay(400);
                await Invoke(()=>{
                    Check(practicedTourSteps.Contains(tourIndex),"real isolated action emits completion signal");
                    Check(tourSandbox?.Shared.HomeTeam.Name=="Fixture Home"&&home.Name==liveName,"practice mutation isolated from actual match");
                    CloseTourSpotlight(false);
                    Check(!tourSpotlightOpen.Peek(),"spotlight dismissed");
                });
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }
            catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
            finally{await Invoke(()=>HostWindow?.Close());}
        });
    }
    static void SaveTourProofImage(UIRoot root,string path)
    {
        using var bitmap=root.CaptureSnapshot(2)??throw new InvalidOperationException("No app-owned render surface.");
        var rgba=bitmap.ToRgbaUnpremultiplied();using var dest=new FileStream(path,FileMode.CreateNew);
        dest.Write(new byte[]{137,80,78,71,13,10,26,10});
        void Chunk(string tag,byte[] bytes)
        {
            Span<byte> word=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(word,bytes.Length);dest.Write(word);
            var name=System.Text.Encoding.ASCII.GetBytes(tag);dest.Write(name);dest.Write(bytes);
            uint crc=0xffffffff;foreach(var b in name.Concat(bytes)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}
            BinaryPrimitives.WriteUInt32BigEndian(word,~crc);dest.Write(word);
        }
        byte[] header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,bitmap.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),bitmap.Height);header[8]=8;header[9]=6;Chunk("IHDR",header);
        using var data=new MemoryStream();
        using(var z=new ZLibStream(data,CompressionLevel.Fastest,true))
            for(int y=0;y<bitmap.Height;y++){z.WriteByte(0);z.Write(rgba,y*bitmap.Width*4,bitmap.Width*4);}
        Chunk("IDAT",data.ToArray());Chunk("IEND",[]);
    }
}
