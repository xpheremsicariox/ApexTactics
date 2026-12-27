# Testing record

For each version record Windows build link, dependency checks, expected DLLs, artifact verification and in-game test results separately. Use Pending, Passed, Failed or Not verified. A successful build does not establish in-game functionality.

Baseline testing status: not independently verified during documentation setup.

## Baseline — 2026-12-14 (local)

Expected DLL: ApexTactics.dll. Prior monitoring reported successful 2.7.1 build 49047950119; not freshly verified here. ApexCommon is a separate required runtime dependency. Verify PIT clearance, AI assistance and specialist behavior in game.

[PR history](https://github.com/xpheremsicariox/ApexTactics/pulls?q=is%3Apr+is%3Amerged)

## v2.8.0 menu smoke tests

- Confirm Windows build and archive contain the plugin and INI, no SDK or shared DLLs.
- With RAGENativeUI installed: go on duty, open using Ctrl+F10, navigate with keyboard/controller, close and reopen; ensure a held shortcut does not repeatedly toggle.
- Change a toggle and a numeric setting; save, verify only edited INI values change, then cycle duty and confirm they are loaded. Check invalid PIT min/max is rejected.
- Back out without saving, start a pursuit with menu open, go off duty, and unload; confirm menu closes and unsaved changes are discarded.
- Edit INI externally while menu is open: save should refuse rather than overwrite. With RAGENativeUI absent, confirm normal pursuit behavior still works.

- Verify custom header and red selection styling on root and all submenus, no duplicate title, good readability at 1080p and ultrawide. Repeatedly open/close and change duty sessions; ensure header stops rendering on close, pursuit start and unload. Temporarily rename PNG before loading plugin and confirm fallback header.
