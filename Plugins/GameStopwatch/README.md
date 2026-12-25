# Native static extension: Game Stopwatch

Source: [PLFJY/neo-bpsys-wpf](https://github.com/PLFJY/neo-bpsys-wpf), locked upstream commit `27d200c337f938e8930b343eb35ee2c12aa6bc7f`, `Built-inPlugins/neo-bpsys-wpf.GameStopwatch`. Original manifest author: Zero PLFJY; upstream GNU GPL-3.0. This derived implementation is distributed under the included GPL-3.0 license. The upstream icon and WPF/PixiEditor binaries are not copied into this module.

## Host API

- Reference `Plugins/GameStopwatch/NeoBPSys.GameStopwatch.csproj`; namespace `NeoBPSys.AwAUI.Plugins.GameStopwatch`.
- Instantiate `GameStopwatchModule(settingsPath, captureTest:false)` lazily on the UI dispatcher. Keep one module while enabled. Use the new app's private settings path, not the prior WPF app config. `CreateSettingsPage(locale)` supplies native AwA/Fluent controls. `ShowOverlay()` and `HideOverlay()` preserve a single HWND; disable/dispose closes it and saves appearance. All module lifecycle operations occur on host UI dispatcher.
- Stable original plugin/page/window IDs exposed as constants. No runtime DLL loading. `GameStopwatchService` has `Start()`, `Pause()`, `Reset()`, `DisplayText`, `Elapsed`, `TextColor`, `FontFamilyName`, `FontSize`, `WindowSize`; consumers needing current display use `ObserveDisplay` and dispose the lease when not visible.

## Original behavior mapped

- Original GameStopwatchEntry: static host lifecycle rather than runtime-discovered WPF assembly; preserves manifest identity and front-window identity.
- Original stopwatch service: monotonic elapsed clock, unbounded cumulative minutes (`61:09`), pause/resume and reset to stopped `00:00`. One 250-ms visible timer only while running and subscribed, emits only on change of rendered seconds. The hidden clock continues with no visual sampling.
- Original backend page / VM: actual native buttons, color picker with alpha, installed system font selector, font size 12–300, width 80–4096 DIPs. Defaults white, Arial, 48 and 320. Original `Settings.json` property names, six-digit color compatibility and absent width default retained; generated JSON metadata, atomic final writes.
- Original front window / VM: transparent captionless single native window, no taskbar entry, 8-DIP padding, non-resizable and draggable native caption hit area; width plus font-derived height; close hides, reopen preserves capture identity. Chinese/English/Japanese local labels; ordinary keyboard button navigation, no newly invented global shortcut.

## Reproducible proof

From the repository root, `dotnet publish Tests/GameStopwatchProof/GameStopwatch.Proof.csproj -c Release -r win-x64 -o artifacts/GameStopwatchProof` then `artifacts/GameStopwatchProof/GameStopwatch.Proof.exe --service <unique-private-dir>` and `artifacts/GameStopwatchProof/GameStopwatch.Proof.exe --ui <unique-private-dir>` with a desktop session. The UI fixture uses only app-owned offscreen HWNDs, no user-input injection to other applications, real root hit-testing and raw control events. No user Windows/OBS windows are captured.

Verified 2026-12-25: actual NativeAOT code generation; no IL/compiler warnings/errors. 16/16 service checks; 32/32 native UI checks, including actual keyboard selection Arial→Bahnschrift, ARGB changes, numeric input, native caption/taskbar style, GL/visual window state, identical HWND after hide/show, 360×91 DIP sizing, continuous elapsed while hidden with zero timer samples, teardown. Proof SHA256 `E3D8FB43AF1C5CC0747B8133E9D9EA178F7946C1C263E9BCDBDE149B00555E26`. Actual app-owned screenshots at `ui-proof-8e2a5e7d480a47359805ff6e115f4fa7` in staging. No live broadcast, foreground OBS capture, original WPF pixel comparison, or physical presentation FPS claimed. The transparent AwA PNG snapshot can display black when viewed by a viewer on a dark backdrop; native window transparency uses AwA transparent creation.

