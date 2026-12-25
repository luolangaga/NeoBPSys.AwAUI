# Migrated release updater
The upstream WPF release is not a valid install source for NeoBPSys.AwAUI.

No feed is configured by default. Until migrated release infrastructure exists the application reports unpublished.

An operator can explicitly configure the independent migration feed using UpdateFeed.json in the migration application data directory. Example schema (illustrative, not a real endpoint/pin):

```json
{
  "schemaVersion": 1,
  "product": "NeoBPSys.AwAUI",
  "currentVersion": "1.0.0",
  "manifestUrl": "https://updates.example.invalid/manifest.json",
  "packageVersion": "2.0.0",
  "packageSha256": "<independently verified 64 hexadecimal digits>"
}
```

The manifest identifies the same product and exact pinned newer version and may include
`package: { url, sha256, size }`. Its package URL must be HTTPS and same origin. The independent local pin is required; supplying only a hash in the downloaded manifest is not sufficient. The downloaded hash must match the pinned SHA-256 and exact declared size, at most 1 GiB. Network redirects are not followed. Incomplete bytes are retained on pause and may be resumed only with the exact expected range/total. A server responding 200 to a range request is safely restarted from zero. A final hash mismatch discards the partial.

Only the generated hash-based local filename under VerifiedUpdates is used. A verified package is deliberately named .verified-package, never extracted or executed. Closing the panel does not install anything. Pause and cancel are explicit; cancel removes incomplete data only. Existing verified files are rehashed before returning a path. Future production apply requires a signed native installer format, independent signer trust verification, user approval, and atomic version/rollback handling; this implementation is staging only. No original WPF packages, remote installer execution, or update feed is provisioned by migration.
