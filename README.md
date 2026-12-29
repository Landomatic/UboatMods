# UboatMods

Source, version history, and test records for Landomatic's UBOAT mods.

## Torpedo Room

[Initial 0.1.18 Beta release](https://github.com/Landomatic/UboatMods/releases/tag/torpedo-room-v0.1.18-beta) · [Source and instructions](mods/torpedo-room) · [Install ZIP](packages/torpedo-room/0.1.18-beta/TorpedoRoom_v0.1.18-test.zip)

Latest source/package archive: [0.1.22 Beta test player ZIP](packages/torpedo-room/0.1.22-beta/TorpedoRoom_v0.1.22-beta.zip). Full supplied-reference compilation and 217 targeted offline checks passed. Fixes T5 viewing-fire recovery after draining a checked non-T5; live .22 firing/rendering and optional MP-only Feuer validation remain pending. Other prior suites were not re-run. All multiplayer peers need the same TRC9 build. The initial .18 release is retained separately.

## Nimm Bitte Platz: Hydrophone Fix

Latest stable release: [1.5 source and instructions](mods/nimm-bitte-platz) · [Install ZIP](packages/nimm-bitte-platz/1.5/NimmBittePlatz_v1.5.zip) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3810668782)

Clears lingering exterior wash when returning to the submerged hydrophone. When Uboats: Coop Multiplayer 2.0 is running, the standalone copy yields for that launch and explains the handoff at the main menu. The launcher selection stays saved.

## World War Radio - Speaker Fix

[0.1.2 source and instructions](mods/world-war-radio-speaker-fix) · [Install ZIP](packages/world-war-radio-speaker-fix/0.1.2/WorldWarRadio-SpeakerFix-0.1.2.zip) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3836632681)

Fixes static that persists after a save load or boat change. Enable it after MaGlas's [World War Radio](https://steamcommunity.com/sharedfiles/filedetails/?id=3342143865) in an existing WWR career. Version 0.1.2 removes two per-frame checks. Tested offline across Type IX and IID hulls. Multiplayer verification is pending.

### Earlier World War Radio Load Fix

[0.1.0 source and instructions](mods/world-war-radio-load-fix) · [Install ZIP](packages/world-war-radio-load-fix/0.1.0/LandomaticWorldWarRadioLoadFix-0.1.0.zip)

Local companion to MaGlas's [World War Radio](https://steamcommunity.com/sharedfiles/filedetails/?id=3342143865). Fixes persistent radio static after save loads and hull changes. Tested in UBOAT 2026.1 solo across Type IXA, IID and VIIB. Multiplayer remains unverified.

## Repository layout

- `mods/<mod-slug>/`: reviewed source, manifests, distributable defaults, documentation, and existing notices.
- `history/<mod-slug>/<version>/update.json`: changes, validation results, known issues, and file hashes.
- `packages/<mod-slug>/<version>/`: mod packages explicitly selected for archiving.

- `contributions/`: compatibility work and source contributions to upstream mods, with their original credits.

Original delivered package hashes are recorded in history; original ZIP files are not included in this initial source archive.

## Update history

Archive requested updates on `updates/<mod-slug>/<version>` branches unless a later repository workflow specifies otherwise. Repository setup uses `updates/repository/setup`.

Merge accepted changes into `main` to keep the collected mods together. A fix involving several mods can share a descriptive working branch. Use folders to separate mods within the repository.

Record compilation, offline checks, and in-game testing separately. Mark experimental builds clearly and retain unresolved issues in their validation records. Preserve Workshop identity fields such as `steamFileId` when updating an existing mod.

## Credits and licenses

Preserve each mod's existing author, copyright, license, and contributor notices. Landomatic remains the established author/publisher of his own mods. Nose Down Depth Companion is a companion to Kugler's Nose Down; retain Kugler's upstream credit with the related project.

Licensing is handled per mod. This setup adds no repository-wide software license.

## Archive scope

Keep game assemblies, downloaded reference repositories, credentials, browser traces, raw logs, saves, and personal test configurations outside the archive. Include reviewed diagnostic data only when expressly requested.

## Initial archived snapshots

These are recovered source snapshots, including experimental and diagnostic builds. Test status and remaining issues are recorded per project.

| Project | Snapshot | Role |
| --- | --- | --- |
| [Nose Down Depth Companion](mods/nose-down-depth-companion) | `1.0.23` | Landomatic mod; casing-isolation diagnostic, gameplay not yet run |
| [Nimm Bitte Platz: Hydrophone Fix](mods/nimm-bitte-platz) | `1.3.2-beta-DIAG1` | Landomatic mod |
| [Happy Torpedo Time!](mods/happy-torpedo-time) | `1.1.1-DIAG1` | Landomatic integration |
| [UZO Null Data Guard](mods/uzo-null-data-guard) | `0.2.0-test` | Landomatic mod |
| [Engine Transition Glide](mods/engine-transition-glide) | `0.2.0-draft` | Landomatic mod |
| [Landomatic Patch Profiler](mods/landomatic-patch-profiler) | `1.0.0` | Landomatic diagnostic tool |
| [World War Radio integrated fixes](contributions/world-war-radio/integrated-1.0.34/) | `1.0.34` | Code-only contribution to MaGlas's mod. Multiplayer testing pending. |
| [Wolfpack Atlantik patrol-overlay contribution](contributions/wolfpack-atlantik/universal-patrol-overlay-guard) | `universal-patrol-overlay-guard-candidate` | Contribution to Pingu's upstream mod |
| [Type IXC40 280m - UBE Compatibility](contributions/type-ixc40-280m-ube-compatibility) | `1.0` | Compatibility contribution |

Hydrophone Surface Noise Fix is the earlier name of Nimm Bitte Platz. The original stock Nose Down, Proper Ballast, Seakeeping, Dusty's bundle, UBE, and other downloaded reference mods are not bundled here.



