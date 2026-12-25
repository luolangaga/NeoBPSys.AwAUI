using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core.Services;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;

// UI rendering of the unmodified upstream layout solver. Execution and safe service routing are separate.
public sealed partial class MainView
{
    readonly Queue<int> originalSequenceRemaining=new();
    string? originalSequenceKey;
    readonly HashSet<string> originalSessionSkippedSequences=new(StringComparer.Ordinal);
    bool originalSequencePending;
    // Called only from real page/navigation and owned child-window loaded callbacks.
    internal void RequestOriginalTourSequence(string key, string? requiredPage=null)
    {
        if(NeoApplication.CaptureTest||originalTourRunMode||originalSequencePending||originalTourStage.Peek()!=OriginalTourStage.None||
            originalSuppressUntilStartup||originalSessionSkippedSequences.Contains(key)||tourCatalog is null||tourState is null)return;
        if(!tourCatalog.Sequences.TryGetValue(key,out var ids))return;
        var pending=ids.Select(id=>Array.FindIndex(tourCatalog.Packages,x=>x.Id==id)).Where(i=>i>=0)
            .Where(i=>{var pack=tourCatalog.Packages[i];return !tourState.CompletedPackages.TryGetValue(pack.Id,out var done)||done.Version<pack.Version;}).ToArray();
        if(pending.Length==0)return;
        originalSequencePending=true;
        Root?.RequestAfterLayout(()=>{
            originalSequencePending=false;
            if(originalTourRunMode||originalTourStage.Peek()!=OriginalTourStage.None||requiredPage is not null&&page.Peek()!=requiredPage||!CanBeginOriginalTourSandbox())return;
            originalSequenceKey=key;originalSequenceRemaining.Clear();foreach(int i in pending.Skip(1))originalSequenceRemaining.Enqueue(i);
            SelectTour(pending[0],true);
            if(!BeginOriginalTourSandbox()){tourSandbox?.Dispose();tourSandbox=null;originalSequenceKey=null;originalSequenceRemaining.Clear();return;}
            originalTourRunMode=true;OriginalTourAdvanceIntoStep();
        });
    }
    void OriginalAutoSequenceForNavigation(string key)
    {
        var sequence=key switch{
            "home"=>"Page.Main","team"=>"Page.TeamInfo","bansur"=>"Page.Bp.BanSur","banhun"=>"Page.Bp.BanHun",
            "pick"=>"Page.Bp.Pick","score"=>"Page.Score","talent"=>"Page.Bp.TalentTrait","data"=>"Page.GameManage",
            "map"=>"Page.Bp.GameGuidance","smartbp"=>"Page.SmartBp.ModuleContent","front"=>"Page.FrontManage",_=>null};
        if(sequence!=null)RequestOriginalTourSequence(sequence,key);
    }
    bool OriginalAdvancePackage()
    {
        if(originalSequenceRemaining.Count==0||tourCatalog is null)return false;
        OriginalTourCancelStep();OriginalTourReset();tourSpotlightOpen.Value=false;
        tourPackageIndex=originalSequenceRemaining.Dequeue();var p=tourCatalog.Packages[tourPackageIndex];
        tourSteps=p.Steps.Select(step=>(p.Id,step)).ToArray();tourIndex=0;practicedTourSteps.Clear();tourRevision.Value++;
        OriginalTourAdvanceIntoStep();return true;
    }
    void OriginalMarkSequenceSkipped(bool permanent)
    {
        if(originalSequenceKey is {} key)originalSessionSkippedSequences.Add(key);
        if(!permanent||tourCatalog is null||tourState is null)return;
        foreach(int i in new[]{tourPackageIndex}.Concat(originalSequenceRemaining).Where(i=>i>=0))
        {
            var p=tourCatalog.Packages[i];
            tourState.CompletedPackages[p.Id]=new(){Version=p.Version,CompletionKind=PortableTourCompletionKind.Completed};
        }
        _=SaveTourStateAsync();
    }
    readonly ProductTourOverlayLayoutEngine originalLayoutEngine=new();
    readonly State<float> originalCardHeight=new(180f);
    readonly State<bool> originalStepVisible=new(false);
    readonly State<bool> originalStepWaiting=new(false);
    readonly State<string> originalStepError=new("");
    bool originalTourRunMode;
    CancellationTokenSource? originalStepCancellation;
    bool originalStepAdvancing;
    int originalStepLifetime;
    bool OriginalIsRoot(UIRoot root,PortableTourStep step)
        =>ReferenceEquals(OriginalTourTargetRoot(step)??Root,root);
    static T TourParse<T>(string? value,T fallback) where T:struct,Enum
        =>Enum.TryParse<T>(value,out var parsed)?parsed:fallback;
    UIRoot? originalTourKeyRoot;
    void OriginalTourAttachKeys(UIRoot root)
    {
        if(ReferenceEquals(originalTourKeyRoot,root))return;
        OriginalTourDetachKeys();originalTourKeyRoot=root;
        root.Input.PreviewKeyDown+=OriginalTourPreviewKeyDown;
        var step=tourSteps[tourIndex].Step;
        if(step.Interaction=="BlockAll")root.RequestAfterLayout(()=>FindTourElement(root.RootElement,e=>e.Id=="OriginalTourSkip")?.Focus());
    }
    void OriginalTourDetachKeys()
    {
        if(originalTourKeyRoot is {} root)root.Input.PreviewKeyDown-=OriginalTourPreviewKeyDown;
        originalTourKeyRoot=null;
    }
    void OriginalTourPreviewKeyDown(KeyEvent e)
    {
        if(originalTourKeyRoot is not {} root||!originalTourRunMode||!tourSpotlightOpen.Peek()||originalTourSkipDialog.Peek()||tourSteps.Count==0)return;
        var step=tourSteps[tourIndex].Step;
        bool InOverlay(Element? node)
        {
            for(;node is not null;node=node.Parent)
                if(node.Id is "OriginalTourStepCard" or "OriginalTourSkip")return true;
            return false;
        }
        if(step.Interaction!="BlockAll"&&!InOverlay(e.Target))return;
        if(e.Key=="Escape"){e.PreventDefault();e.StopPropagation();OriginalTourFinishSkip(false);return;}
        if(e.Key is "Enter" or " " or "Space")
        {
            if(!originalStepWaiting.Peek()&&originalStepError.Peek().Length==0){e.PreventDefault();e.StopPropagation();OriginalTourNext();}
            return;
        }
        if(e.Key=="Tab")
        {
            var candidates=new[]{"OriginalTourStepPrevious","OriginalTourStepNext","OriginalTourSkip"}.Select(id=>FindTourElement(root.RootElement,x=>x.Id==id)).Where(x=>x is {IsFocusable:true}).Cast<Element>().ToArray();
            if(candidates.Length>0)
            {
                int i=Array.IndexOf(candidates,root.FocusManager.FocusedElement);
                // Native Shift+Tab moves backward within the original three buttons.
                int next=i<0?0:(i+(e.Modifiers.HasFlag(global::AwAUI.Platform.KeyModifiers.Shift)?-1:1)+candidates.Length)%candidates.Length;
                candidates[next].Focus();e.PreventDefault();e.StopPropagation();
            }
            return;
        }
        if(step.Interaction=="BlockAll"){e.PreventDefault();e.StopPropagation();}
    }
    internal void OriginalStepMeasure(UIRoot? root)
    {
        if(root is null||!originalTourRunMode||!tourSpotlightOpen.Peek()||tourSteps.Count==0)return;
        var step=tourSteps[tourIndex].Step;if(!OriginalIsRoot(root,step))return; OriginalTourAttachKeys(root);
        var viewport=root.RootElement.GetBoundingClientRect();
        var actual=ResolveOriginalTourTarget(root,step);
        var g=actual is null||!actual.IsAttached?default:ClipSpotlight(actual.GetBoundingClientRect(),actual.GetClippingRect(),viewport.Width,viewport.Height);
        if(g.Found&&step.Target is "HomeTeamNameConfirmButton" or "AwayTeamNameConfirmButton"){
            string inId=step.Target.Replace("ConfirmButton","Input");
            var inEl=FindTourElement(root.RootElement,e=>e.Id==inId);
            if(inEl is not null&&inEl.IsAttached&&inEl.GetBoundingClientRect() is var ib){
                var ig=ClipSpotlight(ib,inEl.GetClippingRect(),viewport.Width,viewport.Height);
                if(ig.Found){float x=Math.Min(g.X,ig.X),y=Math.Min(g.Y,ig.Y),r2=Math.Max(g.X+g.W,ig.X+ig.W),b2=Math.Max(g.Y+g.H,ig.Y+ig.H);g=new TourSpotlightGeometry(x,y,r2-x,b2-y,true);}
            }
        }
        if(g!=tourGeometry.Peek())tourGeometry.Value=g;
        var card=FindTourElement(root.RootElement,e=>e.Id=="OriginalTourStepCard");
        if(card is not null){var h=card.GetBoundingClientRect().Height;if(h>0&&Math.Abs(h-originalCardHeight.Peek())>.75f)originalCardHeight.Value=h;}
    }
    internal Node BuildOriginalTourStep(UIRoot? root)
    {
        if(root is null||!originalTourRunMode||!tourSpotlightOpen.Value||tourSteps.Count==0)return new Fragment([]);
        _=tourRevision.Value;var step=tourSteps[tourIndex].Step;
        if(!OriginalIsRoot(root,step))return new Fragment([]);
        var v=root.RootElement.GetBoundingClientRect();float vw=v.Width,vh=v.Height;
        if(vw<=0||vh<=0)return new Fragment([]);
        var g=tourGeometry.Value;
        if(g.Found){float x=Math.Max(0,g.X-8),y=Math.Max(0,g.Y-8),r=Math.Min(vw,g.X+g.W+8),b=Math.Min(vh,g.Y+g.H+8);g=new(x,y,r-x,b-y,true);}
        double width=Math.Min(380,Math.Max(120,vw-24));
        var safe=new TourLayoutRect(12,12,Math.Max(0,vw-24),Math.Max(0,vh-24));
        var skipRect=new TourLayoutRect(Math.Max(0,vw-118),20,94,54);
        var spot=g.Found?new TourLayoutRect(g.X,g.Y,g.W,g.H):new TourLayoutRect(vw/2-9,vh/2-9,18,18);
        var layout=originalLayoutEngine.Arrange(new(){SafeArea=safe,SpotlightRect=spot,CardDesiredSize=new(width,originalCardHeight.Value),AliceDesiredSize=new(96,128),
            PreferredCardPlacement=step.Placement is "Auto" or "Center"?null:TourParse(step.Placement,ProductTourPlacement.Auto),
            PreferredAlicePlacement=TourParse(step.AvatarPlacement,ProductTourAvatarPlacement.Auto),MinimumGap=16,EdgePadding=12,AliceVisible=true,Obstacles=[skipRect]});
        bool visible=originalStepVisible.Value,wait=originalStepWaiting.Value;
        string opacity="opacity:"+(visible?"1":"0")+";transition:opacity "+(visible?"240ms":"220ms")+" ease;";
        var nodes=new List<Node>();
        if(step.Interaction=="BlockAll")nodes.Add(TourMask(0,0,vw,vh,opacity));
        else if(step.Interaction=="AllowTargetOnly")
        {
            var maskRect=g.Found?g:new TourSpotlightGeometry(vw/2-9,vh/2-9,18,18,true);
            nodes.Add(TourMask(0,0,vw,maskRect.Y,opacity));
            nodes.Add(TourMask(0,maskRect.Y,maskRect.X,maskRect.H,opacity));
            nodes.Add(TourMask(maskRect.X+maskRect.W,maskRect.Y,vw-maskRect.X-maskRect.W,maskRect.H,opacity));
            nodes.Add(TourMask(0,maskRect.Y+maskRect.H,vw,vh-maskRect.Y-maskRect.H,opacity));
        }
        // AllowAll deliberately has no dimming or wheel-blocking masks, exactly as upstream.
        nodes.Add(new Div{Style="position:fixed;z-index:18001;pointer-events:none;left:"+TourPx((float)spot.X)+";top:"+TourPx((float)spot.Y)+";width:"+TourPx((float)spot.Width)+";height:"+TourPx((float)spot.Height)+";border:2px solid #73c2ff;border-radius:8px;box-sizing:border-box;box-shadow:0 0 12px rgba(96,205,255,.33);"+opacity});
        var package=tourSteps[tourIndex].PackageId;
        int index=0,count=0;for(int i=0;i<tourSteps.Count;i++)if(tourSteps[i].PackageId==package){if(i<tourIndex)index++;count++;}
        var body=new List<Node>{
            OriginalTourText(TourText(step.TitleKey),"font-size:18px;font-weight:600;"),
            OriginalTourText(TourText(step.TextKey),"font-size:14px;line-height:21px;opacity:.8;margin-top:8px;"),
            OriginalTourText($"{index+1} / {count}","font-size:12px;font-weight:600;opacity:.60;margin-top:10px;")};
        if(wait)body.Add(OriginalTourText(TourText("WaitingForAction"),"font-size:13px;color:#73c2ff;margin-top:8px;"));
        if(originalStepError.Value.Length>0)body.Add(OriginalTourText(originalStepError.Value,"font-size:13px;line-height:19px;color:#ffb4a8;margin-top:8px;"));
        var buttons=new List<Node>();
        if(index>0)buttons.Add(new F.Button(TourText("Previous","Previous"),_=>OriginalTourPrevious()){Id="OriginalTourStepPrevious",Style=OriginalTourFont()+"min-width:78px;min-height:34px;"});
        buttons.Add(new F.Button(TourText(wait||index<count-1?"Next":"Finish"),_=>OriginalTourNext()){Id="OriginalTourStepNext",IsEnabled=!wait&&originalStepError.Peek().Length==0,IsAccent=!wait,Style=OriginalTourFont()+"min-width:78px;min-height:34px;"});
        body.Add(new Div{Style="display:flex;justify-content:flex-end;gap:8px;margin-top:12px;",Children=[..buttons]});
        float left=(float)Math.Clamp(layout.CardPosition.X,12,Math.Max(12,vw-width-12)),top=(float)Math.Clamp(layout.CardPosition.Y,12,Math.Max(12,vh-originalCardHeight.Peek()-12));
        nodes.Add(new F.Border(new F.StackPanel(body.ToArray()){Spacing=0}){Id="OriginalTourStepCard",Padding=18,CornerRadius=8,Style="position:fixed;z-index:18002;left:"+TourPx(left)+";top:"+TourPx(top)+";width:"+TourPx((float)width)+";max-height:280px;overflow:hidden;background:"+OriginalTourSurface()+";border:1px solid transparent;box-shadow:0 2px 16px rgba(0,0,0,.35);"+opacity});
        if(layout.AliceVisible)nodes.Add(OriginalAlice(TourParse(step.AvatarPose,layout.AlicePose),96,"position:fixed;z-index:18002;left:"+TourPx((float)layout.AlicePosition.X)+";top:"+TourPx((float)layout.AlicePosition.Y)+";"+opacity));
        nodes.Add(OriginalTourSkipButton(true));nodes.Add(OriginalTourSkipConfirmation());
        return new Fragment([..nodes]);
    }
    void OriginalTourCancelStep(){OriginalTourDetachKeys();originalStepLifetime++;originalStepCancellation?.Cancel();originalStepCancellation?.Dispose();originalStepCancellation=null;originalStepVisible.Value=false;originalStepWaiting.Value=false;originalStepError.Value="";}
    async Task<bool> OriginalTourFindTargetAsync(PortableTourStep step,CancellationToken token)
    {
        if(step.TargetKind=="None"||string.IsNullOrEmpty(step.Target))return true;
        long deadline=Environment.TickCount64+Math.Max(1,step.TimeoutMs);int delay=40;
        do
        {
            token.ThrowIfCancellationRequested();
            var t=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Root?.Host?.Dispatcher?.Post(()=>{try{var tRoot=OriginalTourTargetRoot(step);t.TrySetResult(tRoot is not null&&ResolveOriginalTourTarget(tRoot,step) is {IsAttached:true});}catch(Exception e){t.TrySetException(e);}});
            if(await t.Task.WaitAsync(token))return true;
            await Task.Delay(delay,token);delay=Math.Min(400,delay*2);
        }while(Environment.TickCount64<deadline);
        return false;
    }
    async Task OriginalTourBeginRealStepAsync()
    {
        OriginalTourCancelStep();int generation=originalStepLifetime;
        var source=originalStepCancellation=new CancellationTokenSource();var token=source.Token;
        int index=tourIndex;var step=tourSteps[index].Step;
        bool preOk=false,found=false;
        try
        {
            preOk=await ExecuteOriginalTourActionsAsync(step,true,token);
            if(preOk)found=await OriginalTourFindTargetAsync(step,token);
        }
        catch(OperationCanceledException){return;}
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report(ex.Message));}
        if(token.IsCancellationRequested||generation!=originalStepLifetime||index!=tourIndex)return;
        Root?.Host?.Dispatcher?.Post(()=>{
            if(token.IsCancellationRequested||generation!=originalStepLifetime||index!=tourIndex)return;
            if(!preOk||!found&&!step.AllowMissingTarget){OriginalTourFail(TourLabel("原版导览动作或控件未能完成，已退出。","Original tour action or target could not be completed. Tutorial stopped.","元の手順または対象を完了できず、終了しました。"));return;}
            // Optional targets missing in original are skipped; no post action, no fake practice.
            if(!found||step.Kind=="action"){OriginalTourForwardWithoutSpotlight();return;}
            tourSignals.Clear();tourGeometry.Value=default;originalCardHeight.Value=180f;
            tourSpotlightOpen.Value=true;originalStepWaiting.Value=step.WaitFor.Length>0;originalStepError.Value="";
            Root?.RequestAfterLayout(()=>{originalStepVisible.Value=true;if(OriginalTourTargetRoot(step) is {} root){OriginalStepMeasure(root);if(step.Interaction!="BlockAll"&&ResolveOriginalTourTarget(root,step) is {} tgt){var ed=tgt as InputElement??FindTourElement(tgt,e=>e is InputElement) as InputElement;ed?.Focus();}}});
            if(step.WaitFor.Length>0)_=OriginalTourWaitTimeoutAsync(generation,index,step.TimeoutMs,token);
        });
    }
    async Task OriginalTourWaitTimeoutAsync(int generation,int index,int timeout,CancellationToken token)
    {
        try{await Task.Delay(Math.Max(1,timeout),token);Root?.Host?.Dispatcher?.Post(()=>{
            if(generation==originalStepLifetime&&tourIndex==index&&originalStepWaiting.Peek())
                OriginalTourFail(TourLabel("导览等待操作超时。","Tutorial action timed out.","操作待ちがタイムアウトしました。"));
        });}catch(OperationCanceledException){}
    }
    void OriginalTourForwardWithoutSpotlight()
    {
        if(tourIndex+1>=tourSteps.Count){OriginalTourComplete();return;}
        tourIndex++;tourRevision.Value++;OriginalTourAdvanceIntoStep();
    }
    void OriginalTourFail(string message){OriginalTourEndRunner();tourSandbox?.Dispose();tourSandbox=null;Report(message);}
    void OriginalTourComplete()
    {
        if(tourCatalog is not null&&tourState is not null)
        {
            if(tourPackageIndex<0)
            {
                string id=tourCatalog.FlowId;tourState.CompletedFlows[id]=new(){Version=tourCatalog.FlowVersion,CompletionKind=PortableTourCompletionKind.Completed};
                foreach(var item in tourCatalog.Flow.Where(x=>x.Kind=="package"))
                    if(tourCatalog.Packages.FirstOrDefault(x=>x.Id==item.Id) is {} package)
                        tourState.CompletedPackages[package.Id]=new(){Version=package.Version,CompletionKind=PortableTourCompletionKind.CoveredByFlow,SourceFlowId=id};
                tourState.SkippedFlows.Remove(id);tourState.ReviewedFlows.Remove(id);tourState.Progress.Remove(id);
            }
            else {var p=tourCatalog.Packages[tourPackageIndex];tourState.CompletedPackages[p.Id]=new(){Version=p.Version,CompletionKind=PortableTourCompletionKind.Completed};}
            _=SaveTourStateAsync();
        }
        if(tourPackageIndex>=0&&OriginalAdvancePackage())return;
        OriginalTourEndRunner();tourSandbox?.Dispose();tourSandbox=null;
    }
    void OriginalTourSignalCompleted()
    {
        if(!originalTourRunMode)return;
        originalStepWaiting.Value=false;originalStepError.Value="";
        OriginalTourNext();
    }
    void OriginalTourPrevious()=>_=OriginalTourMoveRealStepAsync(-1);
    void OriginalTourNext()=>_=OriginalTourMoveRealStepAsync(1);
    async Task OriginalTourMoveRealStepAsync(int delta)
    {
        if(!originalTourRunMode||originalStepAdvancing||delta<0&&(tourIndex==0||tourSteps[tourIndex-1].PackageId!=tourSteps[tourIndex].PackageId)||delta>0&&(originalStepWaiting.Peek()||originalStepError.Peek().Length>0))return;
        originalStepAdvancing=true;int generation=originalStepLifetime;
        var step=tourSteps[tourIndex].Step;
        try
        {
            if(delta>0&&!await ExecuteOriginalTourActionsAsync(step,false,originalStepCancellation?.Token??CancellationToken.None))
            {originalStepError.Value="Original post-step action failed.";return;}
            originalStepVisible.Value=false;await Task.Delay(220);
            Root?.Host?.Dispatcher?.Post(()=>{
                originalStepAdvancing=false;
                if(generation!=originalStepLifetime)return;
                tourSpotlightOpen.Value=false;
                if(tourIndex+delta>=tourSteps.Count){OriginalTourComplete();return;}
                tourIndex=Math.Clamp(tourIndex+delta,0,tourSteps.Count-1);tourRevision.Value++;
                OriginalTourAdvanceIntoStep();
            });
        }catch(OperationCanceledException){}finally{originalStepAdvancing=false;}
    }
    void OriginalTourEndRunner()
    {
        OriginalTourCancelStep();OriginalTourReset();
        tourSpotlightOpen.Value=false;originalTourRunMode=false;EndOriginalTourSandbox();originalSequenceKey=null;originalSequenceRemaining.Clear();
    }
}
