Nimm Bitte Platz: Hydrophone Fix -- 1.4.3-test
Author: Landomatic | Build: 20261206.1 | Target: UBOAT 2026.1

Corrects exterior surface wash that can persist in the submerged hydrophone
view after returning from another camera view. The existing station, audio
ownership and submerged guards remain in place. Only the audio listener's
inside-boat flag is written; the game calculates normal depth-dependent sound.

This test update adds automatic handoff to Uboats: Coop Multiplayer 2.0 and a
one-time native main-menu notice. It preserves the standalone audio correction
and existing settings when Multiplayer is absent.

Multiplayer 2.0
---------------
Leave NBP enabled in the launcher if you also use it without MP. When MP 2.0 is
loaded, NBP skips its own correction patches for that launch and lets MP's
embedded fix take over. The main-menu notice explains this. NBP does not edit
modlist.txt, its launcher selection, or either mod's saved preferences.

MP 2.0 normally prefers a separately enabled NBP copy. The handoff resolves that
OWN COPY state so both copies do not switch themselves off. It starts only MP's
embedded hydrophone loader if MP's preference requests it, and keeps MP's own
Settings > Mods toggle editable. That setting requires a restart. If MP's fix
is off, standalone NBP remains inactive too. Reconnecting or resetting NBP's
settings cannot undo the handoff during this game process.

Disable MP and fully restart UBOAT to resume standalone NBP automatically,
using its existing correction preference. MP versions before 2.0 do not trigger
this version-gated handoff. A subscription alone does not count as a loaded mod.

GHG 360 (DECAFBAD) is a separate companion for full rotation and brush-noise
removal. NBP's wash correction has no code dependency on it. The supplied MP
2.0 package includes NBP's wash correction, not GHG 360; retain that separate
mod if you want its features. This update does not bundle or modify GHG 360.
https://steamcommunity.com/sharedfiles/filedetails/?id=3279193533

Install or update
-----------------
Fully exit UBOAT and back up your existing mod folder outside active mod paths.
Replace the entire local folder with this ZIP's nimm-bitte-platz-hydrophone-fix
folder under:
%USERPROFILE%\AppData\LocalLow\Deep Water Studio\UBOAT\Mods

Enable one copy in the launcher and grant Reflection and IO permissions. Disable
the Workshop copy while testing the local copy. The existing Workshop identity
3810668782 is retained. The mod adds no saved-game data.

Dusty's menu (optional)
----------------------
Open Dusty's settings panel, select Other Mods, then Nimm Bitte Platz.
  Hydrophone correction: on/off; turning it off releases an owned audio override.
  Logging level: Info (normal), Debug, or Trace.
  Trace interval (seconds): 0.25-60; default 2.
  Reset to defaults: correction on, Info, 2 seconds.

The launcher controls whether the mod loads. If it is disabled there, Dusty
cannot load or activate it. When loaded, the correction toggle defaults to On
and its saved preference is respected. While yielding to MP, the correction
row displays Off and explains the handoff; it cannot reactivate standalone NBP.

Changes apply live and save when changed. The correction toggle is the setting
row; Dusty's provider heading may say "always on" because the settings provider
itself stays loaded. Dusty is optional: the same settings work through the config.

Existing DIAG settings
----------------------
Your NimmBittePlatzDiagnostics.txt remains in the normal UBOAT AppData folder.
Existing settings are preserved, including an explicit Debug or Trace choice.
Info is the default for a fresh config, not a forced reset of an old one. For
normal play, choose Info or Reset to defaults in Dusty's menu.

Without Dusty, edit the config and restart UBOAT. There is no config-file polling.
If Dusty already has stored values for this mod, opening its panel applies those
values; use the menu to change them. See Docs/DIAGNOSTICS.md for full details.

Versioning and verification
--------------------------
This is 1.4.3-test, build 20261206.1. Look for the matching START marker and
then READY for standalone operation, or AUTO-DISABLED and HANDOFF with MP.
The main-menu message also logs NOTICE. START alone does not prove successful
installation. This package remains a test build pending in-game confirmation.

The original repair was reported clean on VIIB with starter GHG. This package
still needs compilation by UBOAT and in-game menu/audio confirmation before
Workshop upload. Other hulls and equipment have not been comprehensively validated. MP handoff,
menu rendering and actual audio still require an in-game check. See Validation.json and Docs/PUBLISHING.md.
HISTORY/README-1.3.1-beta.txt preserves the earlier testing notes.

Credits and source
------------------
Nimm Bitte Platz: Hydrophone Fix by Landomatic.
Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3810668782
Author: https://steamcommunity.com/id/landomatic/myworkshopfiles/
Source: https://github.com/Landomatic/UboatMods/tree/main/mods/nimm-bitte-platz
History: https://github.com/Landomatic/UboatMods/tree/main/history/nimm-bitte-platz
The existing LICENSE is preserved: CC BY-NC 4.0 and its visible-credit notice.
License: https://creativecommons.org/licenses/by-nc/4.0/
Dusty's Community Patch provides the optional external-mod settings menu.
Dusty's code and game assemblies are not included in this package.
