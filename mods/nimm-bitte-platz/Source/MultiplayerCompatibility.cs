// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic. See LICENSE and README.txt.
// Source/history: https://github.com/Landomatic/UboatMods/tree/main/mods/nimm-bitte-platz
using System;
using System.Reflection;
using DWS.Common.InjectionFramework;
using HarmonyLib;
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
        private static FieldInfo multiplayerTabRow;
        private static FieldInfo confirmButton;
        private static RectTransform movedButton;
        private static object fittedLabel;
        private static PropertyInfo autoSize, fontMin;
        private static object savedAutoSize, savedFontMin;
        private static Vector2 originalButtonPosition;

        internal static void InstallNoticeLayout(Harmony harmony)
        {
            try
            {
                confirmButton = typeof(ConfirmationPopupUI).GetField("buttonConfirm", BindingFlags.Instance | BindingFlags.NonPublic);
                if (confirmButton == null) return;
                // Restore the shared popup on close or before any reuse. Move only
                // after our own Open, never when the game opens another dialog.
                HarmonyMethod restore = new HarmonyMethod(typeof(MultiplayerCompatibility), "RestoreNoticeButton");
                harmony.Patch(AccessTools.Method(typeof(ConfirmationPopupUI), "Open"), prefix: restore);
                harmony.Patch(AccessTools.Method(typeof(ConfirmationPopupUI), "Close"), prefix: restore);
            }
            catch (Exception ex)
            {
                confirmButton = null; // The short notice still fits the stock layout.
                ModDiagnostics.Error("multiplayer-notice-layout", ex);
            }
        }

        private static void LowerNoticeButton()
        {
            if (confirmButton == null) return;
            UnityEngine.Component button = confirmButton.GetValue(noticePopup) as UnityEngine.Component;
            RectTransform rect = button == null ? null : button.transform as RectTransform;
            if (rect == null) return;
            originalButtonPosition = rect.anchoredPosition;
            movedButton = rect;
            rect.anchoredPosition = new Vector2(originalButtonPosition.x, originalButtonPosition.y - 16f);
        }

        internal static void RestoreNoticeButton(ConfirmationPopupUI __instance)
        {
            if (__instance != noticePopup) return;
            if (movedButton != null)
            {
                movedButton.anchoredPosition = originalButtonPosition;
                movedButton = null;
            }
            if (fittedLabel != null)
            {
                try { fontMin.SetValue(fittedLabel, savedFontMin, null); autoSize.SetValue(fittedLabel, savedAutoSize, null); }
                catch (Exception ex) { ModDiagnostics.Error("multiplayer-notice-restore", ex); }
                finally { fittedLabel = null; }
            }
        }

        private static void FitNoticeText(float minimum)
        {
            try
            {
                FieldInfo field = typeof(ConfirmationPopupUI).GetField("descriptionLabel", BindingFlags.Instance | BindingFlags.NonPublic);
                object label = field == null ? null : field.GetValue(noticePopup);
                if (label == null) return;
                autoSize = label.GetType().GetProperty("enableAutoSizing");
                fontMin = label.GetType().GetProperty("fontSizeMin");
                if (autoSize == null || fontMin == null || !autoSize.CanWrite || !fontMin.CanWrite) return;
                savedAutoSize = autoSize.GetValue(label, null);
                savedFontMin = fontMin.GetValue(label, null);
                fittedLabel = label;
                fontMin.SetValue(label, Math.Min((float)savedFontMin, minimum), null);
                autoSize.SetValue(label, true, null);
            }
            catch (Exception ex) { ModDiagnostics.Error("multiplayer-notice-fit", ex); }
        }

        internal static bool IsYielding { get { return yielding; } }
        internal static string Status
        {
            get { return yielding ? "Inactive this launch: Uboats: Coop Multiplayer " + version
                + " supplies the hydrophone fix. Disable multiplayer and restart UBOAT to use the standalone fix."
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
                    BindNoticeGate(mod.Assembly);
                    ModDiagnostics.Event("AUTO-DISABLED", "reason=multiplayer-integrated-hydrophone-fix"
                        + " multiplayerVersion=" + version + " modId=" + mod.Id
                        + " modPath=\"" + mod.Path + "\" assembly=" + mod.Assembly.GetName().Name
                        + " scope=this-launch launcherSelection=unchanged");
                    return;
                }
            }
            catch (Exception ex) { ModDiagnostics.Error("multiplayer-detection", ex); }
        }

        private static void BindNoticeGate(Assembly assembly)
        {
            Type menu = assembly.GetType("PinguUboatMultiplayer.MpMenuTab", false);
            multiplayerTabRow = menu == null ? null : menu.GetField("_tabRow", BindingFlags.Static | BindingFlags.NonPublic);
            if (multiplayerTabRow == null || multiplayerTabRow.FieldType != typeof(GameObject))
            {
                multiplayerTabRow = null;
                ModDiagnostics.Event("NOTICE-SKIPPED", "multiplayer menu readiness unavailable");
            }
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
            if (!yielding || noticeShown || noticeFailed || noticePopup == null || noticePopup.IsOpen || multiplayerTabRow == null) return;
            try
            {
                // Multiplayer scans visible images to anchor its tabs during injection.
                // Opening this shared dialog earlier adds a full-screen candidate.
                GameObject row = multiplayerTabRow.GetValue(null) as GameObject;
                if (row == null || !row.activeInHierarchy) return;
                noticePopup.Open(ModInfo.Name,
                    "Multiplayer Version " + version + " detected.\n"
                    + "The installed mod, " + ModInfo.Name + ", has been disabled for this game launch. "
                    + MultiplayerHandoff.NoticeFor(version), false);
                FitNoticeText(7f);
                noticeShown = true;
                try { LowerNoticeButton(); }
                catch (Exception ex) { ModDiagnostics.Error("multiplayer-notice-layout", ex); }
                ModDiagnostics.Event("NOTICE", "multiplayer handoff shown after tab row became active");
            }
            catch (Exception ex)
            {
                noticeFailed = true;
                ModDiagnostics.Error("multiplayer-notice", ex);
            }
        }

        internal static void Shutdown()
        {
            RestoreNoticeButton(noticePopup);
            if (subscribedManager != null) subscribedManager.AssemblyLoaded -= AssemblyLoaded;
            subscribedManager = null;
            initialized = false;
            needsCheck = false;
            // Keep the launch decision latched. A menu toggle, reconnect, or assembly
            // reload must never start standalone NBP over MP in the same game process.
        }
    }
}
