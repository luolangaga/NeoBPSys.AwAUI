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
