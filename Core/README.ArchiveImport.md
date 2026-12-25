# Archive import (Native AOT)

Original IArchiveService, ArchiveFormat, ArchiveProgress, SevenZipException, SevenZipProgressParser are retained.
SevenZipToolLocator uses original public upstream 7-Zip 26.02 x64 files, independently hashes the EXE and DLL
against reference/third_party/7zip/7zip.lock.json. Include 7z.exe, 7z.dll and License.txt in Tools/7Zip/ when publishing.
No external tool download or arbitrary executable selection is used.

Call SevenZipArchiveService.NormalizeToZipAsync(selectedArchivePath, freshZipPath, progress, cancellationToken)
to normalize an explicitly selected ZIP/7z (including .bpui extension) to a new ZIP. Pass the normalized ZIP
to FrontedPackage.Extract for manifest/schema/resource hash validation; do not skip this step. Archive-specific
validation does not by itself establish BPUI trust or compatibility. ExtractToDirectoryAsync provides the original
interface for other trusted import workflows. Both require unused destination names; overwrite is prohibited.

Archive source is copied once from locked read stream into a fresh isolated stage. ZIP entries are listed via
ZipArchive; 7z entries via official tool technical listing. Complete path/duplicate and file-vs-directory conflict,
link/device/ADS, size/count and encryption checks precede writing. 7z extraction streams a literal selected entry
to stdout and the managed FileMode.CreateNew destination, so the decompressor never writes untrusted entry names.
Every streamed entry must match listed size exactly and tool exit status must be zero. Partial staging is removed
on failure/cancellation. Limits: 4,096 entries, 64 MiB per entry, 512 MiB total and compressed source;
timeout 2 minutes per 7z process, 15 minutes per extraction. Solid 7z packages can be slower because each file is
read separately for isolation. The bundled progress parser remains available; byte aggregate progress is
reported by the staged extraction service. No archive content is launched.

Windows integration fixture includes actual upstream-converted eight-window BPUI + synthetic PNG, packed into 7z
and normalized back to ZIP. Also tests actual 7z traversal-name archive constructed by renaming inside the
synthetic archive, ZIP traversal/absolute/device/ADS/case duplicate/symlink/file-vs-directory/oversized entries,
source data fidelity, fresh-destination enforcement, cancellation and original progress parsing. No user files are used.
