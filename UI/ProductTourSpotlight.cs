using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using System.Globalization;
using F=AwA.FluentUI;

namespace NeoBPSys.AwAUI;

/// <summary>Native layout-backed tutorial geometry. No screenshot, reflection or desktop capture.</summary>
public sealed partial class MainView
{
    readonly State<bool> tourSpotlightOpen=new(false);
    readonly State<TourSpotlightGeometry> tourGeometry=new(default(TourSpotlightGeometry));
    readonly HashSet<string> tourSignals=new(StringComparer.Ordinal);
    int tourSpotlightGeneration;
    string tourPracticeName="",tourPracticeSearch="";
    readonly State<string> tourPracticeCharacter=new("");
    readonly State<string>[] tourPracticePicks=Enumerable.Range(0,4).Select(_=>new State<string>("")).ToArray();
    bool tourScrollRequested;
    readonly record struct TourSpotlightGeometry(float X,float Y,float W,float H,bool Found);
    static TourSpotlightGeometry ClipSpotlight(Rect bounds,Rect clip,float vx,float vy)
    {
        float left=Math.Max(0,Math.Max(bounds.X,clip.X)),top=Math.Max(0,Math.Max(bounds.Y,clip.Y));
        float right=Math.Min(vx,Math.Min(bounds.X+bounds.Width,clip.X+clip.Width));
        float bottom=Math.Min(vy,Math.Min(bounds.Y+bounds.Height,clip.Y+clip.Height));
        return right>left&&bottom>top?new(left,top,right-left,bottom-top,true):default;
    }
    static string? NavigationTourSignal(PortableTourStep step,string target)
        =>step.TargetKind=="Navigation"&&TourPage("MainWindow",step.Target)==target
            ?step.WaitFor.FirstOrDefault(x=>x.StartsWith("Navigation.",StringComparison.Ordinal)):null;
    internal static void RunTourSpotlightChecks()
    {
        int count=0;
        void Check(bool ok,string label){if(!ok)throw new InvalidOperationException("Spotlight: "+label);count++;}
        var g=ClipSpotlight(new Rect(100,50,100,70),new Rect(0,0,400,300),400,300);
        Check(g.Found&&g.X==100&&g.Y==50&&g.W==100&&g.H==70,"actual logical geometry");
        g=ClipSpotlight(new Rect(-10,260,100,100),new Rect(0,220,300,80),400,320);
        Check(g.Found&&g.X==0&&g.Y==260&&g.W==90&&g.H==40,"clips to scroller and viewport");
        Check(!ClipSpotlight(new Rect(500,500,20,20),new Rect(0,0,400,300),400,300).Found,"outside target remains missing");
        Check(!ClipSpotlight(new Rect(0,0,50,20),Rect.Empty,400,300).Found,"unmounted target remains missing");
        var catalog=PortableTourCatalog.Load();
        var step=catalog.Packages.SelectMany(p=>p.Steps).First(s=>s.Target=="TeamInfoPage"&&s.TargetKind=="Navigation");
        Check(NavigationTourSignal(step,"team")=="Navigation.TeamInfo.Opened","exact navigation signal");
        Check(NavigationTourSignal(step,"score")==null,"other navigation cannot complete step");
        Check(NavigationTourSignal(step with{TargetKind="Name"},"team")==null,"non-navigation cannot complete by navigation");
        var visited=new HashSet<string>(StringComparer.Ordinal);
        Check(!step.WaitFor.All(visited.Contains),"no prebuffered completion");
        visited.Add(NavigationTourSignal(step,"team")!);
        Check(step.WaitFor.All(visited.Contains),"actual expected signal gate");
        Console.WriteLine($"ProductTour spotlight: {count}/{count} geometry and signal checks passed.");
    }

    // Stable original WPF target names are carried by actual native elements, not layout wrappers.
    static T TourTarget<T>(T node,string target) where T:Node
    {
        if(node is FrontedInputField input)input.TargetId=target;
        else if(node is global::AwAUI.Controls.Control c)c.Id=target;
        else if(node is ElementNode e)e.Id=target;
        return node;
    }
    void StartTourSpotlight()
    {
        if(tourSteps.Count==0||tourBusy)return;
        tourSignals.Clear();tourScrollRequested=false;tourGeometry.Value=default;
        tourPracticeName=tourSandbox?.Shared.HomeTeam.Name??"";
        tourSpotlightGeneration++;
        var (packageId,step)=tourSteps[tourIndex];
        var owner=tourCatalog?.Packages.FirstOrDefault(p=>p.Id==packageId)?.Owner??"MainWindow";
        CloseModal();
        if(step.TargetKind!="Navigation"&&TourPage(owner,step.Target) is {} target){if(target=="front")GoFrontTab(step.Target is "LayoutPackageList" or "ActiveLayoutPackagePanel"?1:0,animate:false);if(owner=="RegionEditorWindow")showOcrRegions.Value=true;Go(target,animate:false);}
        tourSpotlightOpen.Value=true;
        Root?.RequestAfterLayout(()=>{if(Root is {} root)OnTourLayoutCompleted(root);});
    }
    void CloseTourSpotlight(bool reopen=true)
    {
        tourSpotlightGeneration++;tourSignals.Clear();tourSpotlightOpen.Value=false;
        tourGeometry.Value=default;
        if(reopen)ShowModal(BuildTourDialog);
    }
    void DisposeTourSpotlight()
    {
        tourSpotlightGeneration++;tourSignals.Clear();tourSpotlightOpen.Value=false;tourGeometry.Value=default;
    }
    void MoveTourSpotlight(int delta)
    {
        if(tourBusy)return;
        if(delta>0&&tourIndex==tourSteps.Count-1){CloseTourSpotlight(false);CompleteTour();return;}
        ChangeTourIndex(delta);StartTourSpotlight();
    }
    static Element? FindTourElement(Element parent,Func<Element,bool> predicate)
    {
        var pending=new Stack<Element>();pending.Push(parent);
        while(pending.Count>0)
        {
            var element=pending.Pop();
            if(element.HasClass("fw-page-exit"))continue;
            if(predicate(element))return element;
            foreach(var child in element.Children.Reverse())pending.Push(child);
        }
        return null;
    }
    Element? ResolveTourTarget(UIRoot root,PortableTourStep step)
    {
        if(string.IsNullOrWhiteSpace(step.Target))return null;
        if(step.TargetKind=="Navigation")
        {
            var key=TourPage("MainWindow",step.Target);
            if(key is null)return null;
            var item=navItems?.FirstOrDefault(x=>Equals(x.Tag,key));
            if(item is null)return null;
            return FindTourElement(root.RootElement,e=>e.HasClass("fl-nav-row")&&e.GetAttribute("aria-label")==item.Content);
        }
        // Explicit registered IDs are the only native Name/Tag mappings; unavailable legacy targets stay unverified.
        return FindTourElement(root.RootElement,e=>e.Id==step.Target);
    }
    void OnTourLayoutCompleted(UIRoot root)
    {
        if(originalTourRunMode){OriginalStepMeasure(root);return;}
        if(!tourSpotlightOpen.Peek()||tourSteps.Count==0)return;
        var step=tourSteps[tourIndex].Step;
        var target=ResolveTourTarget(root,step);
        if(target is null||!target.IsAttached){if(tourGeometry.Peek().Found)tourGeometry.Value=default;return;}
        var bounds=target.GetBoundingClientRect();var clip=target.GetClippingRect();
        float vx=viewportW.Peek(),vy=viewportH.Peek();
        var g=ClipSpotlight(bounds,clip,vx,vy);
        if((!g.Found||g.W<Math.Min(20,bounds.Width)||g.H<Math.Min(20,bounds.Height))&&!tourScrollRequested&&target.GetScrollContainer() is {} scroll)
        {
            tourScrollRequested=true;
            _=scroll.ScrollTo(scroll.OffsetX,scroll.OffsetY+bounds.Y-Math.Max(24,clip.Y+24));
            return;
        }
        var old=tourGeometry.Peek();
        if(old.Found!=g.Found||Math.Abs(old.X-g.X)>.75f||Math.Abs(old.Y-g.Y)>.75f||Math.Abs(old.W-g.W)>.75f||Math.Abs(old.H-g.H)>.75f)
            tourGeometry.Value=g;
    }
    // Must be dispatched by the NavigationView's genuine click/keyboard selection callback only.
    void NotifyTourNavigation(string target)
    {
        if(!tourSpotlightOpen.Peek()||tourSteps.Count==0){OriginalAutoSequenceForNavigation(target);return;}
        var step=tourSteps[tourIndex].Step;

        var signal=NavigationTourSignal(step,target);
        if(signal is not null)NotifyTourSignal(signal);
    }
    // The caller must emit only after a successful user action; no automatic navigation or timer emits here.
    void NotifyTourSignal(string signal)
    {
        if(!tourSpotlightOpen.Peek()||tourSteps.Count==0)return;
        var waits=tourSteps[tourIndex].Step.WaitFor;
        if(!waits.Contains(signal,StringComparer.Ordinal)||!tourSignals.Add(signal))return;
        if(waits.All(tourSignals.Contains))
        {
            practicedTourSteps.Add(tourIndex);if(originalTourRunMode){OriginalTourSignalCompleted();return;}
            if(tourState is not null){tourState.PracticedSteps[TourSelectionId()]=new(practicedTourSteps);_=SaveTourStateAsync();}
            tourStatus=TourLabel("已完成实际操作","Actual interaction completed","実際の操作が完了しました");
            tourRevision.Value++;
        }
    }
    async Task CommitTourPracticeAsync(string signal,Func<Task<bool>> operation)
    {
        if(tourBusy||!tourSpotlightOpen.Peek())return;
        int generation=tourSpotlightGeneration;int index=tourIndex;
        tourBusy=true;
        try
        {
            bool okay=await operation();
            Root?.Host?.Dispatcher?.Post(()=>{
                tourBusy=false;
                if(generation!=tourSpotlightGeneration||index!=tourIndex)return;
                if(okay)NotifyTourSignal(signal);
                else {tourStatus=TourLabel("尚未完成要求的操作","The required action did not complete","必要な操作が完了していません");tourRevision.Value++;}
            });
        }
        catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>{tourBusy=false;if(generation==tourSpotlightGeneration){tourStatus=ex.Message;tourRevision.Value++;}});}
    }
    Node TourPracticePanel(PortableTourStep step)
    {
        var sandbox=tourSandbox!;
        var stack=new List<Node>{TourTextBlock(TourLabel("隔离演练（不会修改实际比赛）","Isolated exercise (live match untouched)","隔離演習（本番試合は変更しません）"),"font-size:12px;opacity:.8;")};
        foreach(var signal in step.WaitFor)
        {
            Node Commit(string label,Func<Task<bool>> action)=>new F.Button(label,e=>{_ = CommitTourPracticeAsync(signal,action);}){Id="TourPractice-"+signal,IsAccent=true,IsEnabled=!tourBusy&&!tourSignals.Contains(signal)};
            switch(signal)
            {
                case "TeamNameConfirmed":
                    stack.Add(DataEditable(new F.TextBox{Id="TourPracticeTeamNameInput",Text=tourPracticeName,PlaceholderText=TourLabel("输入练习队名","Enter practice team name","練習チーム名"),TextChanged=s=>tourPracticeName=s}));
                    stack.Add(Commit(TourLabel("确认练习队名","Confirm practice team name","練習チーム名を確定"),()=>{if(string.IsNullOrWhiteSpace(tourPracticeName))return Task.FromResult(false);sandbox.Shared.HomeTeam.Name=tourPracticeName.Trim();return Task.FromResult(true);}));
                    break;
                case "GameProgressSelected.Bo1FirstHalf":
                    stack.Add(new F.ComboBox(TourLabel("自由对局","Free match","自由試合"),TourLabel("BO1 上半场","BO1 first half","BO1 前半"),TourLabel("BO1 下半场","BO1 second half","BO1 後半")){
                        SelectedIndex=sandbox.Shared.CurrentGame.GameProgress==GameProgress.Game1FirstHalf?1:sandbox.Shared.CurrentGame.GameProgress==GameProgress.Game1SecondHalf?2:0,
                        SelectedIndexChanged=i=>{if(i>=0)sandbox.Shared.CurrentGame.GameProgress=i==1?GameProgress.Game1FirstHalf:i==2?GameProgress.Game1SecondHalf:GameProgress.Free;if(i>=0){tourRevision.Value++;if(i==1)NotifyTourSignal(signal);}}
                    });
                    break;
                case "CharacterSelector.SearchCommitted":
                    stack.Add(DataEditable(new F.TextBox{Text=tourPracticeSearch,PlaceholderText=TourLabel("输入角色名称","Enter character name","キャラクター名"),TextChanged=s=>tourPracticeSearch=s}));
                    stack.Add(Commit(TourLabel("搜索角色","Search character","検索"),()=>{
                        var character=sandbox.Selection.ResolveCharacterDetailed(tourPracticeSearch,Camp.Sur);
                        return Task.FromResult(character.IsAutoApplySafe);
                    }));
                    break;
                case "CharacterSelector.SelectionConfirmed":
                    var names=sandbox.Shared.SurCharaDict.Values.Select(c=>c.Name).Distinct().ToArray();
                    stack.Add(new F.ComboBox(names){SelectedIndex=Array.IndexOf(names,tourPracticeCharacter.Value),SelectedIndexChanged=i=>{if(i>=0&&i<names.Length)tourPracticeCharacter.Value=names[i];}});
                    stack.Add(Commit(TourLabel("确认角色","Confirm character","キャラクター確定"),async()=>{
                        var c=sandbox.Shared.SurCharaDict.Values.FirstOrDefault(c=>c.Name==tourPracticeCharacter.Peek());if(c is null)return false;
                        await sandbox.Selection.BanCharacterAsync(Camp.Sur,0,c,false);return true;
                    }));
                    break;
                case "PickSurvivorSlotsCompleted":
                    var candidates=sandbox.Shared.SurCharaDict.Values.Select(c=>c.Name).Distinct().ToArray();
                    for(int i=0;i<4;i++)
                    {
                        int slot=i;
                        stack.Add(new F.ComboBox(candidates){SelectedIndex=Array.IndexOf(candidates,tourPracticePicks[slot].Value),SelectedIndexChanged=id=>{if(id>=0&&id<candidates.Length)tourPracticePicks[slot].Value=candidates[id];}});
                    }
                    stack.Add(Commit(TourLabel("确认四个角色","Confirm all four characters","4 人のキャラを確定"),async()=>{
                        var selected=tourPracticePicks.Select(p=>p.Peek()).ToArray();
                        if(selected.Any(string.IsNullOrWhiteSpace)||selected.Distinct().Count()!=4)return false;
                        var picks=selected.Select(name=>sandbox.Shared.SurCharaDict.Values.FirstOrDefault(c=>c.Name==name)).ToArray();
                        if(picks.Any(c=>c is null))return false;
                        for(int i=0;i<picks.Length;i++)await sandbox.Selection.SelectSurvivorAsync(i,picks[i]!,false,true);
                        return true;
                    }));
                    break;
                case "ScoreChanged":
                    var scoreButtons=new List<Node>();foreach(var preset in DataScoreResults)
                        scoreButtons.Add(Commit(preset.Label,()=>{if(sandbox.Score.IsFreeMode)sandbox.Score.ApplyFreeResultPreset(preset.Result);else sandbox.Score.SetCurrentHalfResult(preset.Result);return Task.FromResult(true);}));
                    stack.Add(new F.WrapPanel(scoreButtons.ToArray()){Spacing=4});
                    break;
                case "TeamJsonImported.Home":case "TeamJsonImported.Away":
                    stack.Add(Commit(TourLabel("导入演练示例 JSON","Import exercise sample JSON","演習用 JSON を読込"),()=>sandbox.PracticeAsync(signal)));break;
                case "GameGuidanceStarted":case "GuidanceNextClicked":case "GameGuidanceStopped":case "NewGameCreated":case "GameGuidance.NextGameClicked":
                    var label=signal switch{"GameGuidanceStarted"=>TourLabel("开始演练引导","Start practice guidance","演習開始"),"GuidanceNextClicked"=>TourLabel("下一步","Next guidance step","次へ"),"GameGuidanceStopped"=>TourLabel("停止引导","Stop guidance","ガイド停止"),_=>TourLabel("开始下一局","Start next match","次の試合")};
                    stack.Add(Commit(label,()=>sandbox.PracticeAsync(signal)));break;
                default:stack.Add(TourTextBlock(TourLabel("此操作仍需其原始控件，暂不能在隔离环境中验证。","This operation still needs its original control and cannot yet be verified in isolation.","元の操作対象が必要なため未確認です。"),"font-size:12px;"));break;
            }
        }
        return new F.StackPanel(stack.ToArray()){Spacing=6};
    }
    static string TourPx(float x)=>x.ToString("0.##",CultureInfo.InvariantCulture)+"px";
    static Node TourMask(float x,float y,float w,float h,string? extra=null)=>new Div{Style="position:fixed;z-index:18000;left:"+TourPx(x)+";top:"+TourPx(y)+";width:"+TourPx(Math.Max(0,w))+";height:"+TourPx(Math.Max(0,h))+";background:rgba(16,16,16,.84);"+extra,OnClick=_=>{}};
    Node BuildTourSpotlight()
    {
        if(originalTourStage.Value!=OriginalTourStage.None)return BuildOriginalTourPresentation();
        if(originalTourRunMode)return BuildOriginalTourStep(Root);
        if(!NeoApplication.CaptureTest||!tourSpotlightOpen.Value||tourSteps.Count==0)return new Fragment([]);
        _=tourRevision.Value;
        var g=tourGeometry.Value;float vw=viewportW.Value,vh=viewportH.Value;
        if(g.Found){float lx=Math.Max(0,g.X-8),ty=Math.Max(0,g.Y-8),rx=Math.Min(vw,g.X+g.W+8),by=Math.Min(vh,g.Y+g.H+8);g=new(lx,ty,rx-lx,by-ty,true);}
        var step=tourSteps[tourIndex].Step;
        var nodes=new List<Node>();
        bool allowNav=g.Found&&step.TargetKind=="Navigation"&&step.WaitFor.Any(x=>x.StartsWith("Navigation.",StringComparison.Ordinal));
        if(g.Found)
        {
            nodes.Add(TourMask(0,0,vw,g.Y));
            nodes.Add(TourMask(0,g.Y,g.X,g.H));
            nodes.Add(TourMask(g.X+g.W,g.Y,vw-g.X-g.W,g.H));
            nodes.Add(TourMask(0,g.Y+g.H,vw,vh-g.Y-g.H));
            nodes.Add(new Div{Style="position:fixed;z-index:18001;pointer-events:none;left:"+TourPx(g.X)+";top:"+TourPx(g.Y)+";width:"+TourPx(g.W)+";height:"+TourPx(g.H)+";border:2px solid #60cdff;border-radius:8px;box-sizing:border-box;box-shadow:0 0 12px rgba(96,205,255,.33);"}); 
            if(!allowNav)nodes.Add(new Div{Style="position:fixed;z-index:18001;left:"+TourPx(g.X)+";top:"+TourPx(g.Y)+";width:"+TourPx(g.W)+";height:"+TourPx(g.H)+";background:rgba(0,0,0,0.001);",OnClick=_=>{}});
        }
        else nodes.Add(TourMask(0,0,vw,vh));
        float width=Math.Min(380,vw-32);
        float left=g.Found?(g.X+g.W+16+width<vw?g.X+g.W+16:g.X-width-16):((vw-width)/2);
        if(left<12)left=Math.Clamp(g.X,12,Math.Max(12,vw-width-12));
        float top=g.Found?Math.Clamp(g.Y,12,Math.Max(12,vh-310)):Math.Max(12,(vh-300)/2);
        if(g.Found&&left<g.X+g.W&&left+width>g.X)
            top=g.Y+g.H+12+280<=vh?g.Y+g.H+12:Math.Max(12,g.Y-300);
        var title=TourText(step.TitleKey,TourLabel("产品教程","Product tutorial","製品チュートリアル"));
        var actions=new List<Node>{TourButton(TourLabel("上一页","Back","戻る"),()=>MoveTourSpotlight(-1)),
            new F.Button(TourLabel("下一页","Next","次へ"),_=>MoveTourSpotlight(1)){IsAccent=true,IsEnabled=step.WaitFor.Length==0||practicedTourSteps.Contains(tourIndex)},
            TourButton(TourLabel("返回目录","Tutorial list","一覧へ"),()=>CloseTourSpotlight())};
        if(step.WaitFor.Length>0&&!practicedTourSteps.Contains(tourIndex))actions.Add(TourButton(TourLabel("仅浏览","Review only","閲覧のみ"),()=>MoveTourSpotlight(1)));
        var detail=new List<Node>{TourTextBlock(title,"font-size:18px;font-weight:600;white-space:pre-wrap;"),TourTextBlock(TourText(step.TextKey))};
        if(!g.Found&&step.Target.Length>0)detail.Add(TourTextBlock(TourLabel("原版目标尚未出现在当前窗口，无法标记完成。","The original target is not mounted; this step is unverified.","対象が表示されていないため、未確認です。"),"font-size:12px;opacity:.8;"));
        if(allowNav)detail.Add(TourTextBlock(TourLabel("点击高亮的真实导航项。","Click the highlighted native navigation item.","強調表示されたナビ項目を選択してください。")));
        if(step.WaitFor.Length>0&&!allowNav&&tourSandbox is not null)detail.Add(TourPracticePanel(step));
        if(tourStatus.Length>0)detail.Add(TourTextBlock(tourStatus,"font-size:12px;color:#60cdff;"));
        detail.Add(TourTextBlock($"{tourIndex+1} / {tourSteps.Count}","font-size:12px;opacity:.75;"));
        detail.Add(new F.WrapPanel(actions.ToArray()){Spacing=6});
        nodes.Add(new F.Border(new F.ScrollViewer(new F.StackPanel(detail.ToArray()){Spacing=10}){Style="max-height:"+TourPx(Math.Max(130,vh-top-20))+";"}){Padding=18,CornerRadius=8,Style="position:fixed;z-index:18002;left:"+TourPx(left)+";top:"+TourPx(top)+";width:"+TourPx(width)+";background-color:var(--aw-surface,#252525);border:1px solid var(--aw-border,#777);box-shadow:0 2px 16px rgba(0,0,0,.35);"}); 
        // Original upstream Alice assets are present in the migrated resource tree.
        // Match their 96-DIP width; hide them when no non-overlapping space is available.
        string avatar=Path.Combine(ResourceRoot,"Alice",g.Found?(g.X<left?"lt.png":"rt.png"):"idle.png");
        float avatarX=left+width+16, avatarY=top;
        if(avatarX+96>vw-12){avatarX=left-112;}
        bool intersects=g.Found&&avatarX<g.X+g.W&&avatarX+96>g.X&&avatarY<g.Y+g.H&&avatarY+140>g.Y;
        if(avatarX>=12&&avatarX+96<=vw-12&&avatarY+140<=vh-12&&!intersects&&File.Exists(avatar))
            nodes.Add(new F.Image(ImageSource.FromFile(avatar)){Width=96,Height=140,Stretch=F.Stretch.Uniform,Style="position:fixed;z-index:18002;pointer-events:none;left:"+TourPx(avatarX)+";top:"+TourPx(avatarY)+";"});
        return new Fragment([..nodes]);
    }
}
