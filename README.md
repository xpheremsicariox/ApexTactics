<p align="center">
  <img src="assets/MenuBanner.png" alt="ApexTactics by PheremSicario" width="100%">
</p>

# ApexTactics 2.81 (v2.8.1)

**Intelligent pursuit support. Coordinated police response. Tactical realism.**

Created by Pherem Sicario · Apex Development · GTA V / LSPDFR

ApexTactics improves pursuit coordination, police AI, Smart PIT support, felony takedowns, backup staging, air support, vehicle behavior, siren exit-cutoff control and performance safeguards.

## New in 2.81

- Duty-wide exit siren cutoff (`[SirenControl]`): silences audible player sirens when exiting your cruiser on patrol, traffic stops or pursuits while keeping Code 3 lighting active and protecting already-silent Code 2 vehicles.
- Optional ELS Legacy (`ELS.asi`) VCF bridge via ApexCommon and Policing Redefined partner protection so occupied partner cruisers keep their sirens untouched.
- Expanded the red-and-black in-game customization menu to **81 settings** with defaults, descriptions, ranges and units where applicable (including the 4 new `[SirenControl]` toggles).
- Streamlined provider support around Policing Redefined, BlueLine Realism and core LSPDFR (removed Ultimate Backup integration).
- Save settings to the existing INI; go off duty and back on duty to apply.

## Requirements

- GTA V, LSPDFR and RAGE Plugin Hook (compatible versions).
- **ApexCommon is required for all Apex plugins.** Latest version: **1.6.1**. Download separately from [ApexCommon Releases on GitHub](https://github.com/xpheremsicariox/ApexCommon/releases/latest) or [Pherem Sicario's public download page](https://www.patreon.com/cw/pherem). ApexTactics 2.81 is built against ApexCommon 1.6.1 (assembly identity `1.3.0.0`).
- [RAGENativeUI 1.9.3](https://github.com/alexguirre/RAGENativeUI/releases/tag/1.9.3) — required for the in-game customization menu; optional for INI-only gameplay. Install separately beside `GTA5.exe`.

## Easy install

Extract the ZIP and copy the contents of its `Grand Theft Auto V` folder into your game folder. Launch RAGE Plugin Hook and go on duty in LSPDFR.

**Left Ctrl + F10** opens the settings menu on duty between pursuits. **Ctrl + O** requests or cancels Smart PIT clearance; **Ctrl + P** requests or cancels AI PIT assistance after clearance. Controls are configurable in the INI.

See `INSTALLME.md` for exact paths and `LICENSE.txt` for usage terms.

ApexCommon and RAGENativeUI are not bundled. Windows compilation and INI checks are automated; live in-game verification with ELS Legacy VCF packs and Policing Redefined partners is recommended.

## Building

LSPDFR, RagePluginHook, and RAGENativeUI are compile-time only and are not stored in `libs/` or shipped. RagePluginHook 1.124.0 and RAGENativeUI 1.9.3 restore from NuGet; LSPDFR signatures come from the clean-room source reference in `references/LspdfrReference`. The only DLL in `libs/` is ApexCommon, used as the compile reference for Mike's shared library.

```bash
dotnet restore ApexTactics.csproj
dotnet build ApexTactics.csproj -c Release --no-restore
```

## License

Copyright (c) 2026 PHEREM SICARIO

ApexTactics is free software licensed under the GNU General Public License v3.0. You may fork, modify, share, and sell your version, but distributed versions must remain GPL-3.0, keep the copyright and license notices, mark changes, and provide the corresponding source. See `LICENSE.txt`.
