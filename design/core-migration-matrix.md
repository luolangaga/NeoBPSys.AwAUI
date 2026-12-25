# NeoBPSys AwAUI: source-level migration audit

Scope: locked original reference 27d200c337f938e8930b343eb35ee2c12aa6bc7f. The TSV enumerates every C# file in the four requested original directories. CurrentPathEvidence specifies existing local code, including method labels where useful; a related path is not proof of full equivalent behavior.

Native AOT regression reached 38 cases including actual original score rules, multilingual catalogs and real legacy v2 eight-window conversion. Native frontend loads actual v3 layouts/BPUI, web renderer and selected-window OCR have real implementations. None of those tests prove all UI interactions.

## High-priority remaining user features

1. Announcements and application updates: RemoteAnnouncementService + AnnouncementCenterViewModel have no evidenced native UI/cache/unread/detail flow. UpdaterService currently has only release webpage link and prerelease switch; check/download/integrity/apply unavailable. Must use the new AwAUI release identity rather than old WPF installer.
2. OS BPUI integration and archive compatibility: BpuiFileActivationService and BpuiFileAssociationService not ported end-to-end. Manual ZIP .bpui import and explicit loose legacy conversion exist; 7z/format detection, progress, original legacy archive extraction and opened-file activation need adapters.
3. Front package manager: Import/activate one package, default restore, opening declared custom windows and export do not equal installed package CRUD/version conflict/duplicate/create-delete custom windows, resource/font management and reference cleanup. Legacy converter covers 8 windows/common styles/selected images/score cells; MapBpV1 and independent folded coordinates were unsupported upstream; unknown data and unselected resources stay preserved.
4. Designer/behavior: Drag/resize/control CRUD, JSON properties, undo/redo and a graph runtime subset (start/end/if/parallel/delay/set/reset/animate) exist. Fully typed property grids, binding/resource/font browsers, smart snap, multi-selection/layers, zoom/templates, visual graph nodes/connections, loop/trigger editors, animation parts, clipboard and graph validation incomplete.
5. Live transitions/rendering: explicit AOT bindings and actual layout rendering present. Original character presentation snapshot/queue, per-part geometry/cache/effect fidelity, formatting, complete events and high-FPS behavior need focused verification.
6. SmartBP: native Tesseract, selected PrintWindow/WGC capture, stability and parser meaningful. Original Paddle/CUDA runtime/device management and all phases/profiles/hotkeys/data-table OCR auto-apply require work or clear scope decision.
7. Host lifecycle/settings: tested portable settings/archive service exists, shell currently uses own Settings.json path. Original restart/elevate, single-instance activation, snackbar/infobar behavior, full settings, product tour and update/mirror options not all ported.

## Direct reuse candidates

- Core/Services/FrontedLayout/FrontedNumericExpressionEvaluator.cs: pure numeric parser for behavior runtime.
- Core/Services/FrontedLayout/FrontedPackageVersionComparer.cs: pure version comparison for package catalog.
- Core/Services/Archives/SevenZipProgressParser.cs: pure progress parser; archive execution separately needs trusted tool.
- FrontedLayoutNumberNormalizer, FrontedV3*Id/Path validators, FrontedParallelNodePorts, FrontedTriggerFilterTextComparer: low-risk helpers.
- FrontedDesignerSmartSnapHelper: original alignment algorithm, adapt geometry DTOs.
- host Services/ReleaseAssetUrlBuilder.cs and GitHubDownloadUrlResolver.cs: portable after helper/logger/settings adaptations; adapt release identity.
- host Services/RemoteAnnouncementService.cs: verification/cache/network logic reusable after locale/logger/source-generated JSON adaptation.

## Status definitions

COVERED_CORE_OR_EQUIVALENT = verified domain or equivalent foundation; PARTIAL_ADAPTER = real local counterpart with outstanding semantics/integration; PORTABLE_REUSE_CANDIDATE = original helper may be reused (may have partial substitute); NEEDS_ADAPTATION = unmatched or missing workflow; AUTHORIZED_DYNAMIC_PLUGIN_REMOVAL = outside Native AOT scope under user approval; OPTIONAL_DIAGNOSTIC_OR_RETIRED = obsolete/diagnostic only (interactive debugger still an advanced user tool). Counts are per source file, NOT feature percentage. External dynamic plugins may be excluded; static built-in SmartBP and Web Renderer remain in scope.

## Round 4 source coverage update

This is a source/fixture update, not an assertion of pixel-level end-to-end completion. The file-by-file TSV snapshots remain original-path evidence; this addendum supersedes their older P1 descriptions when a counterpart below exists.

| Prior gap | New local counterpart | Independent Windows evidence | Still to accept |
|---|---|---|---|
| 7z and ZIP BPUI compatibility | Core/Services/Archives/SevenZipArchiveService.cs; UI/FileActivation.cs; UI/FrontAndSettings.cs | AOT 41/41; genuine 7z to normalized ZIP; extracted 8/8 original UI windows and package PNG | Full interactive picker, large real package timing |
| Existing-instance BPUI activation | Core/Services/PortableBpuiActivationRelay.cs; UI/FileActivation.cs; Program.cs | AOT 9/9 on same-user named pipe; wrong extension, missing file and another instance identity refused | Actual opt-in Windows association deliberately not changed in tests |
| Original live character presentation/behavior | Core/Services/PortableFrontedCharacterTransitionQueue.cs; Frontend/FrontedBehaviorRuntime.cs; UI/WebStreamPage.cs | AOT 22/22 with genuine BpWindow behavior graph; unique retained midpoint, exit/enter ordering and cancellation; Web AOT 24/24 including authoritative reconnect | Real broadcast, full effect visual comparison, extreme concurrent inputs |
| Binding browser and multi-source formatting | Frontend/FrontedBindingCatalog.json; UI/FrontedBindingEditors.cs; UI/FrontAndSettings.cs | Native retained 714/714 actual original paths resolved in a populated synthetic match; format/source reordering verified | Full visual typed property editor parity |
| Graph designer | UI/FrontedGraphCanvas.cs; UI/FrontedBehaviorEditor.cs | Native RawPointerEvent drag moved node 100x50 logical pixels and connected two ports; genuine source graph validation | All graph node/port variants, clipboard, zoom, animation timeline and original visuals |
| ForceSync/reconciliation | Ocr/BpForceSyncPlanner.cs; UI/SmartBpForceSyncPage.cs | Managed 72/72 including original phase order, correction, explicit-empty rules, stale context, identity swaps, bounded confidence | Native/AOT integrated candidate and real live game are distinct pending checks |
| ProductTour native targeting | UI/ProductTourSpotlight.cs; UI/ProductTourPage.cs | Actual UI layout geometry and original 96 steps/52 packages, stable identifiers and real navigation invocations in source | Per-window target coverage and actual overlay interactions; no tutorial actions mutate real match |
| Announcements and update metadata | Announcements/; UI/AnnouncementsPage.cs | Isolated Native AOT 15/15 tested verified metadata, local cache and read state; no real feed connection | A migration-specific update feed/install workflow has not been released; never install original WPF installer |
| Layout package workspace | Frontend/FrontedPackageWorkspace.cs; UI/FrontedPackageManagement.cs | Original layouts, new ninth window, PNG/TTF import/export, resource rewrite, archive/restore, behavior persistence in actual fixture | Full UI/screens, complex graph and resource dependency parity |

Native OCR remains Tesseract with actual 40/42 synthetic labels, selected-window WGC/PrintWindow; original Paddle/Rapid/CUDA device/pipeline parity not established. Externally-loaded dynamic plugins intentionally removed under user approval; static WebRenderer and SmartBP remain maintained. No claim of complete source equivalence, pixel-level fidelity, real live OBS/game operation, native ARM64, or measured 60 FPS.

## Round 6 acceptance (2026-12-25)

Actual immutable Windows Native AOT candidate: `artifacts/aot-review-20261225-r6/NeoBPSys.AwAUI.exe`, 39,907,328 bytes, SHA-256 `5B988701FDB10D633CE4D7F7307D11727AF893B9E3A3847F96E5D7ECD5C77211`; 0 IL2026/IL3050/other IL warnings, 3 pre-existing ordinary C# model warnings. Built and exercised against the local FluentUI source package; no original user profile or real match. This is an interim review candidate, not complete 1:1 release.

- Input regression reproduced in r5 using real WM_LBUTTONDOWN/UP, WM_CHAR, VK_BACK and actual domain confirmation: only the final character survived. Cause was stale controlled Text in the host plus component props not adopted under AwAUIUseMarkup=false. Shared FrontedInputField now uses local reactive state with explicit PropsEqual/AdoptProps, and editable ComboBox drafts update reactive state. Real r6 same EXE native Win32 keyboard changed ProbeABC to ProbeAB and actual current team, timer 30 to 37, title toolbar HTCLIENT. Independent wrapped exact-source probe verified external reset followed by real WM_CHAR RESETx/RESETxy. Actual r6 UI proofs: 12 host timer/role, 10 SmartBP fields, 13 team/statistics controls, actual tutorial 12; committed CJK text is verified, physical Windows IME composition is not.
- ProductTour spotlight uses original geometry/options/assets, actual navigation hit-testing, user action signal gate, isolated real Core domain practice. Main native overlay checked 12/12 plus basic geometry/signal 9/9. Full 96 step walkthrough and independent modal/window targeting still pending.
- Transparent live output: actual installed AwAUI 0.3.6 uses native D3D11 DirectComposition swap chain with DXGI premultiplied alpha. Clearing only real transparent output root corrected false opaque background; native front BP has exact 3,323,589 fully transparent pixels matching original, dynamic alpha 128→87→64 and clip 0→verified. Pixel-level visual differences still tracked: BP-layout ROI RGB>8 31.219%, others vary; actual output geometry/alpha does not imply renderer/effect equality.
- WebRenderer actual isolated Chromium 42/42 across 8 routes, 2 independent outputs, real assets, score/talent and map corrections; actual OBS 32.0.1 portable temporary profile CEF Browser Source connected loopback WS, no real profile/live stream/recording touched. Original React 76/76, native IPC/WS 24/24, Core+dual sockets 26/26, transition queue/real graph 23/23.
- Original core historic game restoration: NativeAOT 45/45; saved camps, player identity/assignment and postgame values, cross-round temporary global bans, stale Game subscription cleanup, archived BO3/BO5 optional field.
- Inputs/editors: actual 714/714 original binding leaves, multipath reorder/format; real pointer drag, connect, edge-delete; real ComboBox keyboard Home/Down/Enter persisted selected flow.delay. Package workspace 19/19. Exact visual/native controls and full graph/easing timeline remain pending.
- Rapid OCR CPU verified independently for a synthetic Latin model with 5 names/25 numeric values, sidecar protocol uses native AOT, but current review r6 may predate final Latin dictionary hash correction. Tesseract is the default; no GPU runtime or real game validation. Do not treat Rapid as ready in r6.
