using HarmonyLib;
using UBOAT.Game.Sandbox;
using UBOAT.Game.Sandbox.Messages;
using UBOAT.Game.Scene.Tasks;
using WorldWarRadioSpeakerFix;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;
using UnityEngine;

namespace ModifySpeakerSystem
{
    // A replacement stops the previous transmission inside StartTransmission.
    // Capture the listener before that stop and commit only after the start succeeds.
    [HarmonyPatch(typeof(SandboxEntity), "StartTransmission", new[] { typeof(RadioTransmission) })]
    internal static class PlaylistHandoff
    {
        private static readonly System.Reflection.FieldInfo SilentController =
            AccessTools.Field(typeof(SpeakerSystem), "silentRunningController");
        private static SpeakerSystem waiting;
        private static RadioTransmission successor;

        internal static void Clear()
        {
            waiting = null;
            successor = null;
        }

        internal static void CancelFor(SpeakerSystem speaker)
        {
            if (waiting == speaker) Clear();
        }

        private static bool IsPlaylist(RadioTransmission t)
        {
            System.DateTime ignored;
            return t != null && t.Type == RadioTransmissionType.RadioStation &&
                !string.IsNullOrEmpty(t.Key) && t.Tracks != null &&
                System.Array.Exists(t.Tracks, path => !string.IsNullOrEmpty(path) &&
                    path.TrimStart('/').StartsWith("Radio/", System.StringComparison.OrdinalIgnoreCase)) &&
                !WWRERMCompatibility.BroadcastTimer.TryGetBroadcastDate(t.Key, t.Tracks, out ignored);
        }

        private static bool Allowed(SpeakerSystem speaker)
        {
            var ship = speaker.ParentEntity as PlayerShip;
            var silent = SilentController?.GetValue(null) as ISilentRunningController;
            return ship != null && !ship.Alarmed && ship.Depth < 12f &&
                silent != null && !silent.IsSilentRunningEnabled &&
                !WorldWarRadio.RadarDetectorAudio.HasSpeakerPriority;
        }

        private static void Prefix(SandboxEntity __instance, RadioTransmission __0, out SpeakerSystem __state)
        {
            __state = null;
            var speaker = SpeakerFix.CurrentSpeakers;
            if (speaker == null || speaker.LoudspeakersMode != LoudspeakersMode.Music) return;
            var old = __instance.Transmission;
            if (old == null || !ReferenceEquals(old.Source, __instance) || old.Key != speaker.MusicStationName ||
                __0 == null || old.Key == __0.Key || !IsPlaylist(old) || !IsPlaylist(__0) ||
                !SpeakerFix.CurrentRadio.NearbyTransmissions.Contains(old) || !Allowed(speaker)) return;
            __state = speaker;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SandboxEntity __instance, RadioTransmission __0, bool __result, SpeakerSystem __state)
        {
            if (!__result || __state == null || __state != SpeakerFix.CurrentSpeakers ||
                __state.LoudspeakersMode != LoudspeakersMode.Disabled ||
                !ReferenceEquals(__instance.Transmission, __0) || !ReferenceEquals(__0.Source, __instance)) return;
            waiting = __state;
            successor = __0;
            Debug.Log("[WWRHandoff] Awaiting reception of " + __0.Key);
        }

        internal static void AfterReception(PlayerShipRadio radio)
        {
            if (successor == null || radio != SpeakerFix.CurrentRadio) return;
            var next = successor;
            var speaker = waiting;
            // Consume the request once. A later trip into range must not switch the radio on.
            Clear();
            if (speaker == null || speaker != SpeakerFix.CurrentSpeakers || !Allowed(speaker) ||
                speaker.LoudspeakersMode != LoudspeakersMode.Disabled || next.Source == null ||
                !ReferenceEquals(next.Source.Transmission, next) || next.RemainingTransmissionDuration <= 0f ||
                next.SignalStrength <= 0f || radio.ReceiveRange <= 0f || (float)radio.Performance < 0.1f ||
                radio.Interactable == null || radio.Interactable.InteractingCharacters.Count == 0 ||
                !radio.NearbyTransmissions.Contains(next))
            {
                Debug.Log("[WWRHandoff] Skipped unavailable or interrupted playlist " + next.Key);
                return;
            }
            speaker.PlayThroughLoudspeakers(next.Key, next.Tracks, LoudspeakersMode.Music);
            Debug.Log("[WWRHandoff] Requested " + next.Key);
        }
    }

    // Wait for the game's own scan to finish adding and pruning stations.
    [HarmonyPatch(typeof(PlayerShipRadio), "LowFrequencyUpdate")]
    internal static class ReceptionComplete
    {
        private static void Postfix(PlayerShipRadio __instance) { PlaylistHandoff.AfterReception(__instance); }
    }

    // Remember interrupted WWR stations and dated ERM-A audio broadcasts on this boat.
    [HarmonyPatch(typeof(SpeakerSystem), "StopLoudspeakers")]
    internal static class DiveResume
    {
        private static SpeakerSystem pendingSpeaker;
        private static string pendingStation;
        private static bool pendingBroadcast;

        internal static void Clear()
        {
            PlaylistHandoff.Clear();
            pendingSpeaker = null;
            pendingStation = null;
            pendingBroadcast = false;
        }

        internal static void CancelFor(SpeakerSystem speaker)
        {
            PlaylistHandoff.CancelFor(speaker);
            if (pendingSpeaker == speaker) Clear();
        }

        private static void Prefix(SpeakerSystem __instance, ref bool tryToResume)
        {
            if (!tryToResume)
            {
                CancelFor(__instance);
                return;
            }
            if (__instance.LoudspeakersMode != LoudspeakersMode.Music) return;
            CancelFor(__instance);
            bool broadcast = IsErmaBroadcast(__instance);
            if (!broadcast && !IsWwrMusic(__instance)) return;
            pendingBroadcast = broadcast;
            string station = __instance.MusicStationName;
            pendingSpeaker = __instance;
            pendingStation = station;
            tryToResume = false;
            Debug.Log("[WWRReconnect] " + ((__instance.ParentEntity as PlayerShip)?.Alarmed == true ? "Alarm interrupted " : "Dive interrupted ") + station);
        }

        internal static bool CanResume(SpeakerSystem speaker)
        {
            return IsWwrMusic(speaker) || IsErmaBroadcast(speaker);
        }

        internal static bool IsErmaBroadcast(SpeakerSystem speaker)
        {
            System.DateTime date;
            return WWRERMCompatibility.BroadcastTimer.TryGetBroadcastDate(speaker.MusicStationName, speaker.Tracks, out date);
        }

        private static bool IsWwrMusic(SpeakerSystem speaker)
        {
            var tracks = speaker.Tracks;
            return !string.IsNullOrEmpty(speaker.MusicStationName) && tracks != null &&
                System.Array.Exists(tracks, t => !string.IsNullOrEmpty(t) &&
                    t.TrimStart('/').StartsWith("Radio/", System.StringComparison.OrdinalIgnoreCase));
        }

        internal static void TryResume(PlayerShipRadio radio)
        {
            if (pendingSpeaker == null || pendingSpeaker.ParentEntity != radio.ParentEntity) return;
            var ship = radio.ParentEntity as PlayerShip;
            if (ship == null || ship.Depth >= 12f || ship.Alarmed ||
                pendingSpeaker.LoudspeakersMode != LoudspeakersMode.Disabled) return;
            if (ship.TargetDepth != 0f && ship.DepthPreset != DepthPreset.Surface &&
                ship.DepthPreset != DepthPreset.Periscope && ship.DepthPreset != DepthPreset.HydrophoneCheck) return;
            var station = radio.NearbyTransmissions.Find(t => t != null && t.Key == pendingStation &&
                t.Type == UBOAT.Game.Sandbox.Messages.RadioTransmissionType.RadioStation &&
                t.Tracks != null && t.Tracks.Length > 0);
            if (station == null) return;
            if (pendingBroadcast && (station.RemainingTransmissionDuration <= 0f || station.Source == null ||
                !ReferenceEquals(station.Source.Transmission, station)))
            {
                // A station scan may still contain an entry the transmitter has already retired.
                Clear();
                return;
            }
            var speaker = pendingSpeaker;
            Clear();
            speaker.PlayThroughLoudspeakers(station.Key, station.Tracks, LoudspeakersMode.Music);
            Debug.Log("[WWRReconnect] Resumed " + station.Key);
        }
    }

    [HarmonyPatch(typeof(SpeakerSystem), "PlayThroughLoudspeakers", new[] { typeof(string), typeof(string[]), typeof(LoudspeakersMode) })]
    internal static class CancelPendingOnPlay
    {
        private static void Prefix(SpeakerSystem __instance, LoudspeakersMode __2)
        {
            DiveResume.CancelFor(__instance);
            if (__2 == LoudspeakersMode.Music) SpeakerLifecycle.OnMusicRequest(__instance);
        }
    }

    [HarmonyPatch(typeof(SpeakerSystem), "SilentRunningController_SilentRunningStateChanged")]
    internal static class CancelPendingOnSilentRunning
    {
        private static void Prefix(SpeakerSystem __instance) { DiveResume.CancelFor(__instance); }
    }

    [HarmonyPatch(typeof(SpeakerSystem), "PlayerShipProxy_AlarmStarted")]
    internal static class AlarmInterrupt
    {
        private static bool Prefix(SpeakerSystem __instance)
        {
            PlaylistHandoff.CancelFor(__instance);
            if (__instance.LoudspeakersMode == LoudspeakersMode.Music && DiveResume.IsErmaBroadcast(__instance))
                __instance.StopLoudspeakers(true);
            // Preserve WWR's existing alarm handling for all other audio.
            return false;
        }
    }
}
