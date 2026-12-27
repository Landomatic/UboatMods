# World War Radio 1.0.30 | Private test

Workshop update for private item 3842066441
Merge the contents of the Workshop ZIP into the existing WorldWarRadioPrivateTest mod folder. Replace matching files. The ZIP updates the 1.0.10 baseline and includes the private manifest. Upload from the complete mod folder after verifying the private item ID and visibility. Keep backup ZIPs outside the upload folder. Do not upload this small ZIP as a complete mod.

MaGlas source overlay
Merge Source and the two attribution files into a development copy of World War Radio. Back up any unpublished source edits first. Keep the destination manifest and its Workshop identity. Set version to 1.0.30 for this test and include both "Reflection" and "IO" in permissions. IO supports the ModData/WorldWarRadio configuration. A private 1.0.10 folder can use the Workshop package instead. UBOAT compiles the sources. No DLL belongs in Source.

Both packages leave the existing preview, audio, bundles and spreadsheets in place. Cape Town, spreadsheet corrections and the proposed 1.0.31 saved playlist repair are excluded pending review. No new campaign migration is included. Enable only one WWR build and disable duplicate standalone speaker, first-track and ERM-A fixes.

Release notes
* Rebind speakers on boat and save changes, prevent lingering static and suppress the gramophone scratch at radio stop.
* Restrict random starts to initial tuning and restore eligible music after diving or alarm. Manual stop and silent running cancel automatic resume.
* Rebuild upcoming radio events on save load, preserve gaps in optional ERM-A broadcasts and smooth signal noise.
* Adjust radio volume and detector audio. Choose game default, text only, reduced music for every chirp or one chirp per contact.
* Show detector bearings on hover, including active radar sectors hidden by visual acquisition. Hidden sectors provide no ship counts or identities.

Validation and remaining tests
85 automated checks passed. Solo testing included convoy loss and non-radar aircraft. Confirm a radar-equipped aircraft separately. Multiplayer is unverified. Coop 2.0.1 expects a removed mixer field for its fallback. Compare host and joiner station control, dive recovery, alarm, silent running, detector modes and a second save load before claiming compatibility.
