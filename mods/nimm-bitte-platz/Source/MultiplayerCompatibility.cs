// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic. See LICENSE and README.txt.
// Source/history: https://github.com/Landomatic/UboatMods/tree/main/mods/nimm-bitte-platz
using System;
using System.Reflection;
using DWS.Common.InjectionFramework;
using UBOAT.Game.Core.Mods;
using UBOAT.Game.Core.Serialization;
using UBOAT.Game.UI;
using UnityEngine;

namespace UBOAT.Mods.HydrophoneSurfaceNoiseFix
{
    [NonSerializedInGameState]
    internal static class MultiplayerCompatibility
    {
        // The game injects these fields before IUserMod.OnLoaded. LoadedMods contains
        // enabled mods, unlike a broad AppDomain scan which can include disabled code.
        [Inject] private static IModManager modManager = null;
        [Inject] private static ConfirmationPopupUI noticePopup = null;
        private static ModManager subscribedManager;
        private static bool initialized;
        private static volatile bool needsCheck;
        private static bool yielding;
        private static bool noticeShown;
        private static bool noticeFailed;
        private static float nextMenuCheck;
        private static string version;

        internal static bool IsYielding { get { return yielding; } }
        internal static string Status
        {
            get { return yielding ? "Inactive this launch: Uboats: Coop Multiplayer " + version
                + " supplies the hydrophone fix. Disable MP and restart UBOAT to use standalone NBP."
                : "Standalone hydrophone correction"; }
        }

        internal static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            needsCheck = true;
            subscribedManager = modManager as ModManager;
            if (subscribedManager != null) subscribedManager.AssemblyLoaded += AssemblyLoaded;
        }

        private static void AssemblyLoaded(Mod mod)
        {
            // Loader callbacks only invalidate the cache. Do not touch Unity or Harmony
            // here: the next main-menu/station callback handles the change on its thread.
            needsCheck = true;
        }

        internal static void CheckForChanges()
        {
            if (!initialized || yielding || !needsCheck) return;
            needsCheck = false;
            try
            {
                Mod[] mods = modManager == null ? null : modManager.LoadedMods;
                if (mods == null)
                {
                    needsCheck = true;
                    return;
                }
                foreach (Mod mod in mods)
                {
                    if (mod == null || mod.Assembly == null) continue;
                    string detected;
                    if (!ProvidesIntegratedFix(mod.Assembly, out detected)) continue;
                    yielding = true;
                    version = detected;
                    HydrophoneSurfaceNoiseFixLoader.YieldToMultiplayer();
                    MultiplayerHandoff.Bind(mod.Assembly);
                    ModDiagnostics.Event("AUTO-DISABLED", "reason=multiplayer-integrated-hydrophone-fix"
                        + " multiplayerVersion=" + version + " modId=" + mod.Id
                        + " scope=this-launch launcherSelection=unchanged");
                    return;
                }
            }
            catch (Exception ex) { ModDiagnostics.Error("multiplayer-detection", ex); }
        }

        internal static bool ProvidesIntegratedFix(Assembly assembly, out string detectedVersion)
        {
            detectedVersion = null;
            if (assembly == null) return false;
            // Exact upstream types, scoped to an enabled mod's own assembly. A title,
            // filename, Workshop subscription or unrelated multiplayer mod is insufficient.
            Type build = assembly.GetType("PinguUboatMultiplayer.MpBuild", false);
            if (build == null || assembly.GetType("PinguUboatMultiplayer.MpSession", false) == null) return false;
            FieldInfo field = build.GetField("Version", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null || field.FieldType != typeof(string)) return false;
            string text = (string)(field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null));
            if (string.IsNullOrEmpty(text)) return false;
            string numeric = text.Trim();
            int suffix = numeric.IndexOfAny(new char[] { '-', '+', ' ' });
            if (suffix >= 0) numeric = numeric.Substring(0, suffix);
            Version parsed;
            if (!Version.TryParse(numeric, out parsed) || parsed.Major < 2) return false;
            detectedVersion = text;
            return true;
        }

        // A native main-menu hook: no scene searches, OnGUI overlay or world Update loop.
        internal static void MenuUpdated(UBOAT.Game.UI.MainMenu.MainMenu __instance)
        {
            if (__instance == null || !__instance.isActiveAndEnabled || Time.unscaledTime < nextMenuCheck) return;
            nextMenuCheck = Time.unscaledTime + 0.25f;
            CheckForChanges();
            if (yielding) MultiplayerHandoff.AtMainMenu();
            if (!yielding || noticeShown || noticeFailed || noticePopup == null || noticePopup.IsOpen) return;
            try
            {
                noticePopup.Open("Nimm Bitte Platz: Multiplayer detected",
                    "Uboats: Coop Multiplayer " + version + " already includes the hydrophone fix.\n\n"
                    + "Standalone Nimm Bitte Platz is inactive for this launch so the fixes do not overlap. "
                    + MultiplayerHandoff.Notice + "\n\n"
                    + "Your NBP launcher selection and preferences are unchanged. "
                    + "Disable Multiplayer and restart UBOAT to use NBP automatically again.", false);
                noticeShown = true;
                ModDiagnostics.Event("NOTICE", "multiplayer handoff shown at main menu");
            }
            catch (Exception ex)
            {
                noticeFailed = true;
                ModDiagnostics.Error("multiplayer-notice", ex);
            }
        }

        internal static void Shutdown()
        {
            if (subscribedManager != null) subscribedManager.AssemblyLoaded -= AssemblyLoaded;
            subscribedManager = null;
            initialized = false;
            needsCheck = false;
            // Keep the launch decision latched. A menu toggle, reconnect, or assembly
            // reload must never start standalone NBP over MP in the same game process.
        }
    }
}
