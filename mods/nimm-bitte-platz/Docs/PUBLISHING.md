# Verifying 1.5

Use the existing Workshop item **3810668782** and preserve the author and license. For the archive, use the trimmed 1.5 ZIP and updated artwork.

1. Fully quit UBOAT. Replace the local mod folder with this package and enable
   only one NBP copy. Allow Reflection and IO as before.
2. Enable MP 2.0 and NBP. Start the game. Expect one native main-menu notice;
   logs should show NBP 1.5 build 20261206.5, AUTO-DISABLED and HANDOFF.
   Check for compiler or installation errors. The launcher selections stay on.
3. In MP Settings > Mods, NBP should show MP's on/off setting, not OWN COPY.
   With the MP fix on, enter the submerged hydrophone and return from map,
   section, orbit and officer selection. Check the audio on host and joiner.
4. Repeat with the NBP/MP launcher order reversed. Both orders must leave the
   embedded fix available. Reopen the main menu: the notice must not repeat.
5. Turn the MP hydrophone fix off, restart and repeat. The notice should point to Multiplayer’s built-in toggle. Standalone NBP must remain inactive. Re-enable MP's setting
   and restart to restore its built-in fix.
6. Fully quit, disable MP only, and restart with NBP still selected. Expect
   READY and no MP notice. Confirm standalone correction works, its previous
   preference is retained, and Dusty's controls still apply normally.
7. Check a genuine older MP build if available: versions before 2.0 should not
   trigger this handoff. Do not simulate this by changing a version constant.

GHG 360 is independent: keep that companion installed for its rotation and
brush-noise changes. NBP's wash repair does not require its code. The supplied
MP 2.0 source includes the wash repair but not GHG 360.

Validation.json distinguishes offline checks from game testing. Keep logs for
both launcher orders and record actual game/MP versions and hydrophone equipment.
