using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using F = AwA.FluentUI;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Point = AwAUI.Point;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    void BeginShellPolishProof()
    {
        if (!NeoApplication.CaptureTest || InitialPage != "shell-polish-proof" ||
            Environment.GetEnvironmentVariable("NEOBP_SHELL_POLISH_ROOT") is not { } output ||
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
            void Info(string text) => File.AppendAllText(Path.Combine(output, "info.txt"), text + Environment.NewLine);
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
            Element RootElement() => Root!.RootElement;
            List<Element> TextLeaves(Element parent, string text) => AllIn(parent, e => e.TextContent == text && !e.Children.Any(c => c.TextContent == text));
            Element NeedById(string id) => FindIn(RootElement(), e => e.Id == id || e.GetAttribute("id") == id)
                ?? throw new InvalidOperationException("Element id not found: " + id);
            Element NavHost() => NeedById("BackendNavigationHost");
            Element? FindRow(string ariaLabel) => FindIn(NavHost(), e => e.HasClass("fl-nav-row") && e.GetAttribute("aria-label") == ariaLabel);
            Element NeedRow(string ariaLabel) => FindRow(ariaLabel) ?? throw new InvalidOperationException("Nav row not found: " + ariaLabel);
            static Point CenterOf(Element el) { var r = el.BoundingRect; return new Point((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2)); }
            void PointerMove(Point p) => Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero));
            void PointerDown(Point p) => Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.FromMilliseconds(1)));
            void PointerUp(Point p) => Root!.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.FromMilliseconds(2)));
            void RealClick(Element el) { var c = CenterOf(el); PointerMove(c); PointerDown(c); PointerUp(c); }
            byte[] SnapshotRegion(global::AwAUI.Rect r, out double scale)
            {
                using var bmp = Root!.CaptureSnapshot(1);
                var all = bmp.ToRgbaUnpremultiplied();
                scale = Root!.RootElement.BoundingRect.Width > 0 ? bmp.Width / Root!.RootElement.BoundingRect.Width : 1.0;
                int x0 = Math.Max(0, (int)Math.Floor(r.X * scale)), y0 = Math.Max(0, (int)Math.Floor(r.Y * scale));
                int x1 = Math.Min(bmp.Width, (int)Math.Ceiling((r.X + r.Width) * scale)), y1 = Math.Min(bmp.Height, (int)Math.Ceiling((r.Y + r.Height) * scale));
                if (x1 <= x0 || y1 <= y0) return [];
                int w = x1 - x0, h = y1 - y0;
                var result = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    Array.Copy(all, ((y + y0) * bmp.Width + x0) * 4, result, y * w * 4, w * 4);
                return result;
            }
            static long SumAbsDiff(byte[] a, byte[] b) { long s = 0; int n = Math.Min(a.Length, b.Length); for (int i = 0; i < n; i++) s += Math.Abs(a[i] - b[i]); return s; }
            static int DifferentBytes(byte[] a, byte[] b)
            {
                int n = Math.Min(a.Length, b.Length), diff = 0;
                for (int i = 0; i < n; i++) if (Math.Abs(a[i] - b[i]) > 6) diff++;
                return diff;
            }

            try
            {
                await Task.Delay(1100);
                await OnUi(() =>
                {
                    Go("home", false);
                    pane.Value = true;
                    Info($"ClientSize={Root!.Host!.Window.ClientSize.Width}x{Root!.Host!.Window.ClientSize.Height}");
                });
                await Task.Delay(900);

                // 1. Left sidebar is the component library NavigationView, with pinned footer and selection pill.
                await OnUi(() =>
                {
                    var host = NavHost();
                    Check(FindIn(host, e => e.HasClass("fl-navigation")) is not null, "sidebar contains component-library NavigationView root");
                    Check(FindIn(host, e => e.HasClass("fl-split") && e.GetAttribute("data-display-mode") == "compact-inline") is not null, "sidebar uses NavigationView SplitView compact-inline");
                    var side = FindIn(host, e => e.HasClass("fl-nav-side")) ?? throw new InvalidOperationException("No fl-nav-side");
                    var rows = side.Children.Where(c => c.HasClass("fl-nav-row")).ToList();
                    Check(rows.Count == Navigation.Length, $"library NavigationView renders all {Navigation.Length} nav rows in primary+footer menus");
                    var active = rows.FirstOrDefault(r => r.HasClass("fl-active") || r.GetAttribute("aria-current") == "page");
                    Check(active is not null && active.GetAttribute("aria-label") == AppLocale.Text("启动页"), "selected library row has fl-active and aria-current=page");
                    var homeRect = NeedRow(AppLocale.Text("启动页")).BoundingRect;
                    var settingsRect = NeedRow(AppLocale.Text("设置")).BoundingRect;
                    var frontRect = NeedRow(AppLocale.Text("前台管理")).BoundingRect;
                    var sideRect = side.BoundingRect;
                    Info($"Sidebar sideRect=({sideRect.X:F1},{sideRect.Y:F1},{sideRect.Width:F1},{sideRect.Height:F1}) homeY={homeRect.Y:F1} frontY={frontRect.Y:F1} settingsBottom={settingsRect.Y + settingsRect.Height:F1} sideBottom={sideRect.Y + sideRect.Height:F1}");
                    Check(settingsRect.Y > homeRect.Y + homeRect.Height * 6, "front and settings pinned below spacer at sidebar bottom");
                    double bottomGap = sideRect.Y + sideRect.Height - (settingsRect.Y + settingsRect.Height);
                    Check(bottomGap >= 0 && bottomGap < 30, $"settings footer sits at pane bottom (gap={bottomGap:F1}px)");
                    var pillClip = FindIn(host, e => e.Children.Any(c => c.HasClass("fl-nav-pill-incoming"))) ?? throw new InvalidOperationException("No incoming pill clip");
                    var pillRect = pillClip.BoundingRect;
                    double expectedPillY = homeRect.Y;
                    Info($"Pill rect=({pillRect.X:F1},{pillRect.Y:F1},{pillRect.Width:F1},{pillRect.Height:F1}) expectedY~{expectedPillY:F1}");
                    Check(Math.Abs(pillRect.Y - expectedPillY) < 10, "library selection pill is positioned on selected row");
                    var toggle = FindIn(host, e => e.HasClass("backend-pane-toggle")) ?? throw new InvalidOperationException("No animated toggle button");
                    Check(toggle.FirstChild?.Owner is F.AnimatedIcon, "hamburger contains Fluent AnimatedIcon (animated visual)");
                    var toggleIconRect = toggle.FirstChild!.BoundingRect;
                    var firstGlyph = FindIn(rows[0], e => e.HasClass("fl-nav-glyph"))?.BoundingRect ?? throw new InvalidOperationException("No first nav glyph");
                    Check(Math.Abs(toggleIconRect.X - firstGlyph.X) < 2, $"hamburger icon X aligns with menu icon X ({toggleIconRect.X:F1} vs {firstGlyph.X:F1})");
                    Check(NeedById("BackendNav-team") is not null, "mounted library row Id override works for BackendNav-team");
                    void DumpNode(Element e, int depth)
                    {
                        if (depth > 5) return;
                        var r = e.BoundingRect;
                        Info($"  TOGGLE[{depth}] cls='{e.ClassName}' owner={e.Owner?.GetType().Name} rect=({r.X:F1},{r.Y:F1},{r.Width:F1},{r.Height:F1}) fill={e.GetAttribute("fill")} stroke={e.GetAttribute("stroke")} fg={e.ComputedStyle?.Color} bg={e.ComputedStyle?.BackgroundColor}");
                        foreach (var c in e.Children) DumpNode(c, depth + 1);
                    }
                    DumpNode(toggle, 0); string iconFg = toggle.FirstChild!.ComputedStyle is { } cs ? cs.Color.ToString() : ""; Check(!iconFg.Contains("31, 35, 40"), $"hamburger icon foreground uses theme primary text color (actual={iconFg})");
                    SaveTourProofImage(Root!, Path.Combine(output, "01-nav-expanded.png"));
                });

                // 2. Hamburger hover/press morph animation and pane collapse/expand via real pointer input.
                Point toggleCenter = default;
                byte[] hoverPixels = [], pressedPixels = [];
                double pressP0 = 0, pressPEnd = 0;
                await OnUi(() =>
                {
                    var toggle = FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!;
                    toggleCenter = CenterOf(toggle);
                    PointerMove(toggleCenter);
                    var icon = (F.AnimatedIcon)toggle.FirstChild!.Owner!;
                    Info($"Hover right after Move: CurrentState={icon.CurrentState} Progress={icon.Progress:F4} IsPlaying={icon.IsPlaying}");
                    Check(icon.IsPlaying, "hamburger hover morph animation timer starts on pointer enter");
                });
                await Task.Delay(380);
                await OnUi(() =>
                {
                    var toggle = FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!;
                    var icon = (F.AnimatedIcon)toggle.FirstChild!.Owner!;
                    Check(icon.CurrentState == "PointerOver", $"hamburger enters PointerOver state on hover (actual={icon.CurrentState})");
                    hoverPixels = SnapshotRegion(toggle.BoundingRect, out _);
                });
                await OnUi(() =>
                {
                    PointerDown(toggleCenter);
                    var toggle = FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!;
                    var icon = (F.AnimatedIcon)toggle.FirstChild!.Owner!;
                    pressP0 = icon.Progress;
                    Check(icon.CurrentState == "Pressed", $"hamburger enters Pressed state on pointer down (actual={icon.CurrentState})");
                    Check(icon.IsPlaying, "hamburger press morph animation timer starts on pointer down");
                });
                await Task.Delay(60);
                await OnUi(() =>
                {
                    var toggle = FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!;
                    var icon = (F.AnimatedIcon)toggle.FirstChild!.Owner!;
                    double midP = icon.Progress;
                    var midPixels = SnapshotRegion(toggle.BoundingRect, out _);
                    Info($"Press mid (60ms): Progress={midP:F4} diffFromHover={SumAbsDiff(hoverPixels, midPixels)}");
                    Check((midP > pressP0 + 0.005) || (!icon.IsPlaying && midP > pressP0), $"hamburger press animation timeline Progress advances ({pressP0:F4} -> {midP:F4})");
                    Check(SumAbsDiff(hoverPixels, midPixels) > 200, "hamburger rendered pixels change during press morph");
                });
                await Task.Delay(240);
                await OnUi(() =>
                {
                    var toggle = FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!;
                    var icon = (F.AnimatedIcon)toggle.FirstChild!.Owner!;
                    pressPEnd = icon.Progress;
                    pressedPixels = SnapshotRegion(toggle.BoundingRect, out _);
                    Info($"Press end (300ms): Progress={pressPEnd:F4} diffHoverToPressed={SumAbsDiff(hoverPixels, pressedPixels)}");
                    Check(pressPEnd > pressP0 + 0.05, $"press animation progressed toward pressed end pose ({pressP0:F4}->{pressPEnd:F4})");
                    SaveTourProofImage(Root!, Path.Combine(output, "02-hamburger-pressed.png"));
                    PointerUp(toggleCenter);
                    Check(icon.IsPlaying, "hamburger release morph animation plays on pointer up");
                });                await Task.Delay(650);
                await OnUi(() =>
                {
                    Check(!pane.Peek(), "hamburger click collapses NavigationView pane (pane=false)");
                    var host = NavHost();
                    var paneEl = FindIn(host, e => e.GetAttribute("part") == "pane")!;
                    var paneRect = paneEl.BoundingRect;
                    Info($"Collapsed pane width={paneRect.Width:F2}");
                    Check(paneRect.Width >= 45 && paneRect.Width <= 51, "collapsed pane width settles at compact 48px rail");
                    var firstRow = NeedRow(AppLocale.Text("启动页"));
                    Check(firstRow.Children.Count == 1, "compact rail rows hide labels (icon only)");
                    var toggle = FindIn(host, e => e.HasClass("backend-pane-toggle"))!;
                    var firstGlyph = FindIn(firstRow, e => e.HasClass("fl-nav-glyph"))!.BoundingRect;
                    var toggleIconRect = toggle.FirstChild!.BoundingRect;
                    Check(Math.Abs(toggleIconRect.X - firstGlyph.X) < 2, "hamburger icon and menu icons stay aligned in compact rail");
                    SaveTourProofImage(Root!, Path.Combine(output, "03-nav-compact.png"));
                });
                await OnUi(() => RealClick(FindIn(NavHost(), e => e.HasClass("backend-pane-toggle"))!));
                await Task.Delay(650);
                await OnUi(() =>
                {
                    Check(pane.Peek(), "second hamburger click expands NavigationView pane (pane=true)");
                    var paneEl = FindIn(NavHost(), e => e.GetAttribute("part") == "pane")!;
                    Check(paneEl.BoundingRect.Width >= 197 && paneEl.BoundingRect.Width <= 203, "expanded pane width returns to 200px");
                    Check(NeedRow(AppLocale.Text("启动页")).Children.Count >= 2, "expanded rows show icon and text label");
                    SaveTourProofImage(Root!, Path.Combine(output, "04-nav-expanded-after.png"));
                });

                // 3. Library row click navigation and pill movement.
                await OnUi(() => RealClick(NeedRow(AppLocale.Text("队伍信息"))));
                await Task.Delay(850);
                await OnUi(() =>
                {
                    Check(page.Peek() == "team", "clicking library nav row navigates to team page");
                    var teamRow = NeedRow(AppLocale.Text("队伍信息"));
                    Check(teamRow.GetAttribute("aria-current") == "page", "team row becomes aria-current=page");
                    var pillClip = FindIn(NavHost(), e => e.Children.Any(c => c.HasClass("fl-nav-pill-incoming"))) ?? throw new InvalidOperationException("No incoming pill clip on team");
                    var teamRect = teamRow.BoundingRect;
                    var pillRect = pillClip.BoundingRect;
                    Check(Math.Abs(pillRect.Y - teamRect.Y) < 3, $"selection pill moves to clicked row (pillY={pillRect.Y:F1}, teamY={teamRect.Y:F1})");
                    SaveTourProofImage(Root!, Path.Combine(output, "05-team-selected.png"));
                });
                await OnUi(() => RealClick(NeedRow(AppLocale.Text("前台管理"))));
                await Task.Delay(1000);
                await OnUi(() =>
                {
                    Check(page.Peek() == "front", "clicking pinned front footer navigates to front page");
                    Check(NavHost().Children.Count > 0, "navigation host alive after front navigation");
                });

                // 4. Front page has no blank gap above tabs and full toolbar/cards visible.
                await OnUi(() =>
                {
                    var frontHost = NeedById("FrontManageTabs");
                    var global = FindIn(RootElement(), e => e.HasClass("global")) ?? throw new InvalidOperationException("Global strip missing");
                    var globalRect = global.BoundingRect;
                    var hostRect = frontHost.BoundingRect;
                    double gap = hostRect.Y - (globalRect.Y + globalRect.Height);
                    var topNav = FindIn(frontHost, e => e.HasClass("fl-nav-top"))!;
                    var topRect = topNav.BoundingRect;
                    Info($"Front geometry: globalBottom={globalRect.Y + globalRect.Height:F1}, frontHostTop={hostRect.Y:F1}, gap={gap:F1}, topNavY={topRect.Y:F1}");
                    Check(gap >= -1 && gap <= 12, $"no abnormal blank area between GlobalStrip and front tabs (gap={gap:F1}px)");
                    Check(Math.Abs(topRect.Y - hostRect.Y) <= 2, "top tabs render immediately at top of front-tab-host");

                    var allCard = FindIn(frontHost, e => e.HasClass("front-all")) ?? throw new InvalidOperationException("Toolbar card missing");
                    var panel = FindIn(frontHost, e => e.HasClass("front-tab-panel"))!;
                    var allRect = allCard.BoundingRect;
                    var panelRect = panel.BoundingRect;
                    Info($"Front toolbar card rect=({allRect.X:F1},{allRect.Y:F1},{allRect.Width:F1},{allRect.Height:F1}) panel=({panelRect.X:F1},{panelRect.Y:F1},{panelRect.Width:F1},{panelRect.Height:F1})");
                    Check(allRect.Height >= 105, $"toolbar card not vertically crushed (height={allRect.Height:F1})");
                    Check(allRect.Y >= panelRect.Y - 2 && allRect.Y + allRect.Height <= panelRect.Y + panelRect.Height + 2, "entire toolbar card visible inside scroll viewport");
                    var titleEl = TextLeaves(frontHost, "所有前台窗口").FirstOrDefault() ?? throw new InvalidOperationException("Toolbar title text missing");
                    var titleRect = titleEl.BoundingRect;
                    Check(titleRect.Y >= allRect.Y - 1 && titleRect.Y + titleRect.Height <= allRect.Y + allRect.Height + 1, "toolbar title text inside card bounds");
                    var cards = AllIn(frontHost, e => e.HasClass("front-win-card"));
                    Check(cards.Count >= 3, "window group cards render below toolbar");
                    Check(cards[0].BoundingRect.Y >= allRect.Y + allRect.Height - 2, "first window card positioned below toolbar without overlap");
                    SaveTourProofImage(Root!, Path.Combine(output, "06-front-windows.png"));

                    var pkgTab = FindIn(topNav, e => e.HasClass("fl-nav-row") && e.GetAttribute("aria-label") == "布局包")!;
                    RealClick(pkgTab);
                });
                await Task.Delay(900);
                await OnUi(() =>
                {
                    Check(frontManageTab.Peek() == 1, "front top tab switches to Layout Packages");
                    SaveTourProofImage(Root!, Path.Combine(output, "07-front-packages.png"));
                    var topNav = FindIn(NeedById("FrontManageTabs"), e => e.HasClass("fl-nav-top"))!;
                    var tab0 = FindIn(topNav, e => e.HasClass("fl-nav-row") && e.GetAttribute("aria-label") == "前台窗口")!;
                    RealClick(tab0);
                });
                await Task.Delay(700);

                // 5. Settings author is Hajiyi first, other contributors follow in original order.
                await OnUi(() => RealClick(NeedRow(AppLocale.Text("设置"))));
                await Task.Delay(1000);
                await OnUi(() =>
                {
                    Check(page.Peek() == "settings", "settings footer navigates to settings page");
                    settingsContributorsOpen.Value = true;
                    Refresh();
                });
                await Task.Delay(500);
                await OnUi(() =>
                {
                    var about = FindIn(RootElement(), e => e.GetAttribute("id") == "SettingsAbout")!;
                    Check(TextLeaves(about, AuthorDetailsText()).Count > 0, "settings About header shows Author Hajiyi");
                    Check(TextLeaves(RootElement(), "软件作者：零风PLFJY").Count == 0, "old Zero PLFJY author line removed from header");
                    string[] order = ["哈基毅力", "零风PLFJY", "Zack", "天启", "张之律", "tp"];
                    double lastY = double.MinValue;
                    Element? hajiyiNameEl = null;
                    foreach (var name in order)
                    {
                        var el = TextLeaves(RootElement(), name).FirstOrDefault() ?? throw new InvalidOperationException("Contributor missing: " + name);
                        var r = el.BoundingRect;
                        Info($"Contributor {name} Y={r.Y:F1}");
                        Check(r.Y > lastY, $"contributor order: {name} is below previous contributor");
                        lastY = r.Y;
                        if (name == "哈基毅力") hajiyiNameEl = el;
                    }
                    Check(hajiyiNameEl is not null, "Hajiyi contributor row rendered");
                    Element? rowContainer = hajiyiNameEl;
                    Element? avatarEl = null;
                    for (int i = 0; i < 6 && rowContainer is not null; i++)
                    {
                        avatarEl = FindIn(rowContainer, e => e.GetType().Name == "ImageElement");
                        if (avatarEl is not null) break;
                        rowContainer = rowContainer.Parent;
                    }
                    Check(avatarEl is not null, "Hajiyi avatar image rendered");
                    if (avatarEl is not null)
                    {
                        var ar = avatarEl.BoundingRect;
                        Info($"Hajiyi avatar rect=({ar.X:F1},{ar.Y:F1},{ar.Width:F1},{ar.Height:F1}) nameY={hajiyiNameEl.BoundingRect.Y:F1}");
                        Check(Math.Abs(ar.Y - hajiyiNameEl.BoundingRect.Y) < 40 && ar.Width >= 35, "Hajiyi avatar sits beside Hajiyi name");
                        Check(ar.X < hajiyiNameEl.BoundingRect.X, "Hajiyi avatar is to the left of Hajiyi name");
                        if (TextLeaves(RootElement(), "软件作者 · AwAUI 原生移植与维护").FirstOrDefault() is { } roleEl)
                        {
                            double dx = Math.Abs(roleEl.BoundingRect.X - hajiyiNameEl.BoundingRect.X);
                            Info($"Contributor text left alignment: nameX={hajiyiNameEl.BoundingRect.X:F1} roleX={roleEl.BoundingRect.X:F1} dx={dx:F2}");
                            Check(dx < 2, $"contributor name and role text are left-aligned (dx={dx:F2}px)");
                        }
                    }
                    if (FindIn(RootElement(), e => e.HasClass("settings-content")) is { } sc && sc.ScrollController is { } controller)
                    {
                        double targetY = controller.OffsetY + (about.BoundingRect.Y - sc.BoundingRect.Y) - 12;
                        _ = controller.ScrollTo(0.0, Math.Max(0, targetY), ScrollAnimation.Instant);
                    }
                });
                await Task.Delay(600);
                await OnUi(() =>
                {
                    SaveTourProofImage(Root!, Path.Combine(output, "08-settings-author.png"));
                    if (FindIn(RootElement(), e => e.GetAttribute("id") == "SettingsContributors") is { } contrib && FindIn(RootElement(), e => e.HasClass("settings-content")) is { } sc && sc.ScrollController is { } controller)
                    {
                        double targetY = controller.OffsetY + (contrib.BoundingRect.Y - sc.BoundingRect.Y) - 8;
                        _ = controller.ScrollTo(0.0, Math.Max(0, targetY), ScrollAnimation.Instant);
                    }
                });
                await Task.Delay(700);
                await OnUi(() => SaveTourProofImage(Root!, Path.Combine(output, "08b-settings-contributors.png")));

                // 6. Front layout designer uses single client-area Fluent titlebar (no duplicate OS titlebar).
                await OnUi(() => OpenNativeLayoutEditor("BpWindow"));
                await Task.Delay(1600);
                IntPtr designerHwnd = IntPtr.Zero;
                await OnUi(() =>
                {
                    var w = nativeDesignerWindow ?? throw new InvalidOperationException("Designer window was not created");
                    Check(w.Decorations == WindowDecorations.ExtendClientArea, "designer window Decorations is ExtendClientArea");
                    Check(w.UsesClientSideDecorations, "designer window uses client-side decorations (no native caption bar)");
                    Check(w.Decorations == (HostWindow?.Decorations ?? WindowDecorations.ExtendClientArea), "designer window chrome mode matches main window");
                    var contentHost = (DesignerContentHost?)w.Content;
                    var dRoot = contentHost?.ProofRoot ?? throw new InvalidOperationException("Designer UIRoot not mounted yet");
                    var titlebars = AllIn(dRoot.RootElement, e => e.HasClass("fwtb"));
                    var captionBtns = AllIn(dRoot.RootElement, e => e.HasClass("fwtb-caption"));
                    Check(titlebars.Count == 1, $"designer has exactly one FluentTitleBar (count={titlebars.Count})");
                    Check(captionBtns.Count == 3, $"designer has exactly one set of 3 caption buttons (count={captionBtns.Count})");
                    var tbRect = titlebars[0].BoundingRect;
                    Info($"Designer FluentTitleBar rect=({tbRect.X:F1},{tbRect.Y:F1},{tbRect.Width:F1},{tbRect.Height:F1}) ClientSize={w.ClientSize.Width}x{w.ClientSize.Height}");
                    Check(tbRect.Y < 2, "FluentTitleBar sits at top of client area");
                    SaveTourProofImage(dRoot, Path.Combine(output, "09-editor-client.png"));
                    if (w.TryGetPlatformHandle() is { } ph) designerHwnd = ph.Handle;
                    if (w.NonClientHitTest is { } nht)
                    {
                        var captionKind = nht(new Point(150, 17));
                        Check(captionKind == WindowHitTestKind.Caption, $"designer titlebar area is draggable (hit={captionKind})");
                        var closeKind = nht(new Point((float)w.ClientSize.Width - 18, 17));
                        Check(closeKind == WindowHitTestKind.Client, $"designer caption button area routes clicks to client buttons (hit={closeKind})");
                    }
                });
                await Task.Delay(700);
                if (designerHwnd != IntPtr.Zero)
                {
                    CaptureNativeWindow(designerHwnd, Path.Combine(output, "10-editor-native-window.png"));
                    Info("Captured native designer window frame via PrintWindow.");
                }
                await OnUi(() =>
                {
                    if (nativeDesignerWindow is not { } w) return;
                    var dRoot = ((DesignerContentHost?)w.Content)?.ProofRoot;
                    if (dRoot is null) return;
                    var closeCap = AllIn(dRoot.RootElement, e => e.HasClass("fwtb-caption")).LastOrDefault();
                    if (closeCap is null) return;
                    var cRect = closeCap.BoundingRect;
                    var cCenter = new Point((float)(cRect.X + cRect.Width / 2), (float)(cRect.Y + cRect.Height / 2));
                    dRoot.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, cCenter, PointerButtons.None, PointerButtons.None, KeyModifiers.None, TimeSpan.Zero));
                    dRoot.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, cCenter, PointerButtons.Left, PointerButtons.Left, KeyModifiers.None, TimeSpan.FromMilliseconds(1)));
                    dRoot.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, cCenter, PointerButtons.Left, PointerButtons.None, KeyModifiers.None, TimeSpan.FromMilliseconds(2)));
                    Info("Dispatched real click on designer FluentTitleBar close button.");
                });
                await Task.Delay(800);
                await OnUi(() =>
                {
                    bool closedByClick = nativeDesignerWindow is null || nativeDesignerWindow.IsClosed;
                    Check(closedByClick, "real click on custom close button closes designer window cleanly");
                    if (nativeDesignerWindow is { IsClosed: false } rem) rem.Close();
                });
                await Task.Delay(500);

                File.WriteAllText(Path.Combine(output, "FINISHED"), "success");
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(output, "ERROR.txt"), ex.ToString());
            }
            finally
            {
                await OnUi(() => HostWindow?.Close());
            }
        });
    }

    const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, byte[] lpvBits, IntPtr lpbi, uint uUsage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    static void CaptureNativeWindow(IntPtr hwnd, string path)
    {
        GetWindowRect(hwnd, out var r);
        int w = Math.Max(1, r.Right - r.Left), h = Math.Max(1, r.Bottom - r.Top);
        IntPtr screenDc = GetDC(IntPtr.Zero), memDc = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero, bmi = IntPtr.Zero;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            bmp = CreateCompatibleBitmap(screenDc, w, h);
            old = SelectObject(memDc, bmp);
            uint flags = PrintWindow(hwnd, memDc, 2) ? 2u : 0u;
            PrintWindow(hwnd, memDc, flags);
            var buffer = new byte[w * h * 4];
            bmi = Marshal.AllocHGlobal(64);
            for (int i = 0; i < 64; i++) Marshal.WriteByte(bmi, i, 0);
            Marshal.WriteInt32(bmi, 0, 40);
            Marshal.WriteInt32(bmi, 4, w);
            Marshal.WriteInt32(bmi, 8, h);
            Marshal.WriteInt16(bmi, 12, 1);
            Marshal.WriteInt16(bmi, 14, 32);
            int lines = GetDIBits(memDc, bmp, 0, (uint)h, buffer, bmi, 0);
            if (lines != h) throw new InvalidOperationException($"GetDIBits failed: {lines}/{h}");
            var rgba = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w * 4, dstRow = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    int s = srcRow + x * 4, d = dstRow + x * 4;
                    rgba[d] = buffer[s + 2];
                    rgba[d + 1] = buffer[s + 1];
                    rgba[d + 2] = buffer[s];
                    rgba[d + 3] = 255;
                }
            }
            SaveRgbaPng(w, h, rgba, path);
        }
        finally
        {
            if (bmi != IntPtr.Zero) Marshal.FreeHGlobal(bmi);
            if (old != IntPtr.Zero) SelectObject(memDc, old);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    static void SaveRgbaPng(int width, int height, byte[] rgba, string path)
    {
        using var dest = new FileStream(path, FileMode.Create, FileAccess.Write);
        dest.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string tag, byte[] bytes)
        {
            Span<byte> word = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(word, bytes.Length); dest.Write(word);
            var name = System.Text.Encoding.ASCII.GetBytes(tag); dest.Write(name); dest.Write(bytes);
            uint crc = 0xffffffff;
            foreach (var b in name.Concat(bytes)) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0); }
            BinaryPrimitives.WriteUInt32BigEndian(word, ~crc); dest.Write(word);
        }
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = 6;
        Chunk("IHDR", header);
        var raw = new byte[(width * 4 + 1) * height];
        for (int y = 0; y < height; y++)
            Array.Copy(rgba, y * width * 4, raw, y * (width * 4 + 1) + 1, width * 4);
        using var ms = new MemoryStream();
        using (var zs = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) zs.Write(raw);
        Chunk("IDAT", ms.ToArray());
        Chunk("IEND", []);
    }
}
