# Native SmartBP phase proof

Only synthetic, generated input and an in-memory match. No user game window, production data, stream, or OBS. From repository root (using Windows PowerShell/System.Drawing and Microsoft YaHei UI/Segoe UI installed):

```powershell
$frames = Join-Path $PWD 'artifacts/SmartBpPhaseFrames'
& ./Tests/SmartBpPhaseProof/Generate-SyntheticPhases.ps1 $frames
dotnet publish Tests/SmartBpPhaseProof/SmartBpPhaseProof.csproj -c Release -r win-x64 -o artifacts/SmartBpPhaseProof
& ./artifacts/SmartBpPhaseProof/SmartBpPhaseProof.exe $frames ./reference/neo-bpsys-wpf/Resources ./Ocr/Fixtures
```

Native Tesseract real OCR feeds production evidence parser, confidence >=0.9 canonical selection, commit policy, full distribution projection, and real Core service. Confident actual screenshots cover ordinal hunter ban slots, partial/full survivor picks, hunter pick, talent, unique player redistribution and explicit committed empty safety; weak labels are not applied. Non-BP map/side/rules/waiting/post-game screenshots do not silently mutate score, map, phase, sides, or BP. Five post-game names/25 numeric cells are recognized and explicitly assigned using the actual linked UI action helper. Original automatic map/side/score mutation is not claimed. Real gameplay visual template coverage and Paddle/CUDA parity remain unverified.

The `UiHarness/SmartBpPhaseProof.cs` is only for an isolated source copy of the actual AwAUI host. Copy it into that copy's `UI` tree; call `BeginSmartBpPhaseProof()` once from the existing owner mounted proof dispatch. Set `NEOBP_SMARTBP_PHASE_PROOF_ROOT` to a unique test output directory and `NEOBP_SMARTBP_PHASE_PROOF_FRAMES` to the generated frames; launch isolated host with `--capture-test`. Neither this UI harness nor its trigger ships in the main application's source glob. It uses only own-root pointer hits, actual enable-confirm and stop controls, real OCR feeding the actual host entrypoint through the owner dispatcher. Prior independent result: 52/52 NativeAOT phase checks, 22/22 real UI checks, existing Tesseract 79/79 and Rapid CPU 78/78. No real match OCR/FPS claim.
