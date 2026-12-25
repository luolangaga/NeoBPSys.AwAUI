using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core.Services;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    PortableTourCatalog? tourCatalog;
    PortableTourState? tourState;
    readonly PortableTourStateStore tourStore=new();
    PortableTutorialSandbox? tourSandbox;
    IReadOnlyList<(string PackageId,PortableTourStep Step)> tourSteps=[];
    readonly State<int> tourRevision=new(0);
    readonly HashSet<int> practicedTourSteps=[];
    int tourIndex=0,tourPackageIndex=-1;
    bool tourBusy;
    string tourStatus="";
    void ShowTour()=>_ = OpenTourAsync(false);
    void DisposeProductTour(){if(originalTourRunMode)OriginalTourEndRunner();else OriginalTourReset();tourSandbox?.Dispose();tourSandbox=null;}
    async Task InitializeProductTourAsync()
    {
        if(NeoApplication.CaptureTest){if(InitialPage=="original-tour-proof"){await OriginalTourFirstStepProofAsync();return;}BeginTourSpotlightProof();BeginMatchInputProof();return;}
        if(ClassicStartupRequested||!string.IsNullOrWhiteSpace(InitialPackageFile))return;
        await OpenTourAsync(true);
    }
    async Task OpenTourAsync(bool firstRun)
    {
        try
        {
            if(NeoApplication.CaptureTest)return;
            tourCatalog??=PortableTourCatalog.Load();
            tourState??=await tourStore.LoadAsync();
                        if(firstRun&&(originalTourSessionSkipped||originalSuppressUntilStartup||
                tourState.CompletedFlows.TryGetValue(tourCatalog.FlowId,out var completed)&&completed.Version>=tourCatalog.FlowVersion&&completed.CompletionKind==PortableTourCompletionKind.Completed))return;
            // Port-era explicit permanent skip is honored, but review-only is not completion.
            if(firstRun&&tourState.SkippedFlows.Contains(tourCatalog.FlowId))
            {tourState.CompletedFlows[tourCatalog.FlowId]=new(){Version=tourCatalog.FlowVersion,CompletionKind=PortableTourCompletionKind.Completed};await SaveTourStateAsync();return;}
            if(!firstRun)
            {
                originalTourSessionSkipped=false;originalSuppressUntilStartup=false;
                string id=tourCatalog.FlowId;tourState.CompletedFlows.Remove(id);tourState.SkippedFlows.Remove(id);tourState.ReviewedFlows.Remove(id);
                foreach(string key in tourState.CompletedPackages.Where(x=>x.Value.CompletionKind==PortableTourCompletionKind.CoveredByFlow&&x.Value.SourceFlowId==id).Select(x=>x.Key).ToArray())tourState.CompletedPackages.Remove(key);
                await SaveTourStateAsync();
            }
            Root?.Host?.Dispatcher?.Post(()=>{
                try{if(originalTourRunMode)OriginalTourEndRunner();OriginalTourShowWelcome();}
                catch(Exception e){Report(e.Message);}
            });
        }catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>Report("Tutorial: "+e.Message));}
    }
    string TourText(string key,string fallback="")=>tourCatalog is null?fallback:tourCatalog.Resolve(locale.Value,key) is string value&&value!=key?value:fallback.Length>0?fallback:key;
    string TourLabel(string chinese,string english,string japanese)=>locale.Value switch{"en-US"=>english,"ja-JP"=>japanese,_=>chinese};
    void SelectTour(int index,bool restart)
    {
        if(tourCatalog is null||tourState is null||tourBusy)return;
        tourSandbox?.Dispose();
        tourSandbox=new(ResourceRoot,Path.Combine(Path.GetDirectoryName(ResourceRoot)!,"GameRule.json"));
        practicedTourSteps.Clear();tourPackageIndex=index; tourStatus="";
        tourPracticeName="";tourPracticeSearch="";tourPracticeCharacter.Value="";foreach(var picked in tourPracticePicks)picked.Value="";
        if(index<0)tourSteps=tourCatalog.ExpandFirstRun();
        else {var package=tourCatalog.Packages[index];tourSteps=package.Steps.Select(step=>(package.Id,step)).ToArray();}
        string key=TourSelectionId();
        tourIndex=restart?0:Math.Clamp(tourState.Progress.GetValueOrDefault(key),0,Math.Max(0,tourSteps.Count-1));
        if(restart){tourState.Progress.Remove(key);tourState.PracticedSteps.Remove(key);}
        else if(tourState.PracticedSteps.TryGetValue(key,out var previous))practicedTourSteps.UnionWith(previous);
        tourRevision.Value++;
    }
    string TourSelectionId()=>tourPackageIndex<0?tourCatalog!.FlowId:tourCatalog!.Packages[tourPackageIndex].Id;
    async Task SaveTourStateAsync()
    {
        if(tourState is null)return;
        try{if(!NeoApplication.CaptureTest)await tourStore.SaveAsync(tourState);}
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("Tutorial: "+ex.Message));}
    }
    void ChangeTourIndex(int delta)
    {
        if(tourState is null||tourSteps.Count==0||tourBusy)return;
        int next=tourIndex+delta;
        if(next>=tourSteps.Count){CompleteTour();return;}
        tourIndex=Math.Clamp(next,0,tourSteps.Count-1);
        tourState.Progress[TourSelectionId()]=tourIndex;
        tourStatus="";tourRevision.Value++;
        _=SaveTourStateAsync();
    }
    void CompleteTour()
    {
        if(tourCatalog is null||tourState is null)return;
        // Only mark an exercised package complete when all explicit original wait signals were practiced.
        // Browsing/unsupported visual target walkthroughs remain reviewed, not falsely completed.
        bool fullyPracticed=tourSteps.Select((s,i)=>(s.Step,i)).All(s=>s.Step.WaitFor.Length==0||practicedTourSteps.Contains(s.i));
        string key=TourSelectionId();tourState.Progress.Remove(key);
        if(tourPackageIndex<0)
        {
            tourState.ReviewedFlows.Add(key);tourState.SkippedFlows.Remove(key);
            if(fullyPracticed)
            {
                tourState.CompletedFlows[key]=new(){Version=tourCatalog.FlowVersion,CompletionKind=PortableTourCompletionKind.Completed};
                foreach(var id in tourSteps.Select(s=>s.PackageId).Distinct())
                    if(tourCatalog.Packages.FirstOrDefault(p=>p.Id==id) is {} p)
                        tourState.CompletedPackages[id]=new(){Version=p.Version,CompletionKind=PortableTourCompletionKind.CoveredByFlow,SourceFlowId=key};
            }
        }else
        {
            tourState.ReviewedPackages.Add(key);
            if(fullyPracticed)tourState.CompletedPackages[key]=new(){Version=tourCatalog.Packages[tourPackageIndex].Version,CompletionKind=PortableTourCompletionKind.Completed};
        }
        _=SaveTourStateAsync();
        tourSandbox?.Dispose();tourSandbox=null;CloseModal();
        Report(TourLabel("教程已浏览完成，演练数据未写入真实比赛。","Tutorial reviewed. Practice data did not modify the live match.","チュートリアルの閲覧完了。練習データは実際の試合に反映されません。"));
    }
    void SkipTour(bool permanent)
    {
        if(tourState is null||tourCatalog is null||tourBusy)return;
        if(permanent)tourState.SkippedFlows.Add(tourCatalog.FlowId);
        tourState.Progress[TourSelectionId()]=tourIndex;_=SaveTourStateAsync();
        tourSandbox?.Dispose();tourSandbox=null;CloseModal();
    }
    void ResetTutorialProgress()
    {
        if(tourBusy)return;tourState=new PortableTourState();_=SaveTourStateAsync();SelectTour(-1,true);
    }
    static string? TourPage(string owner,string target)
    {
        var key=target.Length>0&&target.EndsWith("Page",StringComparison.Ordinal)?target:owner;
        return key switch{"TeamInfoPage"=>"team","BanSurPage"=>"bansur","BanHunPage"=>"banhun","PickPage"=>"pick",
            "MapBpPage"=>"map","TalentPage"=>"talent","ScorePage"=>"score","SmartBpPage" or "SmartBpModuleContentView" or "RegionEditorWindow"=>"smartbp",
            "GameDataPage"=>"data","FrontManagePage" or "FrontedWindowsView" or "FrontedLayoutPackagesView" or "FrontedDesignerWindow" or "BehaviorPanelView" or "FrontedBehaviorAnimationEditorWindow"=>"front",
            "MainWindow"=>"home",_=>null};
    }
    async Task PracticeTourStep()
    {
        if(tourCatalog is null||tourSandbox is null||tourSteps.Count==0||tourBusy)return;
        tourBusy=true;
        var (packageId,step)=tourSteps[tourIndex];
        string owner=tourCatalog.Packages.FirstOrDefault(p=>p.Id==packageId)?.Owner??"MainWindow";
        int index=tourIndex;
        try
        {
            bool complete=true;
            foreach(var signal in step.WaitFor)
            {
                if(signal.StartsWith("Navigation.",StringComparison.Ordinal))
                {
                    complete=false; // Navigation completion is emitted only by the real NavigationView click.
                }
                else if(!await tourSandbox.PracticeAsync(signal))complete=false;
            }
            Root?.Host?.Dispatcher?.Post(()=>{
                if(tourIndex==index&&complete){practicedTourSteps.Add(index);if(tourState is not null){tourState.PracticedSteps[TourSelectionId()]=new HashSet<int>(practicedTourSteps);_=SaveTourStateAsync();}tourStatus=TourLabel("已在隔离演练中完成。","Completed in the isolated exercise.","隔離された練習で完了しました。");}
                else tourStatus=TourLabel("该步骤需要尚未接入的实际控件/高亮；可先浏览原文。","This step still needs its original interactive target; you can review the instructions.","このステップは元の操作対象が必要です。手順を閲覧できます。");
                tourBusy=false;tourRevision.Value++;
            });
        }catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>{tourBusy=false;tourStatus=e.Message;tourRevision.Value++;});}
    }
    static Node TourButton(string text,Action click,bool accent=false)=>new AwA.FluentUI.Button(text,_=>click()){IsAccent=accent};
    static Node TourTextBlock(string text,string style="font-size:14px;line-height:1.5;white-space:pre-wrap;")=>new Text(text){Style=style};
    Node BuildTourDialog()
    {
        _=tourRevision.Value;
        if(tourCatalog is null||tourState is null||tourSteps.Count==0)return TourTextBlock(TourLabel("教程不可用","Tutorial unavailable","チュートリアルを利用できません"));
        var (packageId,step)=tourSteps[tourIndex];
        var package=tourCatalog.Packages.FirstOrDefault(p=>p.Id==packageId);
        var owner=package?.Owner??"MainWindow";var target=TourPage(owner,step.Target);
        var labels=new[]{TourLabel("原版首次 BP 教程","Original first-run BP tour","初回 BP チュートリアル")}.Concat(tourCatalog.Packages.Select(p=>TourText(p.Steps.FirstOrDefault(s=>s.Kind=="step")?.TitleKey??"",p.Id))).ToArray();
        var stepsPanel=new List<Node>{
            TourTextBlock(TourText(step.TitleKey,step.Kind=="dialogue"?TourLabel("对话","Dialogue","対話"):packageId),"font-size:22px;font-weight:600;white-space:pre-wrap;"),
            TourTextBlock(TourText(step.TextKey)),
            TourTextBlock($"{tourIndex+1} / {tourSteps.Count}","font-size:12px;opacity:0.8;")
        };
        if(step.Target.Length>0)stepsPanel.Add(TourButton(TourLabel("开始原生聚光指引","Start native spotlight","スポットライトを開始"),StartTourSpotlight,true));
        if(step.Target.Length>0)stepsPanel.Add(TourTextBlock(TourLabel("原版目标：","Original target: ","元の対象: ")+step.Target,"font-size:12px;opacity:0.8;"));
        if(target is not null)stepsPanel.Add(TourButton(TourLabel("切换到对应页面","Show corresponding page","対応するページ"),()=>Go(target)));
        if(step.WaitFor.Length>0)stepsPanel.Add(TourButton(TourLabel("在隔离环境演练此步骤","Practice in sandbox","隔離環境で練習"),StartTourSpotlight,true));
        if(tourSandbox is not null)stepsPanel.Add(TourTextBlock(TourLabel("独立演练比赛：","Isolated match: ","隔離練習: ")+tourSandbox.Shared.HomeTeam.Name+" / "+tourSandbox.Shared.AwayTeam.Name+" · "+tourSandbox.Shared.CurrentGame.GameProgress,"font-size:12px;opacity:0.8;"));
        if(tourStatus.Length>0)stepsPanel.Add(TourTextBlock(tourStatus,"font-size:12px;color:#0078d4;"));
        return new Div{Style="display:flex;flex-direction:column;gap:14px;min-width:280px;",Children=[
            TourTextBlock(TourLabel("产品教程","Product tutorial","製品チュートリアル"),"font-size:26px;font-weight:600;"),
            new AwA.FluentUI.ComboBox(labels){SelectedIndex=tourPackageIndex+1,SelectedIndexChanged=i=>{if(i>=0&&i<labels.Length&&i!=tourPackageIndex+1)SelectTour(i-1,false);}},
            new AwA.FluentUI.ScrollViewer(new Div{Style="display:flex;flex-direction:column;gap:10px;min-width:0;",Children=[..stepsPanel]}){Style="height:280px;"},
            new Div{Style="display:flex;flex-direction:row;gap:8px;flex-wrap:wrap;",Children=[
                TourButton(TourLabel("上一页","Back","戻る"),()=>ChangeTourIndex(-1)),
                TourButton(tourIndex==tourSteps.Count-1?TourLabel("完成浏览","Finish review","閲覧完了"):TourLabel("下一页","Next","次へ"),()=>ChangeTourIndex(1),true),
                TourButton(TourLabel("重新开始","Restart","再開"),()=>SelectTour(tourPackageIndex,true)),
                TourButton(TourLabel("稍后继续","Continue later","あとで続ける"),()=>SkipTour(false)),
                TourButton(TourLabel("不再自动提示","Skip first-run","初回の案内をスキップ"),()=>SkipTour(true)),
                TourButton(TourLabel("重置教程","Reset tutorial","チュートリアルをリセット"),ResetTutorialProgress)
            ]}
        ]};
    }
}
