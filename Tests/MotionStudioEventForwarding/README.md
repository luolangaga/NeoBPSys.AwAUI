# Behavior event forwarding regression

This fixture links the production `UI/MotionStudioEvents.cs`, the migrated Core services and the actual FrontedBehaviorRuntime. It uses a synthetic match and original read-only resources. It is not a GUI or WebSocket/OBS end-to-end test; the Web transport is a capture sink recording the dispatch contract and call count. It does not load any third-party plugins or user data.

From the repository root:

```powershell
$out = Join-Path $env:TEMP ('NeoBPSys-MotionEvents-' + [guid]::NewGuid().ToString('N'))
dotnet run --project Tests/MotionStudioEventForwarding/MotionStudioEventForwarding.csproj -c Release -- reference/neo-bpsys-wpf/Resources reference/neo-bpsys-wpf/GameRule.json $out
```

Expected: 31 PASS lines, including real BP ban/selection, separate guidance stop/cancel, BO3 and map paths, enabled/disabled/loop subscription indexing, safe typed game payload, countdown suppression when there are no corresponding live subscriptions. Pick/Swap are deliberately not duplicated; the authoritative transition-queue fixture covers those.
