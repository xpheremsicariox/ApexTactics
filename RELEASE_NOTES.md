# ApexTactics 2.81 (v2.8.1)

Duty-wide player exit siren cutoff, optional ELS Legacy (`ELS.asi`) VCF support, Policing Redefined partner protection, and streamlined provider compatibility. Includes the red-and-black RAGENativeUI customization menu (`Left Ctrl + F10` between pursuits) expanded to 81 settings with descriptions, defaults, ranges, and increments.

## What's New in 2.81

- **Duty-Wide Exit Siren Cutoff (`[SirenControl]`)** — Silences audible player sirens when stepping out of your cruiser on patrol, traffic stops, or pursuits while keeping Code 3 emergency lighting active and leaving already-silent Code 2 vehicles untouched.
- **Optional ELS Legacy (`ELS.asi`) Bridge** — Detects VCF-configured ELS models and `ELS.ini` keybinds through `ApexCommon` to silence audible ELS cruisers on exit without requiring extra dependencies or skipping non-ELS/DLS vehicles.
- **Policing Redefined Partner Protection** — Leaves sirens active when an AI driver or Policing Redefined partner remains inside the cruiser, with an optional `RestoreSirenOnReentry` toggle for non-ELS cruisers.
- **Streamlined Provider Support** — Removed legacy Ultimate Backup probes and enum entries in favor of Policing Redefined, BlueLine Realism, and core LSPDFR.

## Requirements

- GTA V, LSPDFR and RAGE Plugin Hook (compatible versions).
- **ApexCommon is required for all Apex plugins.** Latest version: **1.6.1** (assembly identity `1.3.0.0`). Download separately from [ApexCommon Releases on GitHub](https://github.com/xpheremsicariox/ApexCommon/releases/latest) or [Pherem Sicario's public download page](https://www.patreon.com/cw/pherem) and place `ApexCommon.dll` beside `GTA5.exe`.
- [RAGENativeUI 1.9.3](https://github.com/alexguirre/RAGENativeUI/releases/tag/1.9.3) — required for the in-game customization menu; optional for INI-only gameplay. Install separately beside `GTA5.exe`.

## Install

Extract the ZIP and copy the contents of `Grand Theft Auto V` into your game folder. `README.md`, `INSTALLME.md`, and `LICENSE.txt` are included. Shared dependencies (`ApexCommon.dll` and `RAGENativeUI.dll`) are installed separately in the GTA V root folder.

Windows build and INI validation checks are automated. Live in-game verification with ELS Legacy VCF packs and Policing Redefined partners is recommended after updating.

**Apex Development · Pherem Sicario**
