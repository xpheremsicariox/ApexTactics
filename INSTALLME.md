# ApexTactics 2.81 (v2.8.1) — Easy Install

## Requirements

- GTA V, LSPDFR and RAGE Plugin Hook (compatible versions).
- **ApexCommon is required for all Apex plugins.** Latest version: **1.6.1**. Download separately from [ApexCommon Releases on GitHub](https://github.com/xpheremsicariox/ApexCommon/releases/latest) or [Pherem Sicario's public download page](https://www.patreon.com/cw/pherem). ApexTactics 2.81 is built against ApexCommon 1.6.1 (assembly identity 1.3.0.0).
- [RAGENativeUI 1.9.3](https://github.com/alexguirre/RAGENativeUI/releases/tag/1.9.3) — required for the in-game customization menu; optional for INI-only gameplay. Install separately beside GTA5.exe.

## Installation

1. Install the separate dependencies. Place ApexCommon.dll and RAGENativeUI.dll beside GTA5.exe (RAGENativeUI is needed for the menu).
2. Extract the ApexTactics ZIP. If updating, back up your old ApexTactics.ini.
3. Copy everything inside the supplied Grand Theft Auto V folder into your GTA V game directory.
4. Launch RAGE Plugin Hook and go on duty in LSPDFR. Do not manually load ApexTactics as a standalone RPH plugin.

```text
Grand Theft Auto V/
├── GTA5.exe
├── ApexCommon.dll             (separate)
├── RAGENativeUI.dll           (separate; menu)
└── Plugins/
    └── LSPDFR/
        ├── ApexTactics.dll
        ├── ApexTactics.ini
        └── ApexTactics/
            └── Assets/
                └── MenuBanner.png
```

## Customize

Press Left Ctrl + F10 on duty between pursuits. Browse settings, read their descriptions and defaults, select Save settings, then go off duty and back on duty to apply. Discard closes without saving. You can also edit Plugins/LSPDFR/ApexTactics.ini with the game closed. Keep the menu banner in its supplied folder.

## Uninstall

Remove ApexTactics.dll, ApexTactics.ini and the ApexTactics subfolder under Plugins/LSPDFR. Keep shared dependencies if other plugins need them.

**Apex Development · Pherem Sicario**
