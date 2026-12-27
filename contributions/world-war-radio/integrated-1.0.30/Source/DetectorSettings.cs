// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UBOAT.Game.Core.Serialization;
using UBOAT.Game.Scene;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;
using UBOAT.Game.Scene.Stories;
using UnityEngine;

namespace WorldWarRadio
{
    [NonSerializedInGameState]
    public static class CommunityPatchSettings
    {
        private const string Preference = "WorldWarRadio.RadarDetectorAudio";
        private const string RowKey = "RadarDetectorAudio";
        internal static readonly string[] Labels = { "On (game default)", "Off (text report)", "Attenuate, every chirp", "Attenuate, one chirp per contact" };
        internal static DetectorMode Current { get; private set; } = RadarDetectorAudio.DefaultMode;
        private const string VolumeKey = "WorldWarRadio.RadioVolume";
        private static readonly string[] VolumeLabels = { "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%" };
        private static int volumeIndex = 8;
        private static readonly string[] MixKeys = {
            "EveryChirpMusic", "EveryChirpVolume", "SingleChirpMusic", "SingleChirpVolume"
        };
        private static readonly int[] MixDefaults = { 65, 60, 25, 100 };
        private static readonly int[] mix = (int[])MixDefaults.Clone();
        private static readonly string[] PercentLabels = MakePercentLabels();

        private static string[] MakePercentLabels()
        {
            var labels = new string[21];
            for (int i = 0; i < labels.Length; i++) labels[i] = (5 * i) + "%";
            return labels;
        }

        internal static float MusicRetained(DetectorMode mode)
        {
            if (mode == DetectorMode.OnAttenuation) return mix[0] / 100f;
            if (mode == DetectorMode.SingleChirpAttenuation) return mix[2] / 100f;
            return 1f;
        }

        internal static float ChirpVolume(DetectorMode mode)
        {
            if (mode == DetectorMode.OnAttenuation) return mix[1] / 100f;
            if (mode == DetectorMode.SingleChirpAttenuation) return mix[3] / 100f;
            return 1f;
        }

        private static string folder, configPath;
        private static bool initialized;
        private static bool canWrite;

        // The mod loader and Dusty's settings discovery may run in either order.
        internal static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                folder = Path.Combine(Application.persistentDataPath, "ModData", "WorldWarRadio");
                configPath = Path.Combine(folder, "WorldWarRadio.cfg");
                if (File.Exists(configPath))
                {
                    int found = 0;
                    foreach (var raw in File.ReadAllLines(configPath))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int split = line.IndexOf('=');
                        if (split <= 0) continue;
                        string name = line.Substring(0, split).Trim();
                        int value;
                        if (!int.TryParse(line.Substring(split + 1).Trim(), out value)) continue;
                        if (name == RowKey && value >= 0 && value < Labels.Length)
                            Current = (DetectorMode)value;
                        else if (name == "RadioVolume" && value >= 20 && value <= 100 && value % 10 == 0)
                            volumeIndex = value / 10 - 2;
                        else
                        {
                            int i = Array.IndexOf(MixKeys, name);
                            if (i < 0 || value < 0 || value > 100 || value % 5 != 0) continue;
                            mix[i] = value;
                            found |= 1 << i;
                        }
                    }
                    canWrite = true;
                    if (found != (1 << MixKeys.Length) - 1) SaveConfig();
                }
                else
                {
                    int previous = PlayerPrefs.GetInt(Preference, (int)RadarDetectorAudio.DefaultMode);
                    if (previous >= 0 && previous < Labels.Length) Current = (DetectorMode)previous;
                    volumeIndex = Mathf.Clamp(PlayerPrefs.GetInt(VolumeKey, 8), 0, 8);
                    canWrite = true;
                    SaveConfig();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WorldWarRadio] Cannot read settings. Using session settings. " + ex.Message);
            }
        }

        private static void SaveConfig()
        {
            if (!canWrite) return;
            try
            {
                Directory.CreateDirectory(folder);
                var settings = new System.Text.StringBuilder();
                for (int i = 0; i < MixKeys.Length; i++)
                    settings.Append(MixKeys[i]).Append('=').Append(mix[i]).AppendLine();
                File.WriteAllText(configPath,
                    "# World War Radio | Edit while UBOAT is closed.\n" +
                    "# RadarDetectorAudio = 0 game default, 1 text only, 2 attenuate every chirp, 3 one chirp per contact\n" +
                    "RadarDetectorAudio=" + (int)Current + "\n" +
                    "# RadioVolume = 20 to 100 percent in steps of 10\n" +
                    "RadioVolume=" + ((volumeIndex + 2) * 10) + "\n" +
                    "# Music retained and detector volume in percent (0-100, step 5).\n" +
                    settings.ToString());
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WorldWarRadio] Could not save settings. " + ex.Message);
            }
        }
        internal static float RadioVolume { get { return (volumeIndex + 2) * 0.1f; } }
        internal static void StepVolume(int step) { SelectVolume(volumeIndex + step); }
        private static void SelectVolume(int index)
        {
            index = Mathf.Clamp(index, 0, VolumeLabels.Length - 1);
            if (index == volumeIndex) return;
            volumeIndex = index;
            SaveConfig();
            SyncDusty("RadioVolume", VolumeLabels[index]);
        }

        private static MethodInfo dustySet;
        public static string ModName { get { return "World War Radio"; } }
        public static string Category { get { return "World War Radio"; } }
        public static string Description { get { return "Audio settings for the boat radio."; } }

        internal static void Select(int value)
        {
            if (value < 0 || value >= Labels.Length || Current == (DetectorMode)value) return;
            Current = (DetectorMode)value;
            RadarDetectorAudio.ModeChanged();
            SaveConfig();
            SyncDusty(RowKey, Labels[(int)Current]);
            DetectorRadioMenu.RefreshOpenChoice();
        }

        // Dusty's discovery replays its stored value after calling GetSettings. Mirror the
        // local preference here as well, in case the radio setting changed with Dusty disabled.
        private static void SyncDusty(string key, string label)
        {
            if (dustySet == null) return;
            try { dustySet.Invoke(null, new object[] { "World_War_Radio." + key, label }); }
            catch (Exception ex) { Debug.LogWarning("[WorldWarRadio] Could not mirror detector setting: " + ex.Message); }
        }

        private static void SetMix(int i, int index)
        {
            if (index < 0 || index >= PercentLabels.Length || mix[i] == index * 5) return;
            mix[i] = index * 5;
            SaveConfig();
            SyncDusty(MixKeys[i], PercentLabels[index]);
        }

        private static object[] MixRow(int i, string label, string hint)
        {
            SyncDusty(MixKeys[i], PercentLabels[mix[i] / 5]);
            return new object[] { "choice", MixKeys[i], label, hint,
                new Func<object>(() => mix[i] / 5),
                new Action<object>(v => SetMix(i, Convert.ToInt32(v))), PercentLabels };
        }

        public static object[] GetSettings()
        {
            Initialize();
            var config = AccessTools.TypeByName("DustysCommunityPatch.Core.QolConfig");
            if (config != null)
                dustySet = AccessTools.Method(config, "SetString", new[] { typeof(string), typeof(string) });
            SyncDusty(RowKey, Labels[(int)Current]);
            SyncDusty("RadioVolume", VolumeLabels[volumeIndex]);
            return new object[] { new object[] { "choice", RowKey, "Radar detector audio",
                "Choose how radar warnings sound while listening to the radio.",
                new Func<object>(() => (int)Current), new Action<object>(v => Select(Convert.ToInt32(v))), Labels },
                new object[] { "choice", "RadioVolume", "Radio volume", "Same control as Insert and Delete.",
                    new Func<object>(() => volumeIndex), new Action<object>(v => SelectVolume(Convert.ToInt32(v))), VolumeLabels },
                MixRow(0, "Every chirp - music retained", "Share of radio volume kept while radar is detected. Default 65%."),
                MixRow(1, "Every chirp - warning volume", "Volume of repeating radar chirps. Default 60%."),
                MixRow(2, "Single chirp - music retained", "Share of radio volume kept during the warning. Default 25%."),
                MixRow(3, "Single chirp - warning volume", "Volume of the first chirp for each contact. Default 100%.") };
        }

        public static void ResetToDefaults()
        {
            Initialize();
            Select((int)RadarDetectorAudio.DefaultMode);
            SelectVolume(8);
            for (int i = 0; i < mix.Length; i++) SetMix(i, MixDefaults[i] / 5);
        }
    }

    [HarmonyPatch(typeof(RadioStory), "ContinueStory")]
    internal static class DetectorRadioMenu
    {
        internal const string Key = "WorldWarRadio/DetectorAudio";
        private static readonly MethodInfo Insert = AccessTools.Method(typeof(Story), "InsertDecision");
        private static readonly MethodInfo Remove = AccessTools.Method(typeof(Story), "RemoveDecision");
        private static readonly MethodInfo Updated = AccessTools.Method(typeof(Story), "OnUpdated");
        private static WeakReference openStory;
        private static int openStage;
        private static WeakReference scheduled;
        private static readonly MethodInfo RefreshMain = AccessTools.Method(typeof(RadioStory), "Radio_TransmissionStartedOrStoppedInRange");
        private static readonly MethodInfo RefreshStations = AccessTools.Method(typeof(RadioStory), "OnPlayMusicStation");

        internal static void Forget()
        {
            openStory = scheduled = null;
            openStage = 0;
        }

        // One rebuild on the following frame. Let the game finish the current
        // decision and any nested stop/start operations before touching the UI.
        private static void Schedule()
        {
            var view = openStory;
            if (view == null || scheduled == view) return;
            var mixer = SoundMixer.Instance;
            if (mixer == null || !mixer.isActiveAndEnabled) return;
            scheduled = view;
            mixer.StartCoroutine(Refresh(view));
        }

        private static System.Collections.IEnumerator Refresh(WeakReference view)
        {
            yield return null;
            if (scheduled != view) yield break;
            scheduled = null;
            var story = view.Target as RadioStory;
            if (openStory != view || story == null || !story.Running) yield break;
            try
            {
                // Use the game's existing tag and decision builders, so that
                // station indexes and their actions are regenerated together.
                if (openStage == 1) RefreshMain.Invoke(story, new object[] { null });
                else if (openStage == 2) RefreshStations.Invoke(story, null);
                var mixer = SoundMixer.Instance;
                var speaker = mixer == null ? null : mixer.CurrentSpeakers;
                if (speaker == null || !ReferenceEquals(openStory?.Target, story)) yield break;
                bool stopVisible = false;
                foreach (var choice in story.Decisions)
                    if (choice.LocalizationKey == "Radio/PlayMusicStationStopPlaying") stopVisible = true;
                Debug.Log("[WWRMenu] Refresh stage=" + openStage + " mode=" + speaker.LoudspeakersMode +
                    " station=" + speaker.MusicStationName + " stopChoice=" + stopVisible);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WWRMenu] Refresh failed: " + ex.GetBaseException().Message);
            }
        }

        [HarmonyPatch(typeof(RadioStory), "Radio_TransmissionStartedOrStoppedInRange")]
        internal static class StationList
        {
            private static void Postfix(RadioStory __instance)
            {
                // The native callback already refreshes stage 1.
                if (openStage == 2 && ReferenceEquals(openStory?.Target, __instance)) Schedule();
            }
        }

        [HarmonyPatch]
        internal static class Playback
        {
            internal struct Before
            {
                internal bool Local;
                internal LoudspeakersMode Mode;
                internal string Station;
            }

            private static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var method in AccessTools.GetDeclaredMethods(typeof(SpeakerSystem)))
                    if (method.Name == "PlayThroughLoudspeakers" || method.Name == "StopLoudspeakers")
                        yield return method;
            }

            private static void Prefix(SpeakerSystem __instance, out Before __state)
            {
                __state = default(Before);
                var mixer = SoundMixer.Instance;
                if (mixer == null || mixer.CurrentSpeakers != __instance) return;
                __state.Local = true;
                __state.Mode = __instance.LoudspeakersMode;
                __state.Station = __instance.MusicStationName;
            }

            private static void Postfix(SpeakerSystem __instance, Before __state)
            {
                if (!__state.Local) return;
                var after = __instance.LoudspeakersMode;
                bool wasMusic = __state.Mode == LoudspeakersMode.Music;
                bool music = after == LoudspeakersMode.Music;
                if (wasMusic != music || (music && __state.Station != __instance.MusicStationName)) Schedule();

                // Native detector takeover overwrites Music without going
                // through StopLoudspeakers. Leave the detector in control.
                if (wasMusic && after == LoudspeakersMode.Detector &&
                    RadarDetectorAudio.Mode == DetectorMode.On && !string.IsNullOrEmpty(__state.Station))
                {
                    try
                    {
                        bool played = SoundMixer.TryPlayRadioStop(__instance, __state.Station);
                        Debug.Log("[WWRMenu] Detector took over music. Cutoff requested=" + played);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[WWRMenu] Cutoff unavailable: " + ex.Message);
                    }
                }
            }
        }

        private static void Postfix(RadioStory __instance, PlayerShip ___playerShip, int ___stage)
        {
            Forget();
            if ((___stage != 1 && ___stage != 2) || ___playerShip == null) return;
            openStory = new WeakReference(__instance);
            openStage = ___stage;
            if (___stage != 1) return;
            var slots = ___playerShip.GetEquipmentSlots("U-Boat Radar Detector");
            if (slots == null || !Array.Exists(slots, s => s != null && s.Item != null &&
                s.Item.GetComponent<RadarDetector>() != null)) return;
            if (FindChoice(__instance) < 0)
                Display(__instance, Math.Max(0, __instance.Decisions.Count - 1));
        }

        private static int FindChoice(RadioStory story)
        {
            for (int i = 0; i < story.Decisions.Count; i++)
                if (story.Decisions[i].LocalizationKey == Key) return i;
            return -1;
        }

        internal static void RefreshOpenChoice()
        {
            var story = openStory == null ? null : openStory.Target as RadioStory;
            if (story == null) return;
            int index = FindChoice(story);
            if (index < 0) return;
            Remove.Invoke(story, new object[] { story.Decisions[index] });
            Display(story, index);
        }

        private static void Display(RadioStory story, int index)
        {
            string text = "Radar detector audio: " + CommunityPatchSettings.Labels[(int)CommunityPatchSettings.Current];
            var choice = new Story.Decision(Key, text, "Select to cycle the four radar warning modes.",
                null, true, (Action)null, 0, null);
            Insert.Invoke(story, new object[] { index, choice });
            Updated.Invoke(story, null);
        }

        [HarmonyPatch(typeof(RadioStory), "OnDecisionSelected")]
        internal static class Cycle
        {
            private static bool Prefix(Story.Decision decision)
            {
                if (decision == null || decision.LocalizationKey != Key) return true;
                CommunityPatchSettings.Select(((int)CommunityPatchSettings.Current + 1) % CommunityPatchSettings.Labels.Length);
                return false;
            }
        }

        [HarmonyPatch(typeof(RadioStory), "OnStoryViewDisabled")]
        internal static class Hidden
        {
            private static void Prefix(RadioStory __instance)
            {
                if (ReferenceEquals(openStory?.Target, __instance)) Forget();
            }
        }

        [HarmonyPatch(typeof(RadioStory), "OnStopped")]
        internal static class Close
        {
            private static void Postfix(RadioStory __instance)
            {
                if (ReferenceEquals(openStory?.Target, __instance)) Forget();
            }
        }
    }
}
