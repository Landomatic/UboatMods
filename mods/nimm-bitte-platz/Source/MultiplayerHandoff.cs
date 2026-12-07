// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic. See LICENSE and README.txt.
// Source/history: https://github.com/Landomatic/UboatMods/tree/main/mods/nimm-bitte-platz
// Independently authored adapter for MP 2.0; no upstream implementation included.
using System;
using System.Reflection;
using HarmonyLib;

namespace UBOAT.Mods.HydrophoneSurfaceNoiseFix
{
    internal static class MultiplayerHandoff
    {
        private static PropertyInfo separate, running;
        private static FieldInfo preference;
        private static MethodInfo loader;
        private static bool complete, failed;
        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        internal static string Notice
        {
            get
            {
                if (failed) return "The automatic handoff could not be completed. Disable standalone NBP in the launcher "
                    + "and restart UBOAT to let MP manage the fix.";
                if (complete && !(bool)running.GetValue(null, null))
                    return "MP's built-in fix is currently off. You can enable it in Multiplayer's settings; restart to apply.";
                return "Use Multiplayer's settings to control its built-in fix; restart to apply changes.";
            }
        }

        internal static void Bind(Assembly assembly)
        {
            if (separate != null || failed) return;
            try
            {
                Type native = assembly.GetType("PinguUboatMultiplayer.MpNativeMods", true);
                Type config = assembly.GetType("PinguUboatMultiplayer.MpConfig", true);
                Type entry = assembly.GetType("UBOAT.Mods.HydrophoneSurfaceNoiseFix.HydrophoneSurfaceNoiseFixLoader", true);
                PropertyInfo own = native.GetProperty("SeparateHydrophoneFix", Static);
                PropertyInfo on = native.GetProperty("HydrophoneFixOn", Static);
                FieldInfo enabled = config.GetField("NativeHydrophoneFix", Static);
                MethodInfo start = native.GetMethod("Start", Static, null, Type.EmptyTypes, null);
                MethodInfo launch = entry.GetMethod("OnLoaded", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (!BooleanProperty(own) || !BooleanProperty(on) || enabled == null || enabled.FieldType != typeof(bool)
                    || start == null || start.ReturnType != typeof(void) || launch == null || launch.ReturnType != typeof(void))
                    throw new MissingMemberException("MP's verified hydrophone handoff contract is unavailable.");
                // MP normally prefers the separate copy. If MP starts after NBP, complete
                // the same handoff after its own native-mod startup. Never rerun Start:
                // that would also initialize unrelated engines, roleplay and tube mods.
                Harmony bridge = new Harmony(HydrophoneSurfaceNoiseFixLoader.HarmonyId + ".Handoff");
                bridge.Patch(start, postfix: new HarmonyMethod(typeof(MultiplayerHandoff), "AfterNativeStart"));
                separate = own; running = on; preference = enabled; loader = launch;
                Complete(false);
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static bool BooleanProperty(PropertyInfo value)
        {
            return value != null && value.PropertyType == typeof(bool)
                && value.GetGetMethod(true) != null && value.GetSetMethod(true) != null;
        }

        internal static void AfterNativeStart() { Complete(true); }
        internal static void AtMainMenu() { Complete(true); }

        private static void Complete(bool startupFinished)
        {
            if (complete || failed || separate == null) return;
            try
            {
                bool own = (bool)separate.GetValue(null, null);
                bool on = (bool)running.GetValue(null, null);
                if (!startupFinished && !own && !on) return;
                bool wanted = (bool)preference.GetValue(null);
                if (!on && wanted)
                {
                    // Select the loader inside MP's exact assembly, despite the identical
                    // fully qualified name in standalone NBP. Its own guard is idempotent.
                    loader.Invoke(Activator.CreateInstance(loader.DeclaringType), null);
                    running.GetSetMethod(true).Invoke(null, new object[] { true });
                    on = true;
                }
                // Release MP's OWN COPY state so its own menu remains editable. This is
                // process-local bookkeeping; NativeHydrophoneFix and modlist.txt stay untouched.
                separate.GetSetMethod(true).Invoke(null, new object[] { false });
                complete = true;
                ModDiagnostics.Event("HANDOFF", "owner=multiplayer running=" + on + " preference=" + wanted
                    + " restartRequiredForSettingChanges=true");
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Fail(Exception ex)
        {
            failed = true;
            ModDiagnostics.Error("multiplayer-handoff", ex);
        }
    }
}
