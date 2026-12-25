# SmartBP native integration proof

Run on Windows x64, .NET 10 NativeAOT prerequisites, after staging the pinned OCR runtime:

```powershell
dotnet publish Tests/SmartBpNativeIntegration/SmartBpNativeIntegration.csproj -c Release -r win-x64 -o artifacts/SmartBpNativeIntegration
& .\artifacts\SmartBpNativeIntegration\SmartBpNativeIntegration.exe .\Ocr\Fixtures .\reference\neo-bpsys-wpf\Resources
```

Only uses synthetic local image fixture files and a new in-memory match service. No desktop/game/OBS capture, production data, or persisted match modification. The real native Tesseract recognition feeds the actual three-frame tracker, exact canonical character selection service, and reconciliation projection; native Core event counts prove no duplicate writes. The preserved legacy empty Character placeholder and globally sized ban list are explicitly covered. Prior verification: 30/30 pass, separate OCR suite 79/79, Rapid CPU 78/78. User-selected provider still defaults to Tesseract and auto-apply requires the unchanged .90 confidence threshold. No claim of gameplay recognition parity or original Paddle/CUDA engine equivalence.