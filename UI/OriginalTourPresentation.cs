using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core.Services;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;

// Original FirstRunWelcomeOverlay/DialogueOverlay visual and timing contract from upstream 27d200c.
// The existing spotlight runner owns actual target registration; the introduction does not mutate a match.
public sealed partial class MainView
{
    enum OriginalTourStage { None, Welcome, Dialogue }
    readonly State<OriginalTourStage> originalTourStage=new(OriginalTourStage.None);
    readonly State<bool> originalTourVisible=new(false);
    readonly State<int> originalTourLanguage=new(0);
    readonly State<int> originalDialogueLength=new(0);
    readonly State<bool> originalContinueBright=new(true);
    readonly State<int> originalDialogueRevision=new(0);
    readonly State<bool> originalTourSkipDialog=new(false);
    readonly State<bool> originalSuppressAll=new(false);
    string[] originalDialogueLines=[];
    string originalDialogueSpeaker="";
    int originalLineIndex;
    int originalTourGeneration;
    CancellationTokenSource? originalTourClock;
    bool originalTourSessionSkipped;
    bool originalSuppressUntilStartup;
    Action? originalDialogueFinished;
    static readonly string[] OriginalTourLanguageValues=["system","zh-CN","en-US","ja-JP"];
    static string AlicePath(TutorialAvatarPose pose)=>Path.Combine(ResourceRoot,"Alice",pose switch
    {
        TutorialAvatarPose.LeftTop=>"lt.png", TutorialAvatarPose.LeftBottom=>"lb.png",
        TutorialAvatarPose.RightTop=>"rt.png", TutorialAvatarPose.RightBottom=>"rb.png", _=>"idle.png"
    });
    static Node OriginalAlice(TutorialAvatarPose pose,float width,string style="")
        =>new F.Image(ImageSource.FromFile(AlicePath(pose))){Width=width,Height=width*4/3,Stretch=F.Stretch.Uniform,Style="pointer-events:none;"+style};
    void OriginalTourCancelClock(){originalTourGeneration++;originalTourClock?.Cancel();originalTourClock?.Dispose();originalTourClock=null;}
    void OriginalTourReset()
    {
        OriginalTourCancelClock();originalTourStage.Value=OriginalTourStage.None;originalTourVisible.Value=false;
        originalTourSkipDialog.Value=false;originalDialogueFinished=null;
    }
    void OriginalTourShowWelcome()
    {
        OriginalTourCancelClock();
        originalTourLanguage.Value=settings.Language==neo_bpsys_wpf.Core.Enums.LanguageKey.System?0:locale.Value=="en-US"?2:locale.Value=="ja-JP"?3:1;
        originalTourSkipDialog.Value=false;originalTourVisible.Value=false;originalTourStage.Value=OriginalTourStage.Welcome;
        Root?.RequestAfterLayout(()=>originalTourVisible.Value=true);
    }
    void OriginalTourStart()
    {
        if(originalTourStage.Peek()!=OriginalTourStage.Welcome||!originalTourVisible.Peek())return;
        int generation=originalTourGeneration;
        originalTourVisible.Value=false;
        _=Task.Run(async()=>{await Task.Delay(280);Root?.Host?.Dispatcher?.Post(()=>{
            if(generation!=originalTourGeneration)return;
            if(!CanBeginOriginalTourSandbox())
            {OriginalTourReset();Report(TourLabel("请先结束当前直播、前台窗口和比赛引导再运行导览。","Stop active broadcast, front windows and guidance before starting the tour.","配信、前面ウィンドウ、案内を終了してから開始してください。"));return;}
            ChangeLanguage(OriginalTourLanguageValues[Math.Clamp(originalTourLanguage.Peek(),0,3)]);
            originalTourStage.Value=OriginalTourStage.None;
            SelectTour(-1,true);
            if(!BeginOriginalTourSandbox())
            {tourSandbox?.Dispose();tourSandbox=null;OriginalTourReset();return;}
            originalTourRunMode=true;
            OriginalTourAdvanceIntoStep();
        });});
    }
    void OriginalTourAdvanceIntoStep()
    {
        if(tourSteps.Count==0||tourIndex>=tourSteps.Count){OriginalTourReset();return;}
        var step=tourSteps[tourIndex].Step;
        if(step.Kind=="dialogue")
        {
            OriginalTourShowDialogue(TourText(step.TextKey),(string.IsNullOrWhiteSpace(step.Speaker)||step.Speaker=="neo-bpsys-wpf")?TourLabel("爱丽丝·德罗斯","Alice DeRoss","アリス・デロス"):TourText(step.Speaker!,step.Speaker!),()=>{
                OriginalTourForwardWithoutSpotlight();
            });
        }
        else{OriginalTourReset();_=OriginalTourBeginRealStepAsync();}
    }
    void OriginalTourShowDialogue(string dialogue,string speaker,Action completed)
    {
        OriginalTourCancelClock();originalDialogueSpeaker=speaker;
        originalDialogueLines=dialogue.Replace("\r\n","\n").Split('\n',StringSplitOptions.None);
        if(originalDialogueLines.Length==0)originalDialogueLines=[""];
        originalLineIndex=0;originalDialogueFinished=completed;
        originalTourVisible.Value=false;originalTourStage.Value=OriginalTourStage.Dialogue;
        originalTourSkipDialog.Value=false;originalDialogueLength.Value=0;originalDialogueRevision.Value++;
        Root?.RequestAfterLayout(()=>{originalTourVisible.Value=true;OriginalTourStartLine();});
    }
    void OriginalTourStartLine()
    {
        OriginalTourCancelClock();originalDialogueLength.Value=0;originalContinueBright.Value=true;originalDialogueRevision.Value++;
        int generation=originalTourGeneration,line=originalLineIndex, length=originalDialogueLines[line].Length;
        var clock=originalTourClock=new CancellationTokenSource();var token=clock.Token;
        _=Task.Run(async()=>{
            var watch=System.Diagnostics.Stopwatch.StartNew();int last=-1;bool bright=true;
            try
            {
                while(!token.IsCancellationRequested)
                {
                    int count=Math.Min(length,(int)(watch.Elapsed.TotalMilliseconds/28));
                    bool nextBright=(watch.ElapsedMilliseconds/700)%2==0;
                    if(count!=last||bright!=nextBright)
                    {
                        last=count;bright=nextBright;
                        Root?.Host?.Dispatcher?.Post(()=>{
                            if(generation==originalTourGeneration&&originalTourStage.Peek()==OriginalTourStage.Dialogue)
                            {originalDialogueLength.Value=Math.Max(originalDialogueLength.Peek(),count);originalContinueBright.Value=nextBright;}
                        });
                    }
                    // No render timer after the typewriter completes except the original 700ms continue pulse.
                    await Task.Delay(count<length?28:700,token);
                }
            }catch(OperationCanceledException){}
        });
    }
    void OriginalTourAdvanceDialogue()
    {
        if(originalTourStage.Peek()!=OriginalTourStage.Dialogue||!originalTourVisible.Peek()||originalTourSkipDialog.Peek())return;
        string line=originalDialogueLines[originalLineIndex];
        if(originalDialogueLength.Peek()<line.Length){originalDialogueLength.Value=line.Length;return;}
        if(originalLineIndex+1<originalDialogueLines.Length){originalLineIndex++;OriginalTourStartLine();return;}
        OriginalTourCancelClock();int generation=originalTourGeneration;originalTourVisible.Value=false;
        _=Task.Run(async()=>{await Task.Delay(200);Root?.Host?.Dispatcher?.Post(()=>{
            if(generation!=originalTourGeneration)return;
            var next=originalDialogueFinished;OriginalTourReset();next?.Invoke();
        });});
    }
    void OriginalTourRequestSkip(){if(originalTourStage.Peek()!=OriginalTourStage.None||originalTourRunMode){originalSuppressAll.Value=false;originalTourSkipDialog.Value=true;}}
    void OriginalTourFinishSkip(bool permanent)
    {
        if(originalSuppressAll.Peek())originalSuppressUntilStartup=true;
        if(originalTourRunMode&&tourPackageIndex>=0){OriginalMarkSequenceSkipped(permanent);OriginalTourEndRunner();tourSandbox?.Dispose();tourSandbox=null;return;}
        originalTourSessionSkipped=true;
        if(permanent&&tourCatalog is not null&&tourState is not null)
        {
            string id=tourCatalog.FlowId;
            tourState.CompletedFlows[id]=new(){Version=tourCatalog.FlowVersion,CompletionKind=PortableTourCompletionKind.Completed};
            foreach(var item in tourCatalog.Flow.Where(x=>x.Kind=="package"))
                if(tourCatalog.Packages.FirstOrDefault(x=>x.Id==item.Id) is {} package)
                    tourState.CompletedPackages[package.Id]=new(){Version=package.Version,CompletionKind=PortableTourCompletionKind.CoveredByFlow,SourceFlowId=id};
            tourState.SkippedFlows.Add(id);tourState.Progress.Remove(id);_=SaveTourStateAsync();
        }
        if(originalTourRunMode)OriginalTourEndRunner();else OriginalTourReset();tourSandbox?.Dispose();tourSandbox=null;
    }
    string OriginalTourSurface()=>dark.Peek()?"#202020":"#f3f3f3";
    readonly HashSet<string> originalTourFonts=new(StringComparer.Ordinal);
    string OriginalTourFont()
    {
        string family=locale.Peek()=="en-US"?"NeoTourEssay":"NeoTourPOP";
        if(!originalTourFonts.Contains(family)&&Root?.Host?.Pipeline.TextEngine.Fonts is {} manager)
        {
            string dir=Path.Combine(ResolveFolder("Assets"),"Fonts");
            // AwA FontCollection considers bundled fonts before native system fallback.
            // Pre-register existing platform font files, never copy or distribute them.
            if(originalTourFonts.Add("__SystemFallback"))
            {
                string windowsFonts=Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                foreach(string name in new[]{"msyh.ttc","msyhbd.ttc","YuGothR.ttc","YuGothB.ttc"})
                {
                    string path=Path.Combine(windowsFonts,name);
                    if(File.Exists(path))manager.Register(global::AwAUI.Text.FontSource.FromFile(path));
                }
                Root?.Host?.AddStyleSheet(".original-tour-skip-dialog{font-family:'Segoe UI','Microsoft YaHei UI','Yu Gothic UI';}.original-tour-skip-dialog .af-dialog-body{overflow:hidden;min-height:164px;}.original-tour-skip-dialog .af-dialog-title{font-family:'Segoe UI','Microsoft YaHei UI','Yu Gothic UI';}.original-tour-skip-dialog .af-dialog-command{font-family:'Segoe UI','Microsoft YaHei UI','Yu Gothic UI';}.original-tour-skip-dialog .af-dialog-command:first-child{background-color:#73c2ff;color:#000;border-color:#73c2ff;}.original-tour-skip-dialog .af-dialog-command:last-child{background-color:#2c2c2c;color:#fff;border-color:#333;}","OriginalTourDialog");
            }
            string file=family=="NeoTourEssay"?Path.Combine(dir,"Essay-Text-W01-Italic.ttf"):Directory.EnumerateFiles(dir,"*POP1*.ttf").Single();
            var registration=manager.Register(global::AwAUI.Text.FontSource.FromFile(file),new global::AwAUI.Graphics.Text.FontDescriptor(family));
            if(registration.Faces.Count>0){originalTourFonts.Add(family);Root?.Host?.Pipeline.InvalidateTextLayout();}
        }
        return "font-family:"+family+";";
    }
    Node OriginalTourText(string value,string style)=>new Div{Style="white-space:pre-wrap;"+OriginalTourFont()+style,Children=[new Text(value)]};
    Node OriginalTourSkipButton(bool step=false)=>new F.Button(TourText("Skip","Skip"),_=>OriginalTourRequestSkip()){Id="OriginalTourSkip",Style=OriginalTourFont()+"position:fixed;"+(step?"right:48px;top:40px;min-width:70px;":"right:24px;top:20px;")+"min-height:34px;padding:6px 12px;opacity:.88;z-index:18402;"};
    Node OriginalTourSkipConfirmation()
    {
        return new F.ContentDialog{
            Class="original-tour-skip-dialog",Width=438,Title=TourText("SkipConfirmTitle"),
            IsOpen=originalTourSkipDialog.Value,IsOpenChanged=v=>originalTourSkipDialog.Value=v,IsLightDismissEnabled=false,
            DefaultButton=F.ContentDialogButton.Close,
            Content=new F.StackPanel(
                new Text(TourText(originalTourStage.Peek()==OriginalTourStage.None?"SequenceSkipConfirmDescription":"FirstRunSkipConfirmDescription")),
                new F.CheckBox{Content=TourText("SuppressUntilNextStartup"),IsChecked=originalSuppressAll.Value,IsCheckedChanged=v=>originalSuppressAll.Value=v==true,Id="OriginalTourSuppress"}){Spacing=16},
            PrimaryButtonText=TourText("SkipForCurrentSession"),SecondaryButtonText=TourText("SkipPermanently"),CloseButtonText=TourText("SkipConfirmContinue"),
            PrimaryButtonClick=_=>OriginalTourFinishSkip(false),SecondaryButtonClick=_=>OriginalTourFinishSkip(true)
        };
    }
    Node BuildOriginalTourPresentation()
    {
        var stage=originalTourStage.Value;
        if(stage==OriginalTourStage.None)return new Fragment([]);
        bool visible=originalTourVisible.Value,skip=originalTourSkipDialog.Value;
        var overlayStyle="position:fixed;inset:0;z-index:18400;background:"+(stage==OriginalTourStage.Welcome?"rgba(16,16,16,.90)":"rgba(16,16,16,.82)")+";opacity:"+(visible?"1":"0")+";transition:opacity "+(visible?"240ms":"280ms")+" ease;";
        var nodes=new List<Node>();
        if(stage==OriginalTourStage.Welcome)
        {
            var labels=new[]{TourLabel("跟随系统 / Follow system","Follow system / 跟随系统","システムに従う / Follow system"),"简体中文","English","日本語"};
            var combo=new F.ComboBox(labels){Id="OriginalTourLanguage",SelectedIndex=originalTourLanguage.Value,Style="width:220px;max-width:430px;height:36px;margin-top:12px;"};
            combo.SelectedIndexChanged=i=>{if(i>=0&&i<labels.Length){combo.SelectedIndex=i;originalTourLanguage.Value=i;}};
            var content=new F.StackPanel(
                OriginalTourText(TourText("WelcomeTitle"),"font-size:28px;font-weight:600;text-align:center;"),
                OriginalTourText(TourText("WelcomeDescription"),"font-size:15px;line-height:23px;text-align:center;margin-top:14px;opacity:.80;"),
                OriginalTourText(TourText("LanguageLabel"),"font-size:15px;text-align:center;margin-top:32px;opacity:.80;"),
                combo,
                new F.Button(TourText("StartTour"),_=>OriginalTourStart()){Id="OriginalTourStart",IsAccent=true,Style=OriginalTourFont()+"min-width:140px;height:38px;margin-top:24px;border-radius:6px;background-color:#73c2ff;border-color:#73c2ff;"},
                OriginalTourText(TourText("RestartAvailableHint"),"font-size:12px;opacity:.46;text-align:center;margin-top:16px;")){Style="max-width:430px;align-items:center;justify-content:center;flex:1;"};
            var card=new F.Border(new Div{Style="display:flex;flex-direction:row;align-items:center;justify-content:center;",Children=[content,OriginalAlice(TutorialAvatarPose.Idle,220,"margin:16px;opacity:.96;")]}){Id="OriginalTourWelcomeCard",CornerRadius=8,Style="width:760px;max-width:calc(100vw - 24px);padding:44px 48px;background:"+OriginalTourSurface()+";border:1px solid transparent;box-shadow:0 2px 16px rgba(0,0,0,.35);transform:translateY("+(visible?"0":"16px")+");transition:transform 300ms ease-out;"};
            nodes.Add(new Div{Style=overlayStyle+"display:flex;align-items:center;justify-content:center;",OnClick=_=>{},Children=[card]});
        }
        else
        {
            _=originalDialogueRevision.Value;
            string line=originalDialogueLines.Length==0?"":originalDialogueLines[originalLineIndex];int len=Math.Min(line.Length,originalDialogueLength.Value);
            var block=new F.Border(new F.StackPanel(
                OriginalTourText(originalDialogueSpeaker,"font-size:13px;font-weight:600;opacity:.80;"),
                new Div{Style="position:relative;margin-top:8px;",Children=[OriginalTourText(line,"font-size:20px;line-height:30px;visibility:hidden;"),OriginalTourText(line[..len],"position:absolute;left:0;top:0;right:0;font-size:20px;line-height:30px;")]},
                OriginalTourText(TourText("ClickToContinue"),"font-size:12px;font-weight:600;text-align:right;margin-top:14px;opacity:"+(originalContinueBright.Value?"1":".35")+";transition:opacity 700ms linear;")){Spacing=0}){Id="OriginalTourDialogueCard",CornerRadius=8,Style="width:max-content;min-width:520px;max-width:min(760px,calc(100vw - 96px));padding:18px 24px;background:"+OriginalTourSurface()+";border:1px solid transparent;box-shadow:0 2px 16px rgba(0,0,0,.35);opacity:.94;transform:translateY("+(visible?"0":"24px")+");transition:transform 280ms ease-out;"};
            nodes.Add(new Div{Id="OriginalTourDialogue",Style=overlayStyle+"display:flex;align-items:center;justify-content:center;",OnClick=_=>OriginalTourAdvanceDialogue(),Children=[OriginalAlice(TutorialAvatarPose.Idle,260,"margin:16px;opacity:.98;"),new Div{Style="position:fixed;left:0;right:0;bottom:48px;display:flex;justify-content:center;",Children=[block]}]});
        }
        nodes.Add(OriginalTourSkipButton());
        nodes.Add(OriginalTourSkipConfirmation());
        return new Fragment([..nodes]);
    }
}
