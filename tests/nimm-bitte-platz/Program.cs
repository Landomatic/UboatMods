// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic. Executes mod source against offline test doubles.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UBOAT.Mods.HydrophoneSurfaceNoiseFix;
using UBOAT.Game.Scene.Audio;
using UBOAT.Game.Scene.Camera;
using UBOAT.Game.Scene.Camera.ExternalControllers;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Core.Mods;
using UBOAT.Game.UI;
using UBOAT.Game.UI.MainMenu;

internal static class Program
{
    private static int checks;
    private static int scenarios;
    private static string root;
    private static readonly BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
    private sealed class Station
    {
        internal PlayerShip Ship = new PlayerShip();
        internal DeepAudioListener Listener = new DeepAudioListener();
        internal MainCamera Camera = new MainCamera();
        internal GenericCameraController Generic = new GenericCameraController();
        internal HydrophoneController Controller = new HydrophoneController();
        internal Station()
        {
            Camera.AudioListener = Listener;
            Generic.MainCamera = Camera;
            Generic.ExternalController = Controller;
            Controller.ListeningRoom = new ListeningRoom { ParentEntity = Ship };
        }
        internal void Start() { HydrophoneFixState.Start(Controller, new object[] { Generic }); }
    }
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception("FAILED: " + message);
    }
    private static void Set(Type type, string name, object value) { type.GetField(name, StaticPrivate).SetValue(null, value); }
    private static object Get(Type type, string name) { return type.GetField(name, StaticPrivate).GetValue(null); }
    private static int Logged(string text) { return Debug.Messages.FindAll(delegate(string line) { return line.Contains(text); }).Count; }
    private static void Reset()
    {
        MultiplayerCompatibility.Shutdown();
        try { HydrophoneFixState.Shutdown(); } catch { }
        Set(typeof(MultiplayerCompatibility), "yielding", false);
        Set(typeof(MultiplayerCompatibility), "noticeShown", false);
        Set(typeof(MultiplayerCompatibility), "noticeFailed", false);
        Set(typeof(MultiplayerCompatibility), "multiplayerTabRow", null);
        Set(typeof(MultiplayerCompatibility), "version", null);
        Set(typeof(MultiplayerCompatibility), "nextMenuCheck", 0f);
        Set(typeof(MultiplayerCompatibility), "modManager", new ModManager());
        Set(typeof(MultiplayerCompatibility), "noticePopup", new ConfirmationPopupUI());
        Set(typeof(MultiplayerCompatibility), "confirmButton", null);
        Set(typeof(MultiplayerCompatibility), "movedButton", null);
        Set(typeof(MultiplayerHandoff), "separate", null);
        Set(typeof(MultiplayerHandoff), "running", null);
        Set(typeof(MultiplayerHandoff), "preference", null);
        Set(typeof(MultiplayerHandoff), "loader", null);
        Set(typeof(MultiplayerHandoff), "complete", false);
        Set(typeof(MultiplayerHandoff), "failed", false);
        Set(typeof(ModSettings), "loaded", false);
        Set(typeof(ModSettings), "enabled", true);
        Set(typeof(ModSettings), "level", DiagnosticLevel.Info);
        Set(typeof(ModSettings), "traceInterval", 2f);
        Set(typeof(ModDiagnostics), "begun", false);
        Set(typeof(ModDiagnostics), "stopped", false);
        Set(typeof(ModDiagnostics), "session", null);
        Set(typeof(ModDiagnostics), "errors", 0);
        Set(typeof(ModDiagnostics), "repeatedErrors", 0);
        ((HashSet<string>)Get(typeof(ModDiagnostics), "errorKeys")).Clear();
        ((Dictionary<string, float>)Get(typeof(ModDiagnostics), "nextSamples")).Clear();
        ((Dictionary<string, int>)Get(typeof(ModDiagnostics), "counters")).Clear();
        ModDiagnostics.Shutdown = null;
        Set(typeof(HydrophoneSurfaceNoiseFixLoader), "patched", false);
        Set(typeof(HydrophoneSurfaceNoiseFixLoader), "loaded", false);
        Set(typeof(HydrophoneSurfaceNoiseFixLoader), "stationHarmony", null);
        Set(typeof(HydrophoneSurfaceNoiseFixLoader), "menuHarmony", null);
        Harmony.ThrowPatch = false;
        Harmony.ThrowRollback = false;
        Harmony.PatchCalls = 0;
        Harmony.MenuPatchCalls = 0;
        Harmony.Rollbacks.Clear();
        Harmony.RolledBackId = "";
        GameObject.Created = 0;
        UnityEngine.Object.FindCalls = 0;
        Time.unscaledTime = 0f;
        Time.realtimeSinceStartup = 0f;
        Debug.Messages.Clear();
        Application.persistentDataPath = Path.Combine(root, scenarios.ToString());
        Directory.CreateDirectory(Application.persistentDataPath);
    }
    private static Assembly MpAssembly(string version, bool includeSession, bool includeMenu = true)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("MPFixture" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        ModuleBuilder module = assembly.DefineDynamicModule("MP");
        TypeBuilder build = module.DefineType("PinguUboatMultiplayer.MpBuild", TypeAttributes.Public);
        if (version != null)
            build.DefineField("Version", typeof(string), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal).SetConstant(version);
        build.CreateType();
        if (includeSession) module.DefineType("PinguUboatMultiplayer.MpSession", TypeAttributes.Public).CreateType();
        if (includeMenu)
        {
            TypeBuilder menu = module.DefineType("PinguUboatMultiplayer.MpMenuTab", TypeAttributes.Public);
            menu.DefineField("_tabRow", typeof(GameObject), FieldAttributes.Static | FieldAttributes.Private);
            menu.CreateType();
        }
        TypeBuilder config = module.DefineType("PinguUboatMultiplayer.MpConfig", TypeAttributes.Public);
        config.DefineField("NativeHydrophoneFix", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
        Type configType = config.CreateType(); configType.GetField("NativeHydrophoneFix").SetValue(null, true);
        TypeBuilder native = module.DefineType("PinguUboatMultiplayer.MpNativeMods", TypeAttributes.Public);
        BoolProperty(native, "SeparateHydrophoneFix"); BoolProperty(native, "HydrophoneFixOn");
        native.DefineMethod("Start", MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes).GetILGenerator().Emit(OpCodes.Ret);
        native.CreateType();
        TypeBuilder entry = module.DefineType("UBOAT.Mods.HydrophoneSurfaceNoiseFix.HydrophoneSurfaceNoiseFixLoader", TypeAttributes.Public);
        FieldBuilder calls = entry.DefineField("Calls", typeof(int), FieldAttributes.Public | FieldAttributes.Static);
        entry.DefineDefaultConstructor(MethodAttributes.Public);
        ILGenerator body = entry.DefineMethod("OnLoaded", MethodAttributes.Public, typeof(void), Type.EmptyTypes).GetILGenerator();
        body.Emit(OpCodes.Ldsfld, calls); body.Emit(OpCodes.Ldc_I4_1); body.Emit(OpCodes.Add); body.Emit(OpCodes.Stsfld, calls); body.Emit(OpCodes.Ret);
        entry.CreateType();
        return assembly;
    }
    private static void BoolProperty(TypeBuilder type, string name)
    {
        FieldBuilder field = type.DefineField("_" + name, typeof(bool), FieldAttributes.Private | FieldAttributes.Static);
        PropertyBuilder property = type.DefineProperty(name, PropertyAttributes.None, typeof(bool), Type.EmptyTypes);
        MethodBuilder getter = type.DefineMethod("get_" + name, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.SpecialName, typeof(bool), Type.EmptyTypes);
        ILGenerator body = getter.GetILGenerator(); body.Emit(OpCodes.Ldsfld, field); body.Emit(OpCodes.Ret); property.SetGetMethod(getter);
        MethodBuilder setter = type.DefineMethod("set_" + name, MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.SpecialName, typeof(void), new Type[] { typeof(bool) });
        body = setter.GetILGenerator(); body.Emit(OpCodes.Ldarg_0); body.Emit(OpCodes.Stsfld, field); body.Emit(OpCodes.Ret); property.SetSetMethod(setter);
    }
    private static Type Native { get { return Manager.Mods[0].Assembly.GetType("PinguUboatMultiplayer.MpNativeMods"); } }
    private static bool NativeBool(string name) { return (bool)Native.GetProperty(name).GetValue(null, null); }
    private static void NativeBool(string name, bool value) { Native.GetProperty(name).GetSetMethod(true).Invoke(null, new object[] { value }); }
    private static int NativeCalls { get { return (int)Manager.Mods[0].Assembly.GetType("UBOAT.Mods.HydrophoneSurfaceNoiseFix.HydrophoneSurfaceNoiseFixLoader").GetField("Calls").GetValue(null); } }
    private static ModManager Manager { get { return (ModManager)Get(typeof(MultiplayerCompatibility), "modManager"); } }
    private static ConfirmationPopupUI Popup { get { return (ConfirmationPopupUI)Get(typeof(MultiplayerCompatibility), "noticePopup"); } }
    private static void EnableMp(string version, bool includeMenu = true)
    {
        Manager.Mods = new Mod[] { new Mod { Assembly = MpAssembly(version, true, includeMenu), Id = "3815285055" } };
        if (includeMenu) SetMpTabRow(new GameObject("TabRow"));
        GameObject.Created = 0;
    }
    private static void SetMpTabRow(GameObject row)
    { Set(Manager.Mods[0].Assembly.GetType("PinguUboatMultiplayer.MpMenuTab"), "_tabRow", row); }
    private static void Run(string name, Action test)
    {
        scenarios++;
        Reset();
        test();
        Console.WriteLine("PASS " + name);
    }
    private static void Guard(string name, Action<Station> breakGuard)
    {
        Run(name, delegate
        {
            Station s = new Station(); s.Start();
            Check(s.Listener.IsInsideBoat, "valid owner acquires before guard loss");
            breakGuard(s);
            HydrophoneFixState.Maintain(s.Controller);
            Check(!s.Listener.IsInsideBoat, "guard loss releases the listener flag");
        });
    }
    public static int Main()
    {
        root = Path.Combine(Path.GetTempPath(), "NimmBittePlatzTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Run("fresh defaults and config", delegate
            {
                Check(ModSettings.Enabled, "correction defaults on");
                Check(ModSettings.Level == DiagnosticLevel.Info, "Info default");
                Check(ModSettings.TraceInterval == 2f, "two-second default");
                Check(File.ReadAllText(ModSettings.ConfigPath).Contains("LogLevel = Info"), "default config written");
                Check(!ModDiagnostics.SampleDue("HYDROPHONE"), "Info never samples");
            });
            Run("legacy DIAG1 config", delegate
            {
                File.WriteAllText(ModSettings.ConfigPath, "# old config\nLogLevel = Trace\nTraceIntervalSeconds = 5\n");
                Check(ModSettings.Enabled, "missing Enabled retains correction");
                Check(ModSettings.Level == DiagnosticLevel.Trace && ModSettings.TraceInterval == 5f, "explicit legacy diagnostics retained");
            });
            Run("invalid config and finite interval", delegate
            {
                File.WriteAllText(ModSettings.ConfigPath, "Enabled = invalid\nLogLevel = 99\nTraceIntervalSeconds = NaN\nTraceIntervalSeconds = Infinity\n");
                Check(ModSettings.Enabled && ModSettings.Level == DiagnosticLevel.Info && ModSettings.TraceInterval == 2f, "invalid input retains defaults");
                Check(Logged("[WARN]") == 4, "invalid values reported");
            });
            Run("disabled config and interval clamp", delegate
            {
                File.WriteAllText(ModSettings.ConfigPath, "Enabled = false\nLogLevel = debug\nTraceIntervalSeconds = 0\n");
                Station s = new Station(); s.Start();
                Check(!s.Listener.IsInsideBoat, "disabled config prevents acquisition");
                Check(ModSettings.Level == DiagnosticLevel.Debug && ModSettings.TraceInterval == 0.25f, "case and low bound supported");
                ModSettings.SetTraceInterval(1000f);
                Check(ModSettings.TraceInterval == 60f, "high bound clamped");
                ModSettings.SetTraceInterval(float.NaN);
                Check(ModSettings.TraceInterval == 60f, "nonfinite menu value ignored");
            });
            Run("menu settings cannot load a launcher-disabled mod", delegate
            {
                object[] rows = CommunityPatchSettings.GetSettings();
                Action<object> toggle = (Action<object>)((object[])rows[0])[5];
                toggle(false); toggle(true); CommunityPatchSettings.ResetToDefaults();
                Check(Harmony.PatchCalls == 0, "menu cannot install Harmony patches");
                Check(GameObject.Created == 0, "menu cannot create the loader lifecycle host");
                Check(!(bool)Get(typeof(HydrophoneSurfaceNoiseFixLoader), "patched"), "settings cannot mark an unloaded mod ready");
            });
            Run("loaded mod honors a saved correction-off preference", delegate
            {
                ModSettings.SetEnabled(false);
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Station s = new Station(); s.Start();
                Check(Harmony.PatchCalls == 1 && Logged("[READY]") == 1, "launcher load installs the mod even with correction off");
                Check(!s.Listener.IsInsideBoat, "correction stays off after loading");
                ModSettings.SetEnabled(true); HydrophoneFixState.Maintain(s.Controller);
                Check(s.Listener.IsInsideBoat, "menu enables correction in the loaded healthy session");
            });
            Run("Dusty provider contract and live controls", delegate
            {
                Type provider = typeof(CommunityPatchSettings);
                Check(provider.Name == "CommunityPatchSettings" && provider.IsPublic, "provider discoverable");
                Check(CommunityPatchSettings.ModName == ModInfo.Name && CommunityPatchSettings.Category == "Audio", "full settings menu name");
                Check((string)((object[])CommunityPatchSettings.GetSettings()[0])[2] == ModInfo.Name, "full correction switch label");
                object[] rows = (object[])provider.GetMethod("GetSettings").Invoke(null, null);
                Check(rows.Length == 3, "three setting rows");
                HashSet<string> keys = new HashSet<string>();
                foreach (object item in rows)
                {
                    object[] row = (object[])item;
                    Check(row.Length >= 6 && row[4] is Func<object> && row[5] is Action<object>, "row delegates match contract");
                    Check(keys.Add((string)row[1]) && ((string)row[1]).IndexOf('.') < 0, "unique simple keys");
                }
                Station s = new Station(); s.Start();
                ((Action<object>)((object[])rows[0])[5])(false);
                Check(!s.Listener.IsInsideBoat && !ModSettings.Enabled, "menu disable releases immediately");
                ((Action<object>)((object[])rows[0])[5])(true);
                HydrophoneFixState.Maintain(s.Controller);
                Check(s.Listener.IsInsideBoat, "reenable reacquires during same healthy session");
                ((Action<object>)((object[])rows[1])[5])(2);
                ((Action<object>)((object[])rows[2])[5])(3.25f);
                Check(ModSettings.Level == DiagnosticLevel.Trace && ModSettings.TraceInterval == 3.25f, "menu changes live");
                string config = File.ReadAllText(ModSettings.ConfigPath);
                Check(config.Contains("LogLevel = Trace") && config.Contains("TraceIntervalSeconds = 3.25"), "menu changes persist");
                ((Action<object>)((object[])rows[0])[5])(false);
                CommunityPatchSettings.ResetToDefaults();
                Check(ModSettings.Enabled && ModSettings.Level == DiagnosticLevel.Info && ModSettings.TraceInterval == 2f, "reset restores defaults");
                HydrophoneFixState.Maintain(s.Controller);
                Check(s.Listener.IsInsideBoat, "reset resumes correction in a loaded healthy session");
                Check(!ModDiagnostics.SampleDue("HYDROPHONE"), "reset stops trace immediately");
            });
            Run("unchanged menu values do not rewrite config", delegate
            {
                ModSettings.EnsureLoaded();
                File.WriteAllText(ModSettings.ConfigPath, "# sentinel\nLogLevel = Info\n");
                ModSettings.SetEnabled(true); ModSettings.SetLevel(0); ModSettings.SetTraceInterval(2f);
                Check(File.ReadAllText(ModSettings.ConfigPath).StartsWith("# sentinel"), "unchanged setters do not write");
            });
            Run("trace sampling and live transition to Info", delegate
            {
                ModSettings.SetLevel(2);
                Check(ModDiagnostics.SampleDue("HYDROPHONE"), "first trace due");
                Time.unscaledTime = 1.99f;
                Check(!ModDiagnostics.SampleDue("HYDROPHONE"), "trace throttled");
                Time.unscaledTime = 2f;
                Check(ModDiagnostics.SampleDue("HYDROPHONE"), "next trace due at boundary");
                ModSettings.SetLevel(0);
                Check(!ModDiagnostics.SampleDue("HYDROPHONE"), "Info disables samples live");
            });
            Guard("surfacing releases", delegate(Station s) { s.Ship.Submerged = false; });
            Guard("view change releases", delegate(Station s) { s.Camera.CurrentMode = CameraMode.FPP; });
            Guard("audio camera ownership releases", delegate(Station s) { s.Camera.IsAudioListener = true; });
            Guard("hydrophone ownership loss releases", delegate(Station s) { s.Listener.IsHydrophone = false; });
            Guard("external controller change releases", delegate(Station s) { s.Generic.ExternalController = new HydrophoneController(); });
            Run("normal stop and nonowner callbacks", delegate
            {
                Station s = new Station(); s.Start();
                HydrophoneFixState.Stop(new HydrophoneController());
                Check(s.Listener.IsInsideBoat, "another controller cannot stop owner");
                HydrophoneFixState.Stop(s.Controller);
                Check(!s.Listener.IsInsideBoat && !(bool)Get(typeof(HydrophoneFixState), "active"), "normal stop releases and deactivates");
            });
            Run("preexisting inside flag is not owned", delegate
            {
                Station s = new Station(); s.Listener.IsInsideBoat = true; s.Start();
                HydrophoneFixState.Stop(s.Controller);
                Check(s.Listener.IsInsideBoat, "preexisting true flag preserved");
            });
            Run("external flag update is respected", delegate
            {
                Station s = new Station(); s.Start(); s.Listener.IsInsideBoat = false;
                int before = s.Listener.Writes;
                HydrophoneFixState.Stop(s.Controller);
                Check(!s.Listener.IsInsideBoat && s.Listener.Writes == before, "already released flag not overwritten");
            });
            Run("repeated start releases prior station", delegate
            {
                Station old = new Station(); old.Start(); Station next = new Station(); next.Start();
                Check(!old.Listener.IsInsideBoat && next.Listener.IsInsideBoat, "override transfers through release");
            });
            Run("station failure stops repeated intervention", delegate
            {
                Station s = new Station(); s.Listener.ThrowNextWrite = true; s.Start();
                int writes = s.Listener.Writes;
                HydrophoneFixState.Maintain(s.Controller);
                Check(!s.Listener.IsInsideBoat && s.Listener.Writes == writes, "failure stops further writes in session");
                s.Start();
                Check(s.Listener.IsInsideBoat, "fresh session can recover");
            });
            Run("disable still releases when saving fails", delegate
            {
                Station s = new Station(); s.Start();
                File.Delete(ModSettings.ConfigPath); Directory.CreateDirectory(ModSettings.ConfigPath);
                ModSettings.SetEnabled(false);
                Check(!ModSettings.Enabled && !s.Listener.IsInsideBoat, "release precedes failed config save");
                Check(Logged("area=config-save") == 1, "save failure reported");
            });
            Run("initialization and lifecycle are installed once", delegate
            {
                HydrophoneSurfaceNoiseFixLoader loader = new HydrophoneSurfaceNoiseFixLoader();
                loader.OnLoaded(); loader.OnLoaded();
                Check(Harmony.PatchCalls == 1 && GameObject.Created == 1, "one patch installation and lifecycle host");
                Check(Logged("[READY]") == 1 && Logged("version=" + ModInfo.Version) == 2, "version and ready markers");
                Check(typeof(DiagnosticsLifecycle).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic) == null, "no lifecycle frame callback");
            });
            Run("failed installation rolls back without READY", delegate
            {
                Harmony.ThrowPatch = true;
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Check(Harmony.Rollbacks.Count == 2 && Harmony.Rollbacks.Contains(HydrophoneSurfaceNoiseFixLoader.HarmonyId)
                    && Harmony.Rollbacks.Contains(HydrophoneSurfaceNoiseFixLoader.HarmonyId + ".Notice"), "only own station and notice patches rolled back");
                Check(Logged("[READY]") == 0 && Logged("stationPatchRollback=True") == 1, "failure never says ready");
                Harmony.ThrowPatch = false;
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Check(Logged("[READY]") == 1 && GameObject.Created == 1, "retry succeeds without extra lifecycle host");
            });
            Run("rollback failure remains visible", delegate
            {
                Harmony.ThrowPatch = true; Harmony.ThrowRollback = true;
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Check(Logged("area=installation-rollback") == 1 && Logged("stationPatchRollback=False") == 1, "rollback failure accurately reported");
                Check(Logged("[READY]") == 0, "rollback failure not ready");
            });
            Run("shutdown restores listener and runs once", delegate
            {
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Station s = new Station(); s.Start();
                ModDiagnostics.Stop("application-quit"); ModDiagnostics.Stop("lifecycle-destroyed");
                Check(!s.Listener.IsInsideBoat && Get(typeof(HydrophoneFixState), "listener") == null, "shutdown releases and clears references");
                Check(Logged("[STOP]") == 1, "one STOP for both lifecycle callbacks");
            });
            Run("shutdown clears state even if restoration throws", delegate
            {
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Station s = new Station(); s.Start();
                s.Listener.ThrowNextWrite = true; ModDiagnostics.Stop("application-quit");
                Check(!(bool)Get(typeof(HydrophoneFixState), "active") && Get(typeof(HydrophoneFixState), "listener") == null, "finally clears failed shutdown state");
                Check(Logged("area=shutdown") == 1 && Logged("[STOP]") == 1, "shutdown error and summary recorded");
            });
            Run("repeated errors are counted without log spam", delegate
            {
                for (int i = 0; i < 5; i++) ModDiagnostics.Error("test", new InvalidOperationException("same failure"));
                ModDiagnostics.Stop("test");
                Check(Logged("area=test") == 1, "one full error");
                Check(Logged("errors=5 repeatedErrors=4") == 1, "summary counts repeats");
            });
            Run("hydrophone updates do not reread config or search scene", delegate
            {
                Station s = new Station(); s.Start();
                File.WriteAllText(ModSettings.ConfigPath, "Enabled = false\nLogLevel = Trace\n");
                for (int i = 0; i < 1000; i++) HydrophoneFixState.Maintain(s.Controller);
                Check(ModSettings.Enabled && ModSettings.Level == DiagnosticLevel.Info, "hand edits wait for restart");
                Check(UnityEngine.Object.FindCalls == 0 && Logged("[HYDROPHONE]") == 0, "no scene search or trace output during Info updates");
            });
            Run("MP version detection is exact and version gated", delegate
            {
                string version;
                Check(MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly("2.0.0", true), out version) && version == "2.0.0", "MP 2.0 detected");
                Check(MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly("2.1.3-beta+test", true), out version), "version suffix supported");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly("1.11.5", true), out version), "older MP does not suppress NBP");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly("2.0.0", false), out version), "build name alone insufficient");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly("unknown", true), out version), "unknown version not assumed integrated");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(MpAssembly(null, true), out version), "missing version not assumed integrated");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(typeof(Program).Assembly, out version), "unrelated assembly not detected");
                Check(!MultiplayerCompatibility.ProvidesIntegratedFix(null, out version), "missing assembly ignored");
            });
            Run("MP startup yields without station patches or preference edits", delegate
            {
                EnableMp("2.0.0"); ModSettings.EnsureLoaded();
                string saved = File.ReadAllText(ModSettings.ConfigPath);
                HydrophoneSurfaceNoiseFixLoader loader = new HydrophoneSurfaceNoiseFixLoader();
                loader.OnLoaded(); loader.OnLoaded();
                Check(MultiplayerCompatibility.IsYielding && Harmony.PatchCalls == 0, "station patches not installed");
                Check(Harmony.MenuPatchCalls == 4 && GameObject.Created == 1, "menu, handoff and layout hooks installed once");
                Check(Logged("[AUTO-DISABLED]") == 1 && Logged("[READY]") == 0, "one honest standby marker");
                Check(ModSettings.Enabled && File.ReadAllText(ModSettings.ConfigPath) == saved, "user preference preserved");
                Station s = new Station(); s.Start(); HydrophoneFixState.Maintain(s.Controller);
                Check(s.Listener.Writes == 0, "even stale callbacks cannot modify MP audio");
                Check(Popup.OpenCalls == 0, "notice waits for the main menu");
            });
            Run("MP notice uses native popup once per launch", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(Popup.OpenCalls == 1 && !Popup.ShowCancel, "one-button native notice");
                Check(Popup.Title == ModInfo.Name, "notice uses the full mod name");
                Check(Popup.Description == "Multiplayer Version 2.0.0 detected.\nThe installed mod, Nimm Bitte Platz: Hydrophone Fix, has been disabled for this game launch. Nimm Bitte Platz: Hydrophone Fix is now included in Multiplayer Version 2.0.0 and can be toggled on or off in the Multiplayer Built-In Mods menu. Enjoy!", "exact approved visible copy with detected version twice");
                Check(Popup.ConfirmRect.anchoredPosition.y == -16f, "NBP notice lowers Confirm");
                MultiplayerCompatibility.RestoreNoticeButton(new ConfirmationPopupUI());
                Check(Popup.ConfirmRect.anchoredPosition.y == -16f, "another popup does not affect NBP's button");
                MultiplayerCompatibility.RestoreNoticeButton(Popup);
                Check(Popup.ConfirmRect.anchoredPosition.y == 0f, "shared popup button position is restored");
                Popup.IsOpen = false; Time.unscaledTime = 1f;
                MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(Popup.OpenCalls == 1 && Logged("[NOTICE]") == 1, "returning to menu cannot repeat notice");
            });
            Run("MP menu injection is never interrupted by the notice", delegate
            {
                EnableMp("2.0.1"); SetMpTabRow(null);
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                MainMenu menu = new MainMenu();
                MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 0 && NativeCalls == 1, "handoff runs without opening an early dialog");
                GameObject row = new GameObject("TabRow") { activeInHierarchy = false };
                SetMpTabRow(row);
                Time.unscaledTime = 10f; MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 0, "elapsed time and an inactive tab row are insufficient");
                row.activeInHierarchy = true;
                Time.unscaledTime = 11f; MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 1 && NativeCalls == 1, "notice opens after the active tab row, without repeating handoff");
            });
            Run("unknown MP menu layout skips the notice but keeps the handoff", delegate
            {
                EnableMp("2.1.0", false); new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Time.unscaledTime = 60f; MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(Popup.OpenCalls == 0 && Logged("[NOTICE-SKIPPED]") == 1, "unknown menu gets no intrusive popup");
                Check(MultiplayerCompatibility.IsYielding && NativeCalls == 1, "MP keeps the hydrophone fix");
            });
            Run("MP notice waits for existing dialogs and visible menu", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Popup.IsOpen = true;
                MainMenu menu = new MainMenu(); MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 0, "does not overwrite another native dialog");
                Popup.IsOpen = false; menu.isActiveAndEnabled = false; Time.unscaledTime = 1f;
                MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 0, "no notice over an inactive menu");
                menu.isActiveAndEnabled = true; MultiplayerCompatibility.MenuUpdated(menu);
                Check(Popup.OpenCalls == 1, "notice shown once menu and dialog are available");
            });
            Run("MP notice tolerates late popup injection", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Set(typeof(MultiplayerCompatibility), "noticePopup", null);
                MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(!(bool)Get(typeof(MultiplayerCompatibility), "noticeShown"), "missing popup does not consume notice");
                Set(typeof(MultiplayerCompatibility), "noticePopup", new ConfirmationPopupUI()); Time.unscaledTime = 1f;
                MultiplayerCompatibility.MenuUpdated(new MainMenu()); Check(Popup.OpenCalls == 1, "late popup receives notice");
            });
            Run("MP notice failures do not create an error loop", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Popup.ThrowOpen = true;
                for (int i = 0; i < 100; i++) { Time.unscaledTime = i; MultiplayerCompatibility.MenuUpdated(new MainMenu()); }
                Check(Logged("area=multiplayer-notice") == 1 && (int)Get(typeof(ModDiagnostics), "errors") == 1, "failed popup attempted once");
                Check(MultiplayerCompatibility.IsYielding && Harmony.PatchCalls == 0, "notice failure cannot enable correction");
            });
            Run("MP owns its toggle; standalone settings cannot override it", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                object[] toggle = (object[])CommunityPatchSettings.GetSettings()[0];
                Check(!(bool)((Func<object>)toggle[4])(), "menu shows effective correction off");
                string saved = File.ReadAllText(ModSettings.ConfigPath);
                ((Action<object>)toggle[5])(false); ((Action<object>)toggle[5])(true);
                CommunityPatchSettings.ResetToDefaults();
                Check(MultiplayerCompatibility.IsYielding && ModSettings.Enabled && File.ReadAllText(ModSettings.ConfigPath) == saved, "toggle and reset preserve preference and handoff");
                Check(CommunityPatchSettings.Description.Contains("Inactive this launch"), "menu explains inactive status");
            });
            Run("late MP load releases NBP and removes only its station hooks", delegate
            {
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Station s = new Station(); s.Start();
                Check(s.Listener.IsInsideBoat, "standalone initially active");
                EnableMp("2.0.0"); Manager.Notify(Manager.Mods[0]);
                HydrophoneFixState.Maintain(s.Controller);
                Check(MultiplayerCompatibility.IsYielding && !s.Listener.IsInsideBoat, "handoff releases owned audio flag");
                Check(Harmony.Rollbacks.Count == 1 && Harmony.Rollbacks[0] == HydrophoneSurfaceNoiseFixLoader.HarmonyId, "only station owner unpatched");
                int writes = s.Listener.Writes; s.Start(); HydrophoneFixState.Maintain(s.Controller);
                Check(s.Listener.Writes == writes && Harmony.PatchCalls == 1, "standby stays inactive");
            });
            Run("installed or disabled MP code does not suppress NBP", delegate
            {
                MpAssembly("2.0.0", true); // It exists in the AppDomain, but not in LoadedMods.
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Station s = new Station(); s.Start();
                Check(!MultiplayerCompatibility.IsYielding && Harmony.PatchCalls == 1 && s.Listener.IsInsideBoat, "only enabled mods count");
                MultiplayerCompatibility.MenuUpdated(new MainMenu()); Check(Popup.OpenCalls == 0, "no unrelated warning");
            });
            Run("older MP retains standalone correction", delegate
            {
                EnableMp("1.11.5"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Station s = new Station(); s.Start();
                Check(!MultiplayerCompatibility.IsYielding && s.Listener.IsInsideBoat, "MP before integration still uses NBP");
            });
            Run("MP handoff is latched for this game process", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Manager.Mods = new Mod[0];
                Manager.Notify(null); MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(MultiplayerCompatibility.IsYielding && Harmony.PatchCalls == 0, "runtime unload or toggle cannot restart NBP over MP");
                ModDiagnostics.Stop("test");
                Check(!(bool)Get(typeof(MultiplayerCompatibility), "needsCheck"), "shutdown clears pending work");
                Manager.Notify(null);
                Check(!(bool)Get(typeof(MultiplayerCompatibility), "needsCheck"), "shutdown unsubscribes loader events");
            });
            Run("no mod-list polling on ordinary station or menu frames", delegate
            {
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); Station s = new Station(); s.Start(); int reads = Manager.Reads;
                for (int i = 0; i < 1000; i++) { Time.unscaledTime = i; HydrophoneFixState.Maintain(s.Controller); MultiplayerCompatibility.MenuUpdated(new MainMenu()); }
                Check(Manager.Reads == reads, "mod list read only at startup or assembly invalidation");
            });
            Run("MP-first load repairs upstream OWN COPY without restarting unrelated mods", delegate
            {
                EnableMp("2.0.0"); NativeBool("SeparateHydrophoneFix", true);
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Check(NativeCalls == 1 && NativeBool("HydrophoneFixOn") && !NativeBool("SeparateHydrophoneFix"), "native loader started and MP owns its editable menu");
                MultiplayerHandoff.AfterNativeStart(); MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(NativeCalls == 1 && Logged("[HANDOFF]") == 1, "handoff cannot duplicate MP startup");
                Check(Harmony.Rollbacks.Count == 0, "MP's shared legacy Harmony owner never removed");
            });
            Run("NBP-first load hands over after MP native startup", delegate
            {
                EnableMp("2.0.0"); new HydrophoneSurfaceNoiseFixLoader().OnLoaded();
                Check(NativeCalls == 0, "MP preference not read to start it before its initialization");
                NativeBool("SeparateHydrophoneFix", true); MultiplayerHandoff.AfterNativeStart();
                Check(NativeCalls == 1 && NativeBool("HydrophoneFixOn") && !NativeBool("SeparateHydrophoneFix"), "post-start hook resolves both-sides-off interaction");
                Check(HydrophoneSurfaceNoiseFixLoader.HarmonyId != "Landomatic.HydrophoneSurfaceNoiseFix", "new standalone owner isolated from MP's embedded copy");
            });
            Run("MP correction off remains off and its menu stays editable", delegate
            {
                EnableMp("2.0.0"); NativeBool("SeparateHydrophoneFix", true);
                Manager.Mods[0].Assembly.GetType("PinguUboatMultiplayer.MpConfig").GetField("NativeHydrophoneFix").SetValue(null, false);
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); MultiplayerCompatibility.MenuUpdated(new MainMenu());
                Check(NativeCalls == 0 && !NativeBool("HydrophoneFixOn") && !NativeBool("SeparateHydrophoneFix"), "does not force MP's preference on");
                Check(Popup.Description.Contains("can be toggled on or off"), "notice points to the MP toggle without claiming the fix is on");
                Check(!(bool)Manager.Mods[0].Assembly.GetType("PinguUboatMultiplayer.MpConfig").GetField("NativeHydrophoneFix").GetValue(null), "no MP setting writes");
            });
            Run("already active native MP correction is preserved", delegate
            {
                EnableMp("2.0.0"); NativeBool("HydrophoneFixOn", true);
                new HydrophoneSurfaceNoiseFixLoader().OnLoaded(); MultiplayerHandoff.AfterNativeStart();
                Check(NativeCalls == 0 && NativeBool("HydrophoneFixOn"), "does not install active built-in a second time");
                Check(Harmony.Rollbacks.Count == 0 && Harmony.PatchCalls == 0, "no unpatch or station installation over MP");
            });
            Console.WriteLine("PASS: " + scenarios + " scenarios, " + checks + " assertions. Stub-reference compilation only; in-game validation remains required.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}

