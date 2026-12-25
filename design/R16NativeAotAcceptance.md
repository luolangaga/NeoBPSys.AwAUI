# R16 Native AOT acceptance / 2026-12-26

Frozen source commit `5092da35a37ffa7fa97dde0a462e7492230af0af`. The exact source archive and external inputs are in `D:\NeoBPSysMigrationScratch\r16-frozen`. Release candidate (not installed/pushed):

`D:\NeoBPSys.AwAUI-Releases\aot-review-20261226-r16\NeoBPSys.AwAUI.exe`

- EXE size 32,982,016 bytes; SHA256 `0BA68D796AC6D7322A5A6F15659BD1500B4219A7ABA47A9B63C5A1ACA3C972E4`.
- The actual Windows x64 Native AOT publish used AwAUI 0.3.6 and the independently built `Luolan.AwA.FluentUI.0.1.0-preview.4-local.20261225` package. 0 IL diagnostics; three existing regular compiler warnings CS0618/CS0618/CS0067. No WPF shell or dynamic WPF plugin host.
- Exact per-file SHA parity against r15 of all 542 Assets/Resources/Locales/OcrRuntime/WebRenderer/Tools/Brand/Licenses; 0 missing, 0 changed. Viewer3D adds 56 files (14,213,689 bytes). This is not missing old assets to reduce size.

Exact release regression (same SHA before/after, isolated synthetic profiles):

| Suite | Passed | Evidence |
|---|---:|---|
| ProductTour geometry/signal, Classic startup policy, match data core | 40/40 | `R16Final/selftest-out.txt` |
| Native role combo pointer, overflow wheel, pinyin filter, selected real role commit, dark/light and Escape | 16/16 | `R16Final/role`, actual 192-DPI surfaces |
| Five static extensions lazy startup, lifecycle, actual native stopwatch/window, WebRenderer, real 3D HTTP, port release, generated JSON settings | 20/20 | `R16Final/extensions/proof.txt` |
| Real team/player text, domain replacement, dialog save/confirm/reopen, game data | 33/33 | `R16Final/matchinput/proof.txt` |
| Native continuous legacy migration fast, cancel/retry, decline, keyboard | 48/48 | `R16Final/migration/{fast,cancel,decline,keyboard}` |

The migration proof verifies same Modal/Logo Element identities and 650x516.5 DIP settling, visible true working stages 2093 ms / 2078 ms (cancel+retry 8890 ms), no source changes, keyboard guard during copy, and checked welcome. No user legacy content read. Actual user migration marker reset remains deferred while the product is running.

New modules included in r16, independently tested before frozen build:

- Actual WPF ProductTour metadata 52 packages/96 items, 29 first-run items, 17 sequences; 12/12 metadata, 3000/3000 original layout comparisons, original Alice image hashes, first launch 8/8, actual ordinary/sandbox flows 27/27 plus true Welcome -> dialogue -> first spotlight 2/2. The independent test coverage does not prove all 96 item interactions. Original editor and region targets now wired; individual 96-step test matrix is ongoing.
- 3DViewerIDV authorized owner extension: actual original pinned Web assets and GLB, C# AOT static service, independent Native AOT 32/32, actual Edge WebGL2 scene/43 modules/0 JS or network failures, old host not loaded; existing real OBS and model CDN not touched. Live pipeline from current match (not tutorial). Original old plugin profile migration added separately after r16 freeze.
- Native SmartBP independent region editor: 52/52 actual AOT proof, real original example (SHA256 37E5BDC64D5446C7700F7366F334A6D1838F0C703A5C5110DD5AF03BF8F13F1A), actual OCR result with Tesseract, owned window/8 grips/transactional Save/Cancel and tutorial isolation. 192-DPI original vs candidate preview area RGB MAE .948/255; whole window 7.58/255, residual not pixel-perfect.
- Native staged behavior animation editor: independent 15/15 actual HWND proof; original single/Loop Start+Loop+Stop/Transition Exit+Enter, preview/property/node CRUD/undo/redo/reload. Runtime expanded number/math/easing after freeze (not part of r16); native visual property gaps remain under implementation.

Remaining: full 96-item original ProductTour native interaction and pixel A/B, full original animation property/event debugger coverage; Paddle/CUDA component/model/device management (local Intel Arc B390, no NVIDIA CUDA driver); expert safe release installer/update identity and trust; hardware/OBS and exact per-pixel animation parity. This baseline is for user trial and evidence, not an assertion of complete one-to-one port.