# Legacy WPF data migration (Native AOT)

Upstream reference: PLFJY/neo-bpsys-wpf 27d200c337f938e8930b343eb35ee2c12aa6bc7f; GPL-3.0 adapter. The migration runs only after explicit consent; detection checks existence only, including while the original Config is locked. Source is never modified. Real user data was not used in the proof.

## Data scope and contracts

- Original roots are %APPDATA%/neo-bpsys-wpf and Documents/neo-bpsys-wpf. Their destinations are the independent new application's roots, not the original directories.
- Config.json v0/v2/v3 is converted into the host Settings.json via source-generated contracts, with original raw data retained. Old save-directory pointers are redirected to the new independent match output; destinations outside the known roots are not scanned implicitly.
- Game archives, team JSON and passive external data under the original Documents root retain their relative paths. Existing destination files are never overwritten: conflicts go under LegacyUserMigration/Conflicts and are included in the report.
- V3 installed fronted packages are validated (manifest, paths, SHA-256, real FrontedPackage callback), copied preserving relative paths and original package ID, then activated if the original selection is valid, has no unavailable plugin requirements, and the new app has no existing selection. Standalone v3 builtin layouts with bpui://local image/font URIs are rebased into their own package. V2 layout conversion uses the real portable original compatibility converter and bundled templates. Custom unsupported standalone layout data and opaque .bpui archives remain available for deliberate import; they are not falsely marked active. Declared nested image/font/media paths are retained and hash verified; this does not imply arbitrary media playback.
- Original PluginStatus built-in flags map to static extension settings. Supported stopwatch config is copied; incompatible old plugin configs are retained as originals, not initialized. Plugin binaries, logs and caches are not migrated. SmartBp profile can be verified with the host codec; detailed incompatible recognition settings are archived rather than blindly applied. The original tutorial completion schema is retained if compatible, with no fabricated skipped or completed tours.
- Every source path and destination is constrained to its root; reparse links and unsafe path segments are rejected. File count, single-file size and total-byte limits (20,000/1 GiB/8 GiB) bound transactions; JSON and journal bounds apply. Actual bytes/file progress is reported. Same-volume staging and a durable journal protect existing files if canceled or interrupted; only exact owned hashes are rolled back. The durable completion marker is authoritative, and surviving journal cleanup is idempotent. Empty parent directories can remain after rollback; no unrelated file is removed.

## Reproduce

From repository root, using .NET 10 Windows Native AOT compiler:
```powershell
dotnet publish Tests/LegacyUserMigrationProof/LegacyUserMigrationProof.csproj -c Release -o artifacts/LegacyUserMigrationAot
& artifacts/LegacyUserMigrationAot/LegacyUserMigrationProof.exe
```

The fixture creates unique synthetic profiles under its executable directory. It uses original checked-in layout fixtures, source-generated team/game contracts, real FrontedPackage + FrontedResourceResolver, a bundled upstream NotoSans-Bold.ttf, a synthetic transparent image and an opaque synthetic MP4 header. Actual native executable passed 31/31 checks (no IL2026/IL3050 diagnostics; pre-existing Core compiler warnings only). Tests cover no pre-consent data access, accept/refusal, source hash invariance, new settings, V2/V3 active layouts, real image/font/media relative hash resolution, existing-new conflict, cancellation and retry during copying/committing, interrupted journal recovery, authoritative completion marker, reparse links, overlapping roots, and unavailable plugin activation suppression. Media path/hash proof is not a decoder/playback test.
