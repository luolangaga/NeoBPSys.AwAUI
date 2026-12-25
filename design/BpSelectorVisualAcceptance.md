# Character BP visual and native acceptance (r11)
Upstream WPF 27d200c337f938e8930b343eb35ee2c12aa6bc7f. Scope: CharacterSelector, PickPage and BanHun/BanSur only. Uses original sorted dictionaries and active current/global slot constraints: 2/4 current hunter/survivor selectors, not unused storage slots. Original numbered survivor role swaps, read-only names, ToggleSwitch, 40 DIP dropdown portraits, 100 DIP confirmed previews, Space search and Enter/Tab confirm. No new background timer; arrays cached by live catalog instance, drafts scoped to current game and global team.

Original Pick screenshot in prior capture was stale Ban render. Actual reference recaptured in isolated WPF profile with 2400ms navigation wait, same native 192 DPI and 1010×800 DIP / 2020×1600: design/WpfReferenceCapture/bp-stable-profile/capture/Backend-{PickPage,BanHunPage,BanSurPage}.png. Compare RGB max-channel abs difference >8 and mean absolute channel error on ROI x400..1990,y530..1600:
| Page | r10 difference | r11 difference | MAE before→after |
|---|---:|---:|---:|
| Pick | 30.263% | 3.827% | 8.221→3.812 |
| BanHun | 32.187% | 2.312% | 6.861→2.417 |
| BanSur | 22.895% | 2.912% | 6.398→3.035 |
Evidence under artifacts/NativeKeyboardProbe: r10-{pick,banhun,bansur}.png, bp-r11b-{pick,banhun,bansur}.png. Near match, not pixel-perfect; title/nav/scrollbar and native glyph differences outside change.

Native directed messages to own capture-test HWND, synthetic blank game with real original catalog:
- Mouse Patient (病患), confirm color portrait, direct slot-2 swap, reselect toggle: bp-r11-click-{confirm,swap-to2,reselect}.png.
- WM_CHAR binghuan then Space → 病患, Enter confirm: bp-r11-keyboard-{typed,resolved,enter}.png.
- Draft survives switch Pick→BanHun→Pick; actual Tab commit and direct swap on isolated Native AOT executable: bp-r11-native-retained-draft.png, bp-r11-native-keyboard-tab.png, bp-r11-native-tab-swapped.png.
- Hunter ban 26号守卫 grayscale; second dropdown excludes the already-banned character: bp-r11-banhun-{confirm,duplicate-filter}.png.

Managed compile succeeded. Independently published full Native AOT SHA256 782AD2424B7F247E52F40B03B1FE6B4A324D89046DF83716ECECBAA93C208AB7; 0 IL warnings (three existing ordinary Core C# warnings at clean publish). Existing full Core Native AOT suite 47/47, including select/empty/swap, historical sides, real members and deferred global bans. No production event data accessed. Physical FPS and all DPIs not tested.
