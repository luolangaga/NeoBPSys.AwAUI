using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Services;
using Point = AwAUI.Point;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    bool teamNameTourProofStarted;
    void BeginTeamNameTourProof()
    {
        if (teamNameTourProofStarted || !NeoApplication.CaptureTest || InitialPage != "team-name-tour-proof" ||
            Environment.GetEnvironmentVariable("NEOBP_TEAM_TOUR_ROOT") is not { } output ||
            Root?.Host?.Dispatcher is not { } dispatcher) return;
        teamNameTourProofStarted = true;
        Directory.CreateDirectory(output);
        _ = Task.Run(async () =>
        {
            try
            {
                async Task Do(Action action)
                {
                    var t = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    dispatcher.Post(() => { try { action(); t.SetResult(); } catch (Exception ex) { t.SetException(ex); } });
                    await t.Task.WaitAsync(TimeSpan.FromSeconds(20));
                }
                void Check(bool ok, string label)
                {
                    if (!ok) throw new InvalidOperationException("CHECK FAILED: " + label);
                    File.AppendAllText(Path.Combine(output, "proof.txt"), "PASS " + label + Environment.NewLine);
                }
                void Info(string s) => File.AppendAllText(Path.Combine(output, "info.txt"), s + Environment.NewLine);
                Point CenterOf(Element e) { var r = e.BoundingRect; return new Point((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2)); }
                void Click(Point c)
                {
                    Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, c, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero));
                    Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, c, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.FromMilliseconds(1)));
                    Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, c, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.FromMilliseconds(2)));
                }
                bool HitReaches(Element target, Point p)
                {
                    var hit = Root!.Input.HitTester?.HitTest(p);
                    for (var e = hit; e is not null; e = e.Parent) if (ReferenceEquals(e, target)) return true;
                    return false;
                }
                Element NeedById(string id) => FindTourElement(Root!.RootElement, e => e.Id == id) ?? throw new InvalidOperationException("Missing element Id=" + id);

                await Task.Delay(1000);

                // ===== Scenario 1: TeamName step =====
                await Do(() =>
                {
                    tourCatalog ??= PortableTourCatalog.Load();
                    tourState ??= new PortableTourState();
                    Go("team", false);
                    int pi = Array.FindIndex(tourCatalog.Packages, p => p.Id == "Page.TeamInfo.TeamName.Basic");
                    SelectTour(pi, true);
                    if (!BeginOriginalTourSandbox()) throw new InvalidOperationException("BeginOriginalTourSandbox failed");
                    home.Name = ""; dataTeamNameDrafts.Clear();
                    originalTourRunMode = true;
                    tourIndex = 0; tourRevision.Value++;
                    OriginalTourAdvanceIntoStep();
                });
                await Task.Delay(2400);

                bool step0Focused = false;
                await Do(() =>
                {
                    var host = NeedById("HomeTeamNameInput");
                    var editor = FindTourElement(host, e => e is InputElement) as InputElement;
                    step0Focused = editor?.IsFocused == true;
                    Info($"Scenario1 step0 editor.IsFocused={step0Focused}");
                });
                Check(step0Focused, "Step 1 (HomeTeamNameInput) autofocuses team-name input");

                // Skip typing on step 0 and click Next (card button) like a user skipping input
                await Do(() => { var n = NeedById("OriginalTourStepNext"); Click(CenterOf(n)); });
                await Task.Delay(1800);

                Element? inputEl = null, btnEl = null;
                Point inCenter = default, btnCenter = default;
                await Do(() =>
                {
                    Check(tourIndex == 1 && tourSteps[tourIndex].Step.Target == "HomeTeamNameConfirmButton", "Advanced to confirm team-name step");
                    inputEl = NeedById("HomeTeamNameInput"); btnEl = NeedById("HomeTeamNameConfirmButton");
                    var g = tourGeometry.Peek(); var ir = inputEl.BoundingRect; var br = btnEl.BoundingRect;
                    Info($"Step1 spotlight g=({g.Found},{g.X:F1},{g.Y:F1},{g.W:F1},{g.H:F1}) input=({ir.X:F1}..{ir.X + ir.Width:F1}) btn=({br.X:F1}..{br.X + br.Width:F1})");
                    Check(g.Found && g.X <= ir.X + 2 && g.X + g.W >= br.X + br.Width - 2, "Step 2 spotlight covers BOTH team-name input and confirm button");
                    inCenter = CenterOf(inputEl); btnCenter = CenterOf(btnEl);
                    Check(HitReaches(inputEl, inCenter), "Team-name input is clickable (not blocked by TourMask) at step 2");
                    Check(HitReaches(btnEl, btnCenter), "Confirm button is clickable (not blocked by TourMask) at step 2");
                });

                // Click confirm with EMPTY name -> visible card error feedback, stay on step, tour alive
                await Do(() => Click(btnCenter));
                await Task.Delay(600);
                await Do(() =>
                {
                    Info($"After empty confirm: err='{originalStepError.Peek()}' idx={tourIndex} runMode={originalTourRunMode}");
                    Check(originalTourRunMode && originalStepWaiting.Peek() && originalStepError.Peek().Contains("不能为空"), "Empty-name confirm shows visible red hint on tour card and does not silently hang/exit");
                    SaveTourProofImage(Root!, Path.Combine(output, "fix-1-empty-name-feedback.png"));
                });

                // Click input inside hole at step 2 and type -> error auto-clears
                await Do(() => Click(inCenter));
                await Task.Delay(200);
                await Do(() => { Root!.Input.DispatchTextInput("老大战队"); });
                await Task.Delay(500);
                await Do(() =>
                {
                    Check(dataTeamNameDrafts.TryGetValue(home, out var draft) && draft == "老大战队", "Typing into input at step 2 updates team name draft");
                    Check(originalStepError.Peek().Length == 0, "Typing a non-empty name clears the red error hint");
                });

                // Click confirm -> commits name and advances step
                await Do(() => Click(btnCenter));
                await Task.Delay(1200);
                await Do(() =>
                {
                    Info($"After valid confirm: idx={tourIndex} nextTarget={tourSteps.ElementAtOrDefault(tourIndex).Step.Target} home.Name='{home.Name}'");
                    Check(tourIndex != 1 && tourSteps.ElementAtOrDefault(tourIndex).Step.Target != "HomeTeamNameConfirmButton" && home.Name == "老大战队", "Valid confirm button click writes team name and auto-advances tour");
                    SaveTourProofImage(Root!, Path.Combine(output, "fix-1-confirm-advanced.png"));
                });
                await Do(() => OriginalTourEndRunner());
                await Task.Delay(400);

                // ===== Scenario 2: StartGameGuidanceButton from default Free game progress =====
                string guidPkgId = "Page.Bp.GameGuidance.Basic";
                string guidFullPkgId = "Page.Bp.GameGuidance.Start.Basic";
                string chosenPkg = "";
                await Do(() =>
                {
                    tourState!.CompletedPackages.Remove(guidPkgId); tourState.CompletedPackages.Remove(guidFullPkgId);
                    Go("map", false);
                    int pi = Array.FindIndex(tourCatalog.Packages, p => p.Id == guidPkgId);
                    SelectTour(pi, true);
                    if (!BeginOriginalTourSandbox()) throw new InvalidOperationException("BeginOriginalTourSandbox failed (guidance)");
                    tourSandbox!.Shared.CurrentGame.GameProgress = GameProgress.Free; // exact buggy precondition from default sandbox
                    Refresh();
                    originalTourRunMode = true;
                    tourIndex = 0; tourRevision.Value++;
                    OriginalTourAdvanceIntoStep();
                    chosenPkg = guidPkgId;
                });
                await Task.Delay(2500);

                Point startBtnCenter = default;
                await Do(() =>
                {
                    var gp = tourSandbox?.Shared.CurrentGame.GameProgress;
                    Info($"Scenario2 after pre-actions GameProgress={gp} target={tourSteps.ElementAtOrDefault(tourIndex).Step.Target}");
                    Check(gp == GameProgress.Game1FirstHalf, "Tour pre-step upgrades Free sandbox progress to Game1FirstHalf for guidance step");
                    var btn = NeedById("StartGameGuidanceButton");
                    var g = tourGeometry.Peek();
                    startBtnCenter = CenterOf(btn);
                    Info($"StartGameGuidanceButton rect={btn.BoundingRect} g=({g.Found},{g.X:F1},{g.Y:F1},{g.W:F1},{g.H:F1}) hitReaches={HitReaches(btn, startBtnCenter)}");
                    Check(g.Found && HitReaches(btn, startBtnCenter), "StartGameGuidanceButton is highlighted and clickable inside spotlight hole");
                    SaveTourProofImage(Root!, Path.Combine(output, "fix-2-guidance-step-before.png"));
                });

                await Do(() => Click(startBtnCenter));
                await Task.Delay(1800);
                await Do(() =>
                {
                    var doneBasic = tourState!.CompletedPackages.TryGetValue(chosenPkg, out var d1) && d1.CompletionKind == neo_bpsys_wpf.Core.Services.PortableTourCompletionKind.Completed;
                    Info($"After clicking StartGameGuidanceButton: completedBasic={doneBasic} runMode={originalTourRunMode} notice='{notice.Peek()}'");
                    Check(doneBasic, "Clicking StartGameGuidanceButton starts guidance and completes the 1-step guidance package");
                    Check(!notice.Peek().Contains("超时") && !notice.Peek().Contains("未能完成"), "Guidance step completed without timeout or failure error");
                    SaveTourProofImage(Root!, Path.Combine(output, "fix-2-guidance-started.png"));
                });
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "ERROR.txt"), ex.ToString());
            }
            finally
            {
                File.WriteAllText(Path.Combine(output, "FINISHED"), DateTime.Now.ToString("O"));
            }
        });
    }
}
