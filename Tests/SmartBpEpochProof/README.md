# SmartBP automatic mode epoch proof

The program source-links the exact production OCR .cs files and embedded assets; it uses an already-deployed native CPU Tesseract runtime and generated synthetic screenshots. No desktop capture, no real match, and no user data.

```powershell
$frames = Join-Path $PWD 'artifacts/SmartBpPhaseFrames'
& ./Tests/SmartBpPhaseProof/Generate-SyntheticPhases.ps1 $frames
dotnet publish Tests/SmartBpEpochProof/SmartBpEpochProof.csproj -c Release -r win-x64 -o artifacts/SmartBpEpochProof
& ./artifacts/SmartBpEpochProof/SmartBpEpochProof.exe $frames '<existing published app>/OcrRuntime'
```

19/19 checks passed in actual Native AOT execution: true→false→true without intervening capture, stale in-flight epoch captures, three genuinely fresh observations, identity distribution reset, automatic history source sequence filtering with continuous same character, preserving old manual-review candidates and all bounded history, and independent manual ForceSync planning/projection. The separately staged native/managed UI harness in `Tests/SmartBpPhaseProof/UiHarness` also exercises actual owner-root input; it is not included in production compilation. No library, game, or OBS state is changed by the source-linked test.

Final merged-source evidence: 52/52 existing phase regression (managed harness with real native engine); 33/33 actual AwAUI owner-root UI checks, including stable ForceApply button pointer hit, confirmed native core mutation and stopped capture; the isolated UI harness uses --capture-test --page smartbp-phase-proof. Latest proof does not claim full application AOT or live game/OBS capture.
