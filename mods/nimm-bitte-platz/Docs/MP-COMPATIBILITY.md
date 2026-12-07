# Multiplayer handoff

Policy: standby for the entire game process, not a persisted launcher change.
MP 2.0's own hydrophone setting remains authoritative, including when off.
The main-menu notice appears once per launch after the Multiplayer menu is ready, and waits for other native dialogs. If the menu layout is unknown, the notice is skipped and the handoff remains active.
NBP's user preference is retained for the next launch without MP.

Detection reads enabled ModManager.LoadedMods entries, then verifies the exact
MpBuild/MpSession types and version within that mod's own assembly. It never
scans arbitrary mod titles or assumes a Workshop subscription means active.
AssemblyLoaded invalidates the cache; normal station frames do not scan mods.

The supplied MP 2.0.0 / protocol 74 source confirms its embedded 1.3.1-beta NBP,
MpNativeMods native flags, MpConfig.NativeHydrophoneFix and the native loader.
MP's original separate-copy detection otherwise leaves both implementations off
when standalone yields. The independently authored reflection adapter resolves
only this hydrophone handoff after native startup, without rerunning other
native mods. It changes process-local MP flags, not its saved setting.
A distinct standalone Harmony owner protects MP's legacy patch owner.
No MP source or assets are redistributed in this package.

If a later MP build changes the handoff contract, NBP stays inactive, logs the
error. If the bundled fix fails to start, disable the standalone copy in the launcher and restart so Multiplayer can manage the fix normally.

Dependencies: MP's supplied package does not bundle DECAFBAD's GHG 360. NBP's
wash correction has no code dependency on it; keep the companion separately
for full rotation and brush-noise changes.

NBP source and existing license:
https://github.com/Landomatic/UboatMods/tree/main/mods/nimm-bitte-platz
https://github.com/Landomatic/UboatMods/blob/main/mods/nimm-bitte-platz/LICENSE
MP: https://steamcommunity.com/sharedfiles/filedetails/?id=3815285055
GHG 360: https://steamcommunity.com/sharedfiles/filedetails/?id=3279193533
