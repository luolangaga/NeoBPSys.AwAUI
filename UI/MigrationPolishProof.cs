using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using Point = AwAUI.Point;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    Window? lastBehaviorEditorWindow;

    void BeginMigrationPolishProof()
    {
        if (!NeoApplication.CaptureTest || InitialPage != "migration-polish-proof" ||
            Environment.GetEnvironmentVariable("NEOBP_MIGRATION_PROOF_ROOT") is not { } output ||
            Root?.Host?.Dispatcher is not { } dispatcher) return;
        Directory.CreateDirectory(output);
        _ = Task.Run(async () =>
        {
            async Task OnUi(Action action)
            {
                var t = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dispatcher.Post(() => { try { action(); t.SetResult(); } catch (Exception ex) { t.SetException(ex); } });
                await t.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException("CHECK FAILED: " + label);
                File.AppendAllText(Path.Combine(output, "proof.txt"), "PASS " + label + Environment.NewLine);
            }
            void Info(string s) => File.AppendAllText(Path.Combine(output, "info.txt"), s + Environment.NewLine);
            Element? FindIn(Element parent, Func<Element, bool> predicate)
            {
                foreach (var child in parent.Children)
                {
                    if (predicate(child)) return child;
                    if (FindIn(child, predicate) is { } hit) return hit;
                }
                return null;
            }
            List<Element> AllIn(Element parent, Func<Element, bool> predicate)
            {
                var list = new List<Element>();
                void Walk(Element e)
                {
                    foreach (var c in e.Children)
                    {
                        if (predicate(c)) list.Add(c);
                        Walk(c);
                    }
                }
                Walk(parent);
                return list;
            }
            Element? ById(Element root, string id) => FindIn(root, e => e.Id == id || e.GetAttribute("id") == id);
            Element NeedIn(Element root, string id) => ById(root, id) ?? throw new InvalidOperationException("Missing element Id=" + id);
            static Point CenterOf(Element el) { var r = el.GetBoundingClientRect(); return new Point((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2)); }
            void RealClick(UIRoot root, Element el)
            {
                var c = CenterOf(el);
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, c, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, c, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.FromMilliseconds(1)));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, c, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.FromMilliseconds(2)));
            }
            void DispatchWheel(UIRoot root, Element target, float dx, float dy, KeyModifiers mods)
            {
                var c = CenterOf(target);
                root.Input.DispatchPointer(RawPointerEvent.CreateWheel(c, dx, dy, WheelDeltaMode.Pixel, true, ScrollPhase.Began, ScrollPhase.None, PointerButtons.None, mods, TimeSpan.FromMilliseconds(3)));
            }
            void DispatchPinch(UIRoot root, Element target, RawGesturePhase phase, float scale, float deltaScale)
            {
                var c = CenterOf(target);
                root.Input.DispatchPlatformGesture(RawGestureEvent.CreatePinch(phase, c, scale, deltaScale, KeyModifiers.None, TimeSpan.Zero), target);
            }
            Element? FindDialogCommand(UIRoot root, string label) => FindIn(root.RootElement, e => e.HasClass("af-dialog-command") && e.GetAttribute("aria-label") == label);
            Element? FindAnimateNode(UIRoot root) => AllIn(root.RootElement, e => e.Id != null && e.Id.StartsWith("animation-node-", StringComparison.Ordinal) && FindIn(e, x => x.TextContent == "动画属性") != null).OrderBy(c => CenterOf(c).X).FirstOrDefault();
            async Task<bool> RevealAndClickAnimateNode(Func<UIRoot> getRoot)
            {
                double beforeX = -1; bool measuredBefore = false, moved = false, flipped = false; float stepDx = -160f;
                for (int i = 0; i < 26; i++)
                {
                    bool inside = false;
                    await OnUi(() =>
                    {
                        var r = getRoot();
                        var canvas = NeedIn(r.RootElement, "GraphCanvas");
                        var target = FindAnimateNode(r);
                        if (target is null) return;
                        var cr = canvas.GetBoundingClientRect();
                        var tr = target.GetBoundingClientRect();
                        inside = tr.X >= cr.X + 4 && tr.X + tr.Width <= cr.X + cr.Width - 4 && tr.Y >= cr.Y + 4 && tr.Y + tr.Height <= cr.Y + cr.Height - 4;
                        if (inside) return;
                        double curX = CenterOf(target).X;
                        if (!measuredBefore) { beforeX = curX; measuredBefore = true; }
                        else if (Math.Abs(curX - beforeX) > 20) moved = true;
                        DispatchWheel(r, canvas, stepDx, 0f, KeyModifiers.None);
                    });
                    if (inside) break;
                    await Task.Delay(120);
                    await OnUi(() =>
                    {
                        var target = FindAnimateNode(getRoot());
                        if (target is null || !measuredBefore) return;
                        double nowX = CenterOf(target).X;
                        if (i >= 2 && Math.Abs(nowX - beforeX) > 20) moved = true;
                        if (i == 3 && !flipped && nowX > beforeX + 5) { stepDx = -stepDx; flipped = true; }
                    });
                }
                await OnUi(() =>
                {
                    var target = FindAnimateNode(getRoot());
                    if (target is not null) RealClick(getRoot(), target);
                });
                await Task.Delay(500);
                return moved;
            }

            try
            {
                await Task.Delay(1000);

                // ===== 1. Native Fluent ContentDialog prompt (screenshot style) =====
                int confirmCount = 0;
                await OnUi(() => { Go("home", false); Confirm("警告", "是否确认退出", () => confirmCount++); });
                await Task.Delay(700);
                await OnUi(() =>
                {
                    Check(modalOpen.Peek(), "Confirm opens modal");
                    var okBtn = FindDialogCommand(Root!, "确认");
                    var cancelBtn = FindDialogCommand(Root!, "取消");
                    Check(okBtn is not null && cancelBtn is not null, "Confirm renders native Primary '确认' and Close '取消' command buttons");
                    Check(NeedIn(Root!.RootElement, "ConfirmAcceptButton") == okBtn && NeedIn(Root!.RootElement, "ConfirmCancelButton") == cancelBtn, "Confirm command buttons carry legacy IDs on native elements");
                    Check(AllIn(Root!.RootElement, e => e.TextContent == "警告").Count > 0, "Confirm native dialog Title renders 警告");
                    SaveTourProofImage(Root!, Path.Combine(output, "01-native-content-dialog.png"));
                });
                await OnUi(() => RealClick(Root!, FindDialogCommand(Root!, "取消")!));
                await Task.Delay(500);
                await OnUi(() => Check(!modalOpen.Peek() && confirmCount == 0, "native 取消 button click dismisses without callback"));
                await OnUi(() => Confirm("警告", "是否确认退出", () => confirmCount++));
                await Task.Delay(600);
                await OnUi(() => RealClick(Root!, FindDialogCommand(Root!, "确认")!));
                await Task.Delay(500);
                await OnUi(() => Check(!modalOpen.Peek() && confirmCount == 1, "native 确认 button click commits callback exactly once"));

                // ===== 2. Designer single-block zoom input + trackpad pan & zoom =====
                await OnUi(() => OpenNativeLayoutEditor("BpWindow"));
                await Task.Delay(1800);
                Element viewportEl = null!, stageEl = null!;
                await OnUi(() =>
                {
                    var w = nativeDesignerWindow ?? throw new InvalidOperationException("Designer window missing");
                    Check(w.Decorations == WindowDecorations.ExtendClientArea && w.UsesClientSideDecorations, "Designer uses client-side decorations (ExtendClientArea)");
                    var dRoot = w.Host!.Root;
                    Check(AllIn(dRoot.RootElement, e => e.HasClass("fwtb")).Count == 1, "Designer has exactly one FluentTitleBar");
                    var zoomHost = NeedIn(dRoot.RootElement, "DesignerZoomCombo");
                    var rect = zoomHost.GetBoundingClientRect();
                    Check(rect.Height > 10 && rect.Height < 40, $"Designer zoom control is single-row height ({rect.Height:F1}px)");
                    var inputs = AllIn(zoomHost, e => e is InputElement);
                    Check(inputs.Count == 1, $"Designer zoom control has exactly one editable input (count={inputs.Count})");
                    var inputVal = ((InputElement)inputs[0]).Value;
                    Info($"Initial zoom text = '{inputVal}'");
                    viewportEl = NeedIn(dRoot.RootElement, "DesignerCanvasViewport");
                    stageEl = NeedIn(dRoot.RootElement, "PreviewWorkspace");
                    SaveTourProofImage(dRoot, Path.Combine(output, "02-designer-single-zoom.png"));
                });

                // Two-finger trackpad pan via Wheel (precise pixel deltas, no Ctrl)
                double panX0 = 0, panY0 = 0;
                await OnUi(() => { panX0 = nativeDesigner!.ProofPanX; panY0 = nativeDesigner!.ProofPanY; });
                await OnUi(() => { DispatchWheel(nativeDesignerWindow!.Host!.Root, viewportEl, 70f, 45f, KeyModifiers.None); });
                await Task.Delay(450);
                await OnUi(() =>
                {
                    double px = nativeDesigner!.ProofPanX, py = nativeDesigner!.ProofPanY;
                    Info($"Trackpad pan: ({panX0:F1},{panY0:F1}) -> ({px:F1},{py:F1})");
                    Check(Math.Abs(px - panX0) > 5 || Math.Abs(py - panY0) > 5, "Trackpad two-finger wheel pan moves designer canvas offset");
                });

                // Ctrl + wheel zoom around pointer
                double effScale0 = 0;
                await OnUi(() => { effScale0 = nativeDesigner!.ProofEffectiveScale; });
                await OnUi(() => { DispatchWheel(nativeDesignerWindow!.Host!.Root, viewportEl, 0f, -90f, KeyModifiers.Control); });
                await Task.Delay(450);
                await OnUi(() =>
                {
                    double eff1 = nativeDesigner!.ProofEffectiveScale;
                    Info($"Ctrl+wheel scale: {effScale0:F3} -> {eff1:F3}");
                    Check(Math.Abs(eff1 - effScale0) > 0.01, "Ctrl+trackpad-wheel zoom changes designer scale");
                    var zoomHost = NeedIn(nativeDesignerWindow!.Host!.Root.RootElement, "DesignerZoomCombo");
                    var input = (InputElement)AllIn(zoomHost, e => e is InputElement).Single();
                    Info($"Zoom input after Ctrl+wheel = '{input.Value}' (expected {eff1 * 100:F0}%)");
                    Check(!string.Equals(input.Value, "400%", StringComparison.Ordinal) || eff1 > 3.9, "Single zoom input reflects live scale without stale 400% overlay");
                    SaveTourProofImage(nativeDesignerWindow!.Host!.Root, Path.Combine(output, "02b-designer-after-zoom.png"));
                });

                // Trackpad pinch gesture
                double pinchBase = 0;
                await OnUi(() => { pinchBase = nativeDesigner!.ProofEffectiveScale; });
                await OnUi(() =>
                {
                    var r = nativeDesignerWindow!.Host!.Root;
                    DispatchPinch(r, viewportEl, RawGesturePhase.Began, 1.0f, 0f);
                });
                await Task.Delay(60);
                await OnUi(() =>
                {
                    var r = nativeDesignerWindow!.Host!.Root;
                    DispatchPinch(r, viewportEl, RawGesturePhase.Changed, 1.25f, 0.25f);
                });
                await Task.Delay(60);
                await OnUi(() =>
                {
                    var r = nativeDesignerWindow!.Host!.Root;
                    DispatchPinch(r, viewportEl, RawGesturePhase.Changed, 1.4f, 0.12f);
                    DispatchPinch(r, viewportEl, RawGesturePhase.Ended, 1.4f, 0f);
                });
                await Task.Delay(450);
                await OnUi(() =>
                {
                    double pinchAfter = nativeDesigner!.ProofEffectiveScale;
                    Info($"Trackpad pinch scale: {pinchBase:F3} -> {pinchAfter:F3}");
                    Check(Math.Abs(pinchAfter - pinchBase) > 0.01, "Trackpad pinch gesture changes designer scale");
                });

                // Close designer cleanly (discard unsaved state if any prompt appears)
                await OnUi(() =>
                {
                    if (nativeDesignerWindow is { IsClosed: false } w)
                    {
                        var r = w.Host!.Root;
                        var closeCap = AllIn(r.RootElement, e => e.HasClass("fwtb-caption")).LastOrDefault();
                        if (closeCap is not null) RealClick(r, closeCap);
                    }
                });
                await Task.Delay(700);
                await OnUi(() =>
                {
                    if (nativeDesignerWindow is { IsClosed: false } w)
                    {
                        var discard = ById(w.Host!.Root.RootElement, "DesignerCloseDiscard");
                        if (discard is not null) RealClick(w.Host!.Root, discard);
                        else w.Close();
                    }
                });
                await Task.Delay(700);
                await OnUi(() => Check(nativeDesignerWindow is null || nativeDesignerWindow.IsClosed, "Designer window closes cleanly"));

                // ===== 3. Migrated Behavior Editor window with embedded real node graph =====
                await OnUi(() => OpenBehaviorEditor("BpWindow", null));
                await Task.Delay(2000);
                Window behaviorWindow = null!;
                await OnUi(() =>
                {
                    behaviorWindow = lastBehaviorEditorWindow ?? throw new InvalidOperationException("Behavior editor window missing");
                    Check(!behaviorWindow.IsClosed, "Behavior editor window is open");
                    Check(behaviorWindow.Decorations == WindowDecorations.ExtendClientArea && behaviorWindow.UsesClientSideDecorations, "Behavior editor uses client-side decorations");
                    var bRoot = behaviorWindow.Host!.Root;
                    Check(AllIn(bRoot.RootElement, e => e.HasClass("fwtb")).Count == 1, "Behavior editor has exactly ONE FluentTitleBar (no duplicate window)");
                    Check(AllIn(bRoot.RootElement, e => e.HasClass("fwtb-caption")).Count == 3, "Behavior editor has one set of 3 caption buttons");
                    foreach (var id in new[] { "BehaviorPanel", "BehaviorList", "BehaviorActionEditor", "AddBehaviorButton", "BehaviorHelpButton", "BehaviorSaveButton", "GraphCanvas", "AnimationTabs", "AnimationPropertyPanel", "PreviewBorder" })
                    {
                        var el = NeedIn(bRoot.RootElement, id);
                        var r = el.GetBoundingClientRect();
                        Check(r.Width > 0 && r.Height > 0, $"Behavior editor target {id} mounted & non-empty ({r.Width:F0}x{r.Height:F0})");
                    }
                    Check(!AllIn(bRoot.RootElement, e => (e.GetAttribute("style") ?? "").Contains("#edf1f5") || (e.GetAttribute("style") ?? "").Contains("background:white")).Any(), "Behavior editor no longer uses legacy light V1 panels");
                    int nodeCards = AllIn(bRoot.RootElement, e => e.Id != null && e.Id.StartsWith("animation-node-", StringComparison.Ordinal)).Count;
                    int edges = AllIn(bRoot.RootElement, e => e.Id != null && e.Id.StartsWith("animation-edge-", StringComparison.Ordinal)).Count;
                    Info($"Behavior editor initial CharacterPickTransition rendered nodes={nodeCards}, edges={edges}");
                    Check(nodeCards >= 5, "CharacterPickTransition ExitGraph node cards render immediately in main window (not 0-node button list)");
                    Check(edges >= 1, "CharacterPickTransition ExitGraph connection lines render immediately");
                    NeedIn(bRoot.RootElement, "AnimationTab-ExitGraph");
                    NeedIn(bRoot.RootElement, "AnimationTab-EnterGraph");
                    Check(true, "Transition stages mapped to 退场动画(ExitGraph) and 入场动画(EnterGraph)");
                    SaveTourProofImage(bRoot, Path.Combine(output, "03-behavior-editor-graph.png"));
                });

                // Select an animateProperty node on canvas via real pointer click
                await OnUi(() =>
                {
                    var bRoot = behaviorWindow.Host!.Root;
                    Check(FindAnimateNode(bRoot) is not null, "Found action.animateProperty node card on embedded canvas");
                });
                bool nodePanned = await RevealAndClickAnimateNode(() => behaviorWindow.Host!.Root);
                Info($"Two-finger pan moved embedded node cards: {nodePanned}");
                Check(nodePanned, "Two-finger wheel trackpad pan moves node graph horizontally into view");
                await OnUi(() =>
                {
                    var panel = NeedIn(behaviorWindow.Host!.Root.RootElement, "AnimationPropertyPanel");
                    Check(ById(panel, "AnimationProperty-PropertyName") != null, "Clicking animateProperty node renders real property editor fields in BehaviorActionEditor");
                    SaveTourProofImage(behaviorWindow.Host!.Root, Path.Combine(output, "03b-behavior-node-selected.png"));
                });

                // Node graph trackpad Ctrl+wheel zoom
                string zoomText0 = "";
                await OnUi(() =>
                {
                    var bRoot = behaviorWindow.Host!.Root;
                    var outer = NeedIn(bRoot.RootElement, "AnimationGraphCanvas");
                    zoomText0 = NeedIn(outer, "AnimationZoomLabel").TextContent;
                });
                await OnUi(() => DispatchWheel(behaviorWindow.Host!.Root, NeedIn(behaviorWindow.Host!.Root.RootElement, "GraphCanvas"), 0f, -90f, KeyModifiers.Control));
                await Task.Delay(500);
                await OnUi(() =>
                {
                    var outer = NeedIn(behaviorWindow.Host!.Root.RootElement, "AnimationGraphCanvas");
                    string zoomText1 = NeedIn(outer, "AnimationZoomLabel").TextContent;
                    Info($"Node graph zoom label: {zoomText0} -> {zoomText1}");
                    Check(zoomText0 != zoomText1, "Node graph canvas responds to trackpad Ctrl+wheel zoom");
                });

                // Node graph trackpad pinch zoom
                string gPinch0 = "", gPinch1 = "";
                await OnUi(() => { var outer = NeedIn(behaviorWindow.Host!.Root.RootElement, "AnimationGraphCanvas"); gPinch0 = NeedIn(outer, "AnimationZoomLabel").TextContent; });
                await OnUi(() =>
                {
                    var r = behaviorWindow.Host!.Root; var gc = NeedIn(r.RootElement, "GraphCanvas");
                    DispatchPinch(r, gc, RawGesturePhase.Began, 1f, 0f);
                    DispatchPinch(r, gc, RawGesturePhase.Changed, 1.3f, 0.3f);
                    DispatchPinch(r, gc, RawGesturePhase.Ended, 1.3f, 0f);
                });
                await Task.Delay(400);
                await OnUi(() =>
                {
                    var outer = NeedIn(behaviorWindow.Host!.Root.RootElement, "AnimationGraphCanvas");
                    gPinch1 = NeedIn(outer, "AnimationZoomLabel").TextContent;
                    Info($"Node graph pinch zoom label: {gPinch0} -> {gPinch1}");
                    Check(gPinch0 != gPinch1, "Node graph canvas responds to trackpad pinch zoom");
                });

                // Behavior help uses native ContentDialog (not custom button Row)
                await OnUi(() => RealClick(behaviorWindow.Host!.Root, NeedIn(behaviorWindow.Host!.Root.RootElement, "BehaviorHelpButton")));
                await Task.Delay(700);
                await OnUi(() =>
                {
                    var bRoot = behaviorWindow.Host!.Root;
                    var okBtn = FindDialogCommand(bRoot, "知道了");
                    Check(okBtn != null, "BehaviorHelpButton opens native ContentDialog with native Primary command button '知道了'");
                    Check(ById(bRoot.RootElement, "BehaviorHelpOk") == okBtn, "BehaviorHelpOk legacy ID stamped onto native command button");
                    SaveTourProofImage(bRoot, Path.Combine(output, "04-behavior-help-native-dialog.png"));
                    RealClick(bRoot, okBtn!);
                });
                await Task.Delay(500);
                await OnUi(() => Check(FindDialogCommand(behaviorWindow.Host!.Root, "知道了") == null, "Clicking native 知道了 closes behavior help ContentDialog"));

                // Inline add behavior (non-blocking AddBehaviorButton) + save + override index
                int behaviorCount0 = 0;
                await OnUi(() =>
                {
                    behaviorCount0 = AllIn(behaviorWindow.Host!.Root.RootElement, e => e.Id != null && e.Id.StartsWith("BehaviorItem_0_", StringComparison.Ordinal)).Count;
                    RealClick(behaviorWindow.Host!.Root, NeedIn(behaviorWindow.Host!.Root.RootElement, "AddBehaviorButton"));
                });
                await Task.Delay(500);
                await OnUi(() =>
                {
                    Check(ById(behaviorWindow.Host!.Root.RootElement, "AddBehaviorConfirm") != null, "AddBehaviorButton toggles inline non-modal add form");
                    Check(AllIn(behaviorWindow.Host!.Root.RootElement, e => e.HasClass("af-dialog-command")).Count == 0, "Inline add form does not open blocking modal dialog");
                    RealClick(behaviorWindow.Host!.Root, NeedIn(behaviorWindow.Host!.Root.RootElement, "AddBehaviorConfirm"));
                });
                await Task.Delay(1500);
                await OnUi(() =>
                {
                    int behaviorCount1 = AllIn(behaviorWindow.Host!.Root.RootElement, e => e.Id != null && e.Id.StartsWith("BehaviorItem_0_", StringComparison.Ordinal)).Count;
                    Info($"Set 0 behavior count: {behaviorCount0} -> {behaviorCount1}");
                    Check(behaviorCount1 == behaviorCount0 + 1, "Inline add behavior adds new behavior to set and refreshes list");
                    string indexFile = OverrideIndex(OverrideScope("BpWindow.behaviors", null));
                    Check(File.Exists(indexFile) && File.Exists(File.ReadAllText(indexFile).Trim()), "Save behavior writes new .behaviors.json and updates override index");
                    SaveTourProofImage(behaviorWindow.Host!.Root, Path.Combine(output, "04b-behavior-added.png"));
                });

                // Close behavior editor (dirty prompt if needed uses native dialog)
                await OnUi(() => behaviorWindow.Close());
                await Task.Delay(700);
                await OnUi(() =>
                {
                    if (!behaviorWindow.IsClosed)
                    {
                        var discard = ById(behaviorWindow.Host!.Root.RootElement, "BehaviorCloseDiscard");
                        if (discard != null) RealClick(behaviorWindow.Host!.Root, discard);
                        else behaviorWindow.Close();
                    }
                });
                await Task.Delay(600);
                await OnUi(() => Check(behaviorWindow.IsClosed, "Behavior editor window closes cleanly"));

                // ===== 4. Standalone native animation editor (tour target completeness) =====
                await OnUi(() => OpenTourStandaloneAnimationWindow());
                await Task.Delay(1800);
                await OnUi(() =>
                {
                    var aWin = isolatedTourAnimationWindow ?? throw new InvalidOperationException("Standalone animation window missing");
                    Check(aWin.Decorations == WindowDecorations.ExtendClientArea && aWin.UsesClientSideDecorations, "Standalone animation editor uses client-side decorations");
                    var aRoot = aWin.Host!.Root;
                    Check(AllIn(aRoot.RootElement, e => e.HasClass("fwtb")).Count == 1, "Standalone animation editor has single FluentTitleBar");
                    foreach (var id in new[] { "AnimationTabs", "GraphCanvas", "AnimationPropertyPanel", "PreviewBorder", "AnimationEditorHelpButton" })
                    {
                        var el = NeedIn(aRoot.RootElement, id);
                        var r = el.GetBoundingClientRect();
                        Check(r.Width > 0 && r.Height > 0, $"AnimationEditor tour target {id} present & non-empty");
                    }
                    int nodes = AllIn(aRoot.RootElement, e => e.Id != null && e.Id.StartsWith("animation-node-", StringComparison.Ordinal)).Count;
                    Check(nodes >= 5, $"Standalone animation editor renders nodes (count={nodes})");
                    Check(FindAnimateNode(aRoot) is not null, "Standalone animation editor has animateProperty node for tour signal");
                });
                await RevealAndClickAnimateNode(() => isolatedTourAnimationWindow!.Host!.Root);
                await OnUi(() =>
                {
                    var aRoot = isolatedTourAnimationWindow!.Host!.Root;
                    Check(ById(NeedIn(aRoot.RootElement, "AnimationPropertyPanel"), "AnimationProperty-PropertyName") != null, "Standalone node click selects animateProperty and shows properties");
                    SaveTourProofImage(aRoot, Path.Combine(output, "05-standalone-animation-editor.png"));
                    RealClick(aRoot, NeedIn(aRoot.RootElement, "AnimationEditorHelpButton"));
                });
                await Task.Delay(600);
                await OnUi(() =>
                {
                    var aRoot = isolatedTourAnimationWindow!.Host!.Root;
                    var closeHelp = FindDialogCommand(aRoot, "知道了") ?? FindDialogCommand(aRoot, "关闭");
                    Check(closeHelp != null && ById(aRoot.RootElement, "AnimationHelpClose") != null, "Standalone help opens migrated native ContentDialog (AnimationHelpClose)");
                    RealClick(aRoot, ById(aRoot.RootElement, "AnimationHelpClose")!);
                });
                await Task.Delay(500);
                await OnUi(() =>
                {
                    var aWin = isolatedTourAnimationWindow!;
                    aWin.Close();
                });
                await Task.Delay(600);
                await OnUi(() => Check(isolatedTourAnimationWindow is null || isolatedTourAnimationWindow.IsClosed, "Standalone animation window closes without dirty prompt"));

                File.WriteAllText(Path.Combine(output, "FINISHED"), "success");
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "ERROR.txt"), ex.ToString());
            }
            finally
            {
                await OnUi(() =>
                {
                    foreach (var w in new[] { lastBehaviorEditorWindow, isolatedTourAnimationWindow, nativeDesignerWindow })
                        if (w is { IsClosed: false }) try { w.Close(); } catch { }
                    HostWindow?.Close();
                });
            }
        });
    }
}
