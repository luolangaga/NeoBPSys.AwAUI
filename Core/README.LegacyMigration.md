# Legacy v2 settings and frontend layout migration

The portable migration reproduces the upstream v2 config detection and package ID/hash conventions without modifying
the old application or automatically activating a package.

For settings only, call PortableLegacyV2MigrationService.MigrateAsync(configPath, selectedLayoutPaths, outputRoot).
For frontend conversion, construct PortableLegacyFrontedConverter with the application's real Resources/FrontedLayouts
directory and pass its ConvertAsync callback to MigrateAsync. Use the optional selectedResourcePaths named parameter to
explicitly include old image files. The caller must select source Config.json, the legacy *Config-*.json files, and
image resources. The destination must be separate from the source; the default is NeoBPSys.AwAUI AppData/Migrations.

Outputs:
- Config.json (v3 settings) and migration-state.json.
- legacy-input/Config.json, selected positions, and selected resources (original bytes).
- FrontedLayouts/manifest.json, FrontedLayouts/FrontedLayouts/*.json, resources/, conversion-diagnostics.json,
  and FrontedLayouts/converted.bpui when the frontend converter is supplied.
The BPUI archive is a native window-centric v3 package; apply/import it through the current editor rather than
overwriting existing user settings. Identical source hashes reuse an already verified migration.
Errors leave the selected source intact; staging files are removed. Only explicitly selected resources are copied.

## Legacy mapping coverage

LegacyBlueprintTable.json was generated from the 221 explicit upstream LegacyControlBlueprint declarations
(extract_legacy_blueprints.py). Actual upstream v3 window templates provide the native control fields and behavior
metadata. Original geometry defaults and name aliases are applied, followed by user legacy geometry, text style
overrides, window and canvas settings, custom background/ban-lock/picking-border images, and score-row half
aggregation. The eight supported windows are BP, CutScene, GameData, ScoreSur, ScoreHun, ScoreGlobal, BP overview,
and MapV2. ScoreGlobal MainTeam/Extra aliases are converted to Home/Overtime, individual cells retain relative positions.

Known differences are reported in conversion-diagnostics.json: original v3 intentionally removes MapBpV1;
folded lock/picking overlay geometry has no separate control in v3; unknown controls or missing/unselected
custom resource paths remain in the preserved legacy-input data and are not fabricated. The converter does not
read arbitrary legacy absolute resource paths, does not migrate external plugins or fonts automatically, and does
not claim pixel equality in those cases. FrontedConverted means a supported v3 package was generated, not that
every unrecognized field was rendered. Old archive extraction and applying the package through UI are separate.

Windows x64 Native AOT fixture: 38/38 tests passed. Synthetic original-shape eight-window fixtures verify the
actual geometry, template binding names, text styles, image SHA/bpui URI, score-cell aggregation, and ZIP entries.
The settings migration fixture verifies preservation, version conversion, repeat reuse, omission of unselected files,
refusal to write under the old source, and cleanup after a conversion error. No real user settings are read.
