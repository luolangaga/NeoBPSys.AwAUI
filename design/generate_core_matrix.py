from pathlib import Path
import re,csv,collections
root=Path(r"C:\Users\luolan\Documents\NeoBPSys.AwAUI")
parts={
 "Core service":"reference/neo-bpsys-wpf.Core/Services",
 "Core abstraction":"reference/neo-bpsys-wpf.Core/Abstractions",
 "Host service":"reference/neo-bpsys-wpf/Services",
 "Host ViewModel":"reference/neo-bpsys-wpf/ViewModels"
}
CORE="Core/Services/"
FRONT="Frontend/"
UI="UI/"
def result(status,category,paths,note): return status,category,paths,note
def covered(category,paths,note):return result("COVERED_CORE_OR_EQUIVALENT",category,paths,note)
def partial(category,paths,note):return result("PARTIAL_ADAPTER",category,paths,note)
def missing(category,paths,note):return result("NEEDS_ADAPTATION",category,paths,note)
def reusable(category,paths,note):return result("PORTABLE_REUSE_CANDIDATE",category,paths,note)
def removed(category,paths,note):return result("AUTHORIZED_DYNAMIC_PLUGIN_REMOVAL",category,paths,note)
def debug(category,paths,note):return result("OPTIONAL_DIAGNOSTIC_OR_RETIRED",category,paths,note)
def foundation(name):
    return {
      "CharacterSelectionService":covered("BP",CORE+"PortableCharacterSelectionService.cs;"+UI+"BpPages.cs","Original resolution/commit/empty/swap and localized aliases; 38 Native AOT tests include BP core. UI uses adapted service."),
      "GameGuidanceService":covered("BP guidance",CORE+"PortableGameGuidanceService.cs;"+UI+"MainView.cs","Original rules, timer, navigation, snapshot and events."),
      "MatchScoreService":covered("score",CORE+"PortableMatchScoreService.cs;"+UI+"MatchDataPages.cs","Original score calculations/free result/settlement; native fixture."),
      "SharedDataService":covered("shared game",CORE+"PortableSharedDataService.cs;"+UI+"MainView.cs","Original roster, game new/import, count down, maps and current game state."),
      "SettingsHostService":partial("settings",CORE+"PortableSettingsHostService.cs;"+UI+"FrontAndSettings.cs","Core isolated config service tested; shell currently persists through its own Settings.json rather than invoking this host throughout."),
      "SettingsMigrationService":debug("settings",CORE+"PortableLegacyV2MigrationService.cs","Upstream obsolete no-op compatibility shim; real replacement exists."),
      "LegacyV2ConfigDetector":covered("legacy v2",CORE+"PortableLegacyV2MigrationService.cs:IsLegacyV2Config","Version classification preserves missing/null and explicit v2."),
      "LegacyV2StartupMigrationService":partial("legacy v2",CORE+"PortableLegacyV2MigrationService.cs;"+CORE+"PortableLegacyFrontedConverter.cs;"+UI+"LegacyFrontedImport.cs","Explicit copied source, safe conversion/import, no auto activation; original legacy archive pack extraction not equivalent."),
      "FilePickerService":partial("host platform",UI+"MainView.cs;"+UI+"LegacyFrontedImport.cs;"+UI+"FrontAndSettings.cs","Platform.Files file/folder selections; no dedicated full original service contract."),
      "FileDownloadService":reusable("download/update","Core/Helpers/RemoteImageLoader.cs","Only remote images implemented; original resumable general Downloader service absent, dependency needs AOT review."),
      "GitHubDownloadUrlResolver":reusable("updates/mirror",UI+"FrontAndSettings.cs","Portable logic after log/settings adapter; no native release-source/mirror probe UI."),
      "ReleaseAssetUrlBuilder":reusable("updates/mirror",UI+"FrontAndSettings.cs","Pure URL rules reusable after adapting artifact/repo names; must not point updater at original WPF installer."),
      "UpdaterService":missing("updates",UI+"FrontAndSettings.cs","Only original release link and pre-release setting; actual check/download/verify/apply unavailable; own release channel necessary."),
      "RemoteAnnouncementService":missing("announcements","UI/MainView.cs","Original signature/hash/cache/locale/read status/bridge absent; host WPF Localize dependency can adapt."),
      "GlobalRestartService":missing("host platform","UI/MainView.cs","Restart workflow not found; ordinary close/minimize exists."),
      "ElevationService":missing("host platform","Program.cs","Original elevate/relaunch path unverified; do not grant admin silently."),
      "ApplicationHostService":partial("host lifecycle","Program.cs;UI/MainView.cs","Native app lifecycle exists; original DI/startup background services and single-instance activation parity not demonstrated."),
      "BpuiFileActivationService":missing("file activation","UI/FrontAndSettings.cs;Program.cs","Manual BPUI import present; OS activation/open-with/redirected launch not evidenced."),
      "BpuiFileAssociationService":missing("file association","UI/FrontAndSettings.cs;Core/Models/Settings.cs","Original associate .bpui Windows registration/decline behavior not wired."),
      "BpuiPackageImportState":partial("package import","UI/FrontAndSettings.cs;UI/LegacyFrontedImport.cs","Explicit loading and activation by current path; original prompt/queue/session state not established."),
      "NavigationService":partial("host navigation","UI/MainView.cs","Page navigation; WPF NavigationService/view model registry contract not retained."),
      "ContentDialogService":partial("host dialogs","UI/MainView.cs:Confirm;UI/BpPages.cs","Fluent confirmation/reporting native; full async dialogs service contract not demonstrated."),
      "MessageBoxService":partial("host dialogs","UI/MainView.cs:Confirm","Native dialog substitute, not full message box overload parity."),
      "InfoBarService":partial("host notification","UI/MainView.cs:Report","Status/report exists; duration, severity, queue behavior not demonstrated."),
      "SnackbarService":partial("host notification","UI/MainView.cs:Report","Status reporting, not original transient snackbar lifecycle."),
      "TextSettingsNavigationService":partial("designer","UI/FrontedEditorPage.cs;UI/FrontAndSettings.cs","Direct editor/page navigation; original targeted text settings service not equivalent."),
      "FrontedCharacterTransitionQueue":partial("live character transitions","Core/Abstractions/Services/ICharacterTransitionQueue.cs;Core/Services/PortableCharacterSelectionService.cs;Frontend/FrontedBehaviorRuntime.cs;UI/MainView.cs","Original API retained and event-driven rendering present; actual queued snapshot/animation/coalescing bridge not proven."),
      "FrontedWindowService":partial("front windows","Frontend/FrontedCanvas.cs;UI/FrontAndSettings.cs:OpenFront;UI/MainView.cs","Native opening/closing/show/PIN and bindings; all host policies and custom-window lifecycle not demonstrated."),
      "FrontedDesignerI18nLocalizationService":partial("designer locale","UI/AppLocale.cs;UI/FrontedEditorPage.cs","Localized shell, original designer property/metadata localization not complete."),
      "FrontedPluginMetadataProvider":removed("external plugin metadata","Frontend/FrontedLayout.cs","Dynamic external plugin metadata/runtime intentionally excluded with user authorization; static built-ins must remain."),
      "WebGameProgressProvider":partial("web live output","UI/WebStreamPage.cs;Plugins/WebRenderer/WebState.cs;Plugins/WebRenderer/WebBridge.cs","Static web provider/IPC/native state present; original full localized display state parity not measured."),
      "WebRendererLocalizationBridge":partial("web locale","UI/AppLocale.cs;UI/WebStreamPage.cs;Plugins/WebRenderer/WebState.cs","Locale path and web bridge present; all original string/event coverage unverified."),
      "WindowCaptureService":partial("SmartBP capture","Ocr/ExplicitWindowFrameSource.cs;Ocr/WgcSelectedWindowFrameSource.cs;UI/SmartBpPage.cs","Explicit selected-window PrintWindow and WGC; original full method fallback/bitblt behavior not established for all devices."),
      "WindowCaptureService.Bitblt":partial("SmartBP capture","Ocr/ExplicitWindowFrameSource.cs","PrintWindow/native selected capture bridge, exact BitBlt fallback and capture alpha parity not demonstrated."),
      "WindowCaptureService.Platform":partial("SmartBP capture","Ocr/ExplicitWindowFrameSource.cs;Ocr/WgcSelectedWindowFrameSource.cs","Selected target and platform guard; no full original capture matrix."),
      "WindowCaptureService.Wgc":partial("SmartBP capture","Ocr/WgcSelectedWindowFrameSource.cs;Ocr/WgcHost/Program.cs","Native WGC helper, real chosen target fixture; user machine capture conditions remain variable."),
      "SmartBpAutoRecognitionGlobalControl":partial("SmartBP automation","Ocr/SmartBpNativeService.cs;Ocr/BpStability.cs;UI/SmartBpPage.cs","Recognition/control and stability/undo; original global hotkey/state full parity not demonstrated."),
      "SmartBpFeatureService":partial("SmartBP","Ocr/SmartBpNativeService.cs;UI/SmartBpPage.cs","Native built-in OCR instead of dynamic SmartBp module; original feature availability/config/phase scene parity incomplete."),
      "SmartBpModuleStorageProvider":partial("SmartBP storage","Ocr/Contracts.cs;Ocr/NativeTesseract.cs;Core/Models/Settings.cs","Static/native model path design; original persistent profile/cache/module path parity absent."),
      "SmartBpOcrModelPathProvider":partial("SmartBP storage","Ocr/NativeTesseract.cs;Ocr/SmartBpNativeService.cs","Bundled Tesseract models; original Paddle model selection/runtime provider not same."),
    }.get(name)
def classify(section,p):
    stem=p.stem; fn=p.name; rel=p.as_posix()
    name=stem
    if section=="Core abstraction" and name.startswith("I"):name=name[1:]
    if section=="Host service" and re.match(r"^I[A-Z]",name):name=name[1:]
    if name in {"PluginBase","PluginService","PluginInstallService","PluginMarketCatalogCache","PluginMarketService","PluginStatusService","FrontedPluginRegistrationContext","FrontedLayoutPluginDependencyScanner","FrontedBindingCatalogContributor","FrontedV3ControlAttribute","FrontedV3PartVisualAttribute"}:
        return removed("dynamic external plugins","Core/Models/Settings.cs;Frontend/FrontedLayout.cs","User permitted removing external/dynamic plugin mechanism for mandatory AOT. Built-in renderer/Web/OCR separately retained.")
    if name.startswith("SmartBpModuleManager") or name=="SmartBpModuleEntryPoint":
        return partial("SmartBP module/static replacement","Ocr/SmartBpNativeService.cs;Ocr/NativeTesseract.cs;UI/SmartBpPage.cs","Dynamic managed module loading superseded by built-in OCR for AOT. Original module installation/integrity/Paddle/CUDA management UI not equivalent; distinguish user feature from dynamic host.")
    if name in ("PaddleCudaPrerequisiteSetupService","CudaDeviceDetector","PaddleRuntimeBootstrapper","PaddleRuntimeComponentService","PaddleRuntimeManifestProvider","PaddleRuntimeState"):
        return missing("SmartBP backend","Ocr/NativeTesseract.cs;Core/Abstractions/Services/IOcrInferenceBackend.cs","Tesseract CPU built-in instead; original Paddle CUDA/runtime download/device/config/fallback not present.")
    if name=="OcrInferenceBackend":
        return covered("SmartBP backend","Core/Abstractions/Services/IOcrInferenceBackend.cs","Original enum retained, not backend implementation.")
    known=foundation(name)
    if known:return known
    if name=="ObservableObjectBase":return covered("observable domain","Core/Abstractions/ObservableObjectBase.cs","Original notifications, explicit AOT activation and retained IsActive serialization.")
    if name=="ViewModelBase":return partial("MVVM","UI/MainView.cs;Core/Abstractions/ObservableObjectBase.cs","Awa component state replacement; WPF VM base not needed verbatim.")
    if name in {"BackendPagesRegistryService","FrontedWindowRegistryService","FrontedWindowRegistry"}:
        return partial("host page/window registry","UI/MainView.cs;UI/FrontAndSettings.cs:ActiveWindows","Native static page list plus declared package custom windows; registry CRUD/creation incomplete.")
    if name=="ArchiveService" or name.startswith("SevenZip"):
        if name in {"SevenZipProgressParser","SevenZipToolLocator"}:return reusable("archive compatibility","Frontend/FrontedPackage.cs","Pure parser/tool locator reusable; only ZIP package loader presently verified.")
        return missing("archive compatibility","Frontend/FrontedPackage.cs;Core/Services/PortableLegacyV2MigrationService.cs","Actual ZIP BPUI extracted; original 7z/format sniff/progress and legacy packaged source extraction not implemented.")
    if name.startswith("FrontedLayoutPackageLegacyConverter") or name.startswith("LegacyConvert") or name.startswith("LegacyConversion") or name.startswith("LegacyFronted") or name=="LegacyFrontendInputSources":
        return partial("legacy layouts",CORE+"PortableLegacyFrontedConverter.cs;"+CORE+"PortableLegacyV2MigrationService.cs;Core/LegacyBlueprintTable.json;UI/LegacyFrontedImport.cs","Native 8-window fixture verified incl actual package loader; explicit copied files/resources, original MapBpV1 removed/folded geometry diagnostic; original full archive/font/all resource conversion and validator parity incomplete.")
    if name.startswith("FrontedLayoutPackageImporter") or name.startswith("FrontedLayoutPackageExporter"):
        return partial("package import/export","Frontend/FrontedPackage.cs;Frontend/FrontedPackageExport.cs;UI/FrontAndSettings.cs","Validated native v3 ZIP hash/path import, export; original image compression/metadata merge/overwrite/downgrade rules and 7z not fully replicated.")
    if name.startswith("FrontedLayoutPackageManager") or name=="FrontedCustomWindowRegistrySynchronizer" or name=="FrontedV3LayoutWindowConfigFactory":
        return partial("package management","Frontend/FrontedPackage.cs;UI/FrontAndSettings.cs;UI/FrontedEditorPage.cs","One active package/manual import/default restore and installed package custom windows; original installed package catalog CRUD/version comparison, create/duplicate custom windows and resource GC missing.")
    if name in {"FrontedPackageVersionComparer","FrontedLayoutNumberNormalizer","FrontedNumericExpressionEvaluator","FrontedTextLimitHelper","FrontedTriggerFilterTextComparer","FrontedV3LayoutWindowIdValidator","FrontedV3LayoutWindowPathHelper","FrontedV3ControlIdValidator","FrontedParallelNodePorts","FrontedBehaviorGuidHelper"}:
        current="Frontend/FrontedBehaviorRuntime.cs" if "Numeric" in name or "Trigger" in name or "Parallel" in name else "Frontend/FrontedPackage.cs;Frontend/FrontedLayout.cs;Frontend/FrontedDesignerDocument.cs"
        return reusable("portable utility",current,"Original largely pure helper; no same named port identified. Existing substitute may cover subset; inspect callers/constraints before reuse.")
    if any(x in name for x in ("SmartSnap","DesignerBounds","DesignerGeometry","PolygonVertex","ImageFrontedControlLayout","GlobalScoreRowCellLayout","MapV2InternalPartLayout","ShapeGradientAngle","FrontedClipInset")):
        return reusable("geometry helpers","Frontend/FrontedCanvas.cs;Frontend/FrontedDesignerDocument.cs;UI/FrontedEditorPage.cs","Original numeric/geometry logic reusable with data DTO; exact snap/part geometry/gradient behavior or helpers not proven in current renderer.")
    if any(x in name for x in ("EventDebug","Debugger")):
        return debug("behavior debugger","Frontend/FrontedBehaviorRuntime.cs;UI/FrontedBehaviorEditor.cs","Original dedicated interactive event debugger not present. Optional diagnostics only; if all designer tools are required, treat as gap.")
    if name=="NoopFrontedBehaviorService":
        return debug("behavior fallback","Frontend/FrontedBehaviorRuntime.cs:Empty","Original no-op fallback is not separate user functionality.")
    if any(x in name for x in ("FrontedPropertyGrid","PropertyDefinitionResolver","FrontedV3DesignSelection","StyleTransfer","FrontedDesignerInteraction","FrontedDesignerEditorVisual","FrontedControlDefaultConfig","FrontedControlNameGenerator","FrontedDesignerLayoutCatalog","FrontedBindingBrowser","FrontedResourceBrowser","FrontedDesignerLocalization","FrontedV3Storage","FrontedV3Geometry","GeometryTarget","BuiltInPartCollectionDefinitionResolver","BuiltInPartDefinitionResolver","FrontedV3PartDefinition","FrontedV3PartVisual")):
        return partial("designer tools","Frontend/FrontedDesignerDocument.cs;UI/FrontedEditorPage.cs","Basic drag/resize/clone/add/remove/undo/redo/plain JSON property editing; original typed property metadata, per-part controls, style transfer, brush/font/resource browsers, smart snap, advanced templates/selection/zoom missing or unverified.")
    if any(x in name for x in ("FrontedBinding","FrontedTextBinding","FrontedTextForeground","FrontedTextMultiBinding","DefaultFrontedBinding")):
        return partial("typed bindings","UI/FrontAndSettings.cs:FrontBindings;UI/FrontedBindingsExtensions.cs;Frontend/FrontedCanvas.cs","Static explicit AOT binding resolution and render; original reflection catalog intentionally replaced, full path validation/catalog/binding browser and all converter semantics not replicated.")
    if any(x in name for x in ("FrontedNode","FrontedBehavior","FrontedEventBus","FrontedGraph","FrontedNumericGraph","FrontedSharedDataBehavior","FrontedAnimation","AnimatableProperty","AnimationAdapter","FrontedTransition")):
        return partial("behavior/animation","Frontend/FrontedBehaviorRuntime.cs;Frontend/FrontedBehaviorDocument.cs;Frontend/FrontedCanvas.Behaviors.cs;UI/FrontedBehaviorEditor.cs;UI/MainView.cs:PublishBehavior","Original v1 graphs parsed/executed subset (start/end/if/parallel/delay/set/reset/animate) and UI JSON edit, but full node catalog, graph validation/visual connections, loop policy, part/event types, filtered triggers, copy/paste and every target/timing not established.")
    if any(x in name for x in ("FrontedResource","FrontedLocalResource","FrontedImage","FrontedPackageFont","FrontedFont","FrontedLayoutReference","FrontedUserLayout")):
        return partial("resources/font/layout storage","Frontend/FrontedLayout.cs:FrontedResourceResolver;Frontend/FrontedPackage.cs;UI/FrontedEditorPage.cs","Safe package path/resource resolution and local layout save; original image safety/compression, resource CRUD/browse/cleanup, font install/validation and package usage tracking incomplete.")
    if any(x in name for x in ("FrontedCanvas","FrontedLayoutService","FrontedLayoutValidator","FrontedWindowConfig","FrontedWindowIdentity","FrontedWindowLayoutOptions","FrontedLayoutDesign","FrontedLayoutLimits","FrontedV3Value")):
        return partial("layout contract","Frontend/FrontedLayout.cs;Frontend/FrontedDesignerDocument.cs;Frontend/FrontedPackage.cs","V3 window-centric parsing, Bo3 state, size/path checks; original detailed schema/control validation and layout host settings parity not comprehensive.")
    if section in ("Core abstraction","Core service"):
        if name=="WebLocalizationProvider":return partial("web locale","UI/AppLocale.cs;UI/WebStreamPage.cs;Plugins/WebRenderer/WebState.cs","Localization state bridge, full provider contract not proven.")
        if name=="CharacterTransitionQueue" or name=="FrontedCharacterPresentationService":return partial("character transition","Core/Abstractions/Services/ICharacterTransitionQueue.cs;Core/Services/PortableCharacterSelectionService.cs;Frontend/FrontedBehaviorRuntime.cs","Queue contract retained, no full concrete original snapshot/queue implementation.")
        if name.startswith("SmartBp"):return partial("SmartBP","Ocr/Contracts.cs;Ocr/SmartBpNativeService.cs;UI/SmartBpPage.cs","Portable OCR contracts and selected-window flow; original scenes/backend/details partial.")
        if any(x in name for x in ("Fronted","Shape","Polygon","Rectangle","BorderedImage","ImageFrontedControl","BackgroundTint","BackgroundImageTint","FrameworkElement","GaussianBlur")):
            return partial("native renderer","Frontend/FrontedCanvas.cs;Frontend/FrontedCanvas.Behaviors.cs;Frontend/FrontedTint.cs;Frontend/FrontedLayout.cs","AOT renderer reads actual eight layouts, basic native types and effects; WPF factory/cache/registry/part geometry/effect/adapter semantics not identical and all control variants not fully visually validated.")
        return missing("unclassified service","","No matching migration class located in current source; inspect dependency before implementation.")
    if name.startswith("DesignerPreview"):return partial("designer preview","UI/FrontedEditorPage.cs;Frontend/FrontedCanvas.cs","Current live binding preview exists; original isolated preview data/animation scope parity absent.")
    if name.startswith("FrontedDesignerPreview"):return partial("designer preview","UI/FrontedEditorPage.cs;Frontend/FrontedCanvas.Behaviors.cs","Preview uses actual renderer; original isolated playback navigation/scope not equivalent.")
    if section=="Host ViewModel":
        if name.startswith("PluginPage"):return removed("dynamic external plugin UI","UI/MainView.cs","Dynamic plugin market/page not required after explicit user approval; static OCR and Web Renderer retained.")
        if name=="AnnouncementCenterViewModel":return missing("announcements","UI/MainView.cs","No native unread announcements/detail collection found.")
        if name.startswith("BanHunPage") or name.startswith("BanSurPage") or name.startswith("PickPage") or name=="CharaSelectViewModelBase":
            return partial("BP selection","UI/BpPages.cs;Core/Services/PortableCharacterSelectionService.cs","Domain selection migrated with real aliases/empty/swap tests; exact filters, candidate cards, UX/animations and disabled slot states require per-command UI verification.")
        if name.startswith("MapBpPage"):return partial("map BP","UI/BpPages.cs;Core/Models/Game.cs;Core/Models/MapV2.cs","Native map picks/bans/side, original shared state; all buttons/keyboard and event parity not demonstrated.")
        if name.startswith("TeamInfo"):return partial("team management","UI/MatchDataPages.cs;UI/MatchDataPagesActions.cs;Core/Models/Team.cs;Core/Models/Member.cs","Roster/edit/import/state business migrated; exact original UI and every import/export edge case not equivalent.")
        if name.startswith("ScorePage"):return partial("score control","UI/MatchDataPages.cs;UI/MatchDataPagesActions.cs;Core/Services/PortableMatchScoreService.cs","Score models and preset/settlement verified; every original UI command/visual comparison still needed.")
        if name.startswith("GameDataPage"):return partial("post-match data","UI/MatchDataPages.cs;UI/MatchDataPagesActions.cs;Ocr/GameDataTableOcrParser.cs","Player stats native, parser exists; real game data OCR capture/auto apply workflow parity needs verification.")
        if name.startswith("TalentPage"):return partial("talent/trait","UI/MatchDataPages.cs;Core/Models/Talent.cs;Core/Models/Trait.cs","Native data/selection UI; original all talent interaction exact parity not proven.")
        if name.startswith("SmartBpPage"):return partial("SmartBP UI","UI/SmartBpPage.cs;Ocr/SmartBpNativeService.cs;Ocr/BpStability.cs","Native selected capture/character/flicker stability; original phases, Paddle/CUDA configuration and every auto-recog detail not verified.")
        if name.startswith("FrontManage") or name.startswith("FrontedWindowManage"):
            return partial("front window/package manager","UI/FrontAndSettings.cs;UI/LegacyFrontedImport.cs;Frontend/FrontedPackage.cs","Basic window launch/import/current package and default; original custom window CRUD, installed package list and visibility grouping incomplete.")
        if name.startswith("SettingPageViewModel.Update"):return missing("updates","UI/FrontAndSettings.cs","Original release link only, no native check/download/verification.")
        if name.startswith("SettingPageViewModel.SmartBp"):return partial("SmartBP settings","UI/SmartBpPage.cs;UI/FrontAndSettings.cs","OCR capture mode, auto-recog; original Paddle runtime / model operations absent.")
        if name.startswith("SettingPageViewModel.Language"):return partial("locale","UI/AppLocale.cs;UI/FrontAndSettings.cs;Core/Services/PortableSharedDataService.cs","Actual three-language catalog verified; all UI text localization not exhaustive.")
        if name.startswith("SettingPage"):return partial("settings","UI/FrontAndSettings.cs;Core/Services/PortableSettingsHostService.cs","Language/appearance/BP options/path/log settings; original updates/association/startup/mirror/SmartBP options and persistence contracts incomplete.")
        if name.startswith("HomePage") or name.startswith("MainWindow"):
            return partial("host match workflow","UI/MainView.cs;Core/Services/PortableSharedDataService.cs;Core/Services/PortableMatchArchiveService.cs;UI/ClassicModePages.cs","Native shell/free and series flow/guidance/countdown/archive and classic panel; announcements, startup/update/activation and full visual parity unverified.")
        if "BehaviorEventDebugger" in name:return debug("behavior debugger","UI/FrontedBehaviorEditor.cs","Dedicated user-facing event debugger not ported; optional diagnostics gap.")
        if "Behavior" in name or "GraphEditor" in rel or "AnimationPart" in name or name.startswith("LoopPolicy") or name.startswith("TriggerDescriptor") or name.startswith("TriggerFilter"):
            return partial("behavior/graph editor","UI/FrontedBehaviorEditor.cs;Frontend/FrontedBehaviorDocument.cs;Frontend/FrontedBehaviorRuntime.cs","Basic selected graph/node/property JSON editing/undo/save; original full visual node graph creation/connections/clipboard/validation/test preview/loop and animation-part editors incomplete.")
        if "FontManager" in name or "ResourceBrowser" in name:
            return missing("resource/font management","Frontend/FrontedLayout.cs;UI/FrontedEditorPage.cs","Safe existing assets load; original dedicated font manager/resource browser dialog workflows absent.")
        if "BindingBrowser" in name:return partial("binding browser","UI/FrontedBindingsExtensions.cs;UI/FrontedEditorPage.cs","Static path resolver; dedicated typed binding browser UI not demonstrated.")
        if "FrontedLayoutPackageExport" in name:return partial("package export","Frontend/FrontedPackageExport.cs;UI/FrontedEditorPage.cs","New native v3 archive export, original export options/images/metadata UI partial.")
        if "FrontedDesigner" in name:return partial("designer","UI/FrontedEditorPage.cs;Frontend/FrontedDesignerDocument.cs","Basic live preview, drag/resize, editable JSON and undo/redo; all original selection/layers, snapping, property grid, canvas/options, templates/resources and zoom parity not established.")
    return missing("unclassified","","No evidenced current adapter; needs manual review.")
def symbols(p):
    t=p.read_text(encoding='utf-8-sig',errors='replace')
    matches=re.findall(r'^\s*(?:public|internal|protected)\s+(?:sealed\s+|static\s+|partial\s+|abstract\s+|async\s+|virtual\s+|override\s+)*(?:class|interface|record(?:\s+struct)?|enum|struct)\s+(\w+)',t,re.M)
    methods=re.findall(r'^\s*(?:public|internal)\s+(?:sealed\s+|static\s+|partial\s+|abstract\s+|async\s+|virtual\s+|override\s+)*[^\r\n;=]+?\s+(\w+)\s*\(',t,re.M)
    return ', '.join(dict.fromkeys(matches+methods))[:180]
rows=[]
for section,sub in parts.items():
    for path in sorted((root/sub).rglob('*.cs')):
        if {'obj','bin'}&set(path.parts):continue
        state,category,evidence,notes=classify(section,path)
        # Explicitly flag paths that are absent instead of treating filename guesses as proof.
        check=[]
        for item in evidence.split(';') if evidence else []:
            base=item.split(':',1)[0]
            check.append(item if (root/base).is_file() else "MISSING:"+item)
        rows.append([section,path.relative_to(root).as_posix(),symbols(path),state,category,';'.join(check),notes])
out=root/"design/core-migration-matrix.tsv"
with out.open('w',encoding='utf-8-sig',newline='') as f:
    w=csv.writer(f,delimiter='\t',lineterminator='\n');w.writerow(["Area","OriginalFile","OriginalSymbols","Status","Feature","CurrentPathEvidence","RemainingGap"]);w.writerows(rows)
print("total",len(rows))
print("sections",dict(collections.Counter(row[0] for row in rows)))
print("states",dict(collections.Counter(row[3] for row in rows)))
print("unclassified",[(r[1],r[4]) for r in rows if r[4] in ["unclassified service","unclassified"]])
print("missing evidence",[(r[1],r[5]) for r in rows if "MISSING:" in r[5]][:12])

