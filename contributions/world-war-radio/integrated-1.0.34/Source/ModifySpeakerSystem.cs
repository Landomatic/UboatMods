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

        private static string SpeakerBlocker(SpeakerSystem speaker)
        {
            var ship = speaker.ParentEntity as PlayerShip;
            var silent = SilentController?.GetValue(null) as ISilentRunningController;
            if (ship == null) return "speaker has no player ship";
            if (ship.Alarmed) return "boat is in alarm";
            if (!(ship.Depth < 12f)) return "boat depth is " + ship.Depth + " m";
            if (silent == null) return "silent-running controller is unavailable";
            if (silent.IsSilentRunningEnabled) return "silent running is active";
            if (WorldWarRadio.RadarDetectorAudio.HasSpeakerPriority) return "radar has speaker priority";
            return null;
        }

        private static void Prefix(SandboxEntity __instance, RadioTransmission __0, out SpeakerSystem __state)
        {
            __state = null;
            var speaker = SpeakerFix.CurrentSpeakers;
            var old = __instance.Transmission;

            string blocker;
            if (speaker == null) blocker = "no bound speaker";
            else if (speaker.LoudspeakersMode != LoudspeakersMode.Music) blocker = "speaker mode is " + speaker.LoudspeakersMode;
            else if (old == null) blocker = "transmitter has no current broadcast";
            else if (!ReferenceEquals(old.Source, __instance)) blocker = "old broadcast source differs from transmitter";
            else if (old.Key != speaker.MusicStationName) blocker = "speaker is tuned to " + (speaker.MusicStationName ?? "<none>");
            else if (__0 == null) blocker = "replacement broadcast is missing";
            else if (old.Key == __0.Key) blocker = "broadcast key did not change";
            else if (!IsPlaylist(old)) blocker = "old broadcast is outside WWR playlist handoff";
            else if (!IsPlaylist(__0)) blocker = "replacement is outside WWR playlist handoff";
            else if (!SpeakerFix.CurrentRadio.NearbyTransmissions.Contains(old)) blocker = "old broadcast is absent from nearby stations";
            else blocker = SpeakerBlocker(speaker);

            if (blocker != null)
            {
                // Log scheduled replacements and a possible Berlin start after the old broadcast was already removed.
                if ((old != null && old.Key != __0?.Key && (IsPlaylist(old) || IsPlaylist(__0))) ||
                    (old == null && __0?.Key?.StartsWith("Berlin", System.StringComparison.OrdinalIgnoreCase) == true &&
                        speaker?.MusicStationName?.StartsWith("Berlin", System.StringComparison.OrdinalIgnoreCase) == true))
                {
                    Debug.Log("[WWRHandoff] Capture blocked: " + blocker +
                        " | " + (old?.Key ?? "<none>") + " -> " + (__0?.Key ?? "<none>"));
                }
                return;
            }
            __state = speaker;
            Debug.Log("[WWRHandoff] Captured " + old.Key + " -> " + __0.Key);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SandboxEntity __instance, RadioTransmission __0, bool __result, SpeakerSystem __state)
        {
            if (__state == null) return;

            string blocker = null;
            if (!__result) blocker = "game declined to start the new broadcast";
            else if (__state != SpeakerFix.CurrentSpeakers) blocker = "bound speaker changed";
            else if (__state.LoudspeakersMode != LoudspeakersMode.Disabled) blocker = "speaker mode is " + __state.LoudspeakersMode;
            else if (!ReferenceEquals(__instance.Transmission, __0)) blocker = "replacement is not the transmitter's current broadcast";
            else if (!ReferenceEquals(__0.Source, __instance)) blocker = "replacement source differs from transmitter";
            if (blocker != null)
            {
                Debug.Log("[WWRHandoff] Queue blocked: " + blocker + " | " + __0.Key);
                return;
            }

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

            string blocker;
            if (speaker == null || speaker != SpeakerFix.CurrentSpeakers) blocker = "bound speaker changed";
            else blocker = SpeakerBlocker(speaker);

            if (blocker == null)
            {
                if (speaker.LoudspeakersMode != LoudspeakersMode.Disabled) blocker = "speaker mode is " + speaker.LoudspeakersMode;
                else if (next.Source == null) blocker = "replacement has no transmitter";
                else if (!ReferenceEquals(next.Source.Transmission, next)) blocker = "replacement is no longer current";
                else if (next.RemainingTransmissionDuration <= 0f) blocker = "replacement broadcast expired";
                else if (next.SignalStrength <= 0f) blocker = "replacement signal has no strength";
                else if (radio.ReceiveRange <= 0f) blocker = "radio receive range is zero";
                else if ((float)radio.Performance < 0.1f) blocker = "radio performance is " + (float)radio.Performance;
                else if (radio.Interactable == null) blocker = "radio station cannot be crewed";
                else if (radio.Interactable.InteractingCharacters.Count == 0) blocker = "radio station is unmanned";
                else if (!radio.NearbyTransmissions.Contains(next)) blocker = "replacement is absent from nearby stations after scan";
            }

            if (blocker != null)
            {
                Debug.Log("[WWRHandoff] Reception blocked: " + blocker + " | " + next.Key);
                return;
            }
            speaker.PlayThroughLoudspeakers(next.Key, next.Tracks, LoudspeakersMode.Music);
            Debug.Log("[WWRHandoff] Requested " + next.Key + " | speaker mode=" +
                speaker.LoudspeakersMode + " tuned=" + (speaker.MusicStationName ?? "<none>"));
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
            CaptureRandomStartForTrackRequest.Cancel(__instance);
            // Direct music clips have no station or playlist for vanilla to reconnect.
            if (__instance.LoudspeakersMode == LoudspeakersMode.Music &&
                string.IsNullOrEmpty(__instance.MusicStationName) && __instance.Tracks == null)
                tryToResume = false;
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

    [HarmonyPatch(typeof(SpeakerSystem), "PlayThroughLoudspeakers", new[] { typeof(AudioClip), typeof(LoudspeakersMode) })]
    internal static class DirectMusicTakeover
    {
        private static void Postfix(SpeakerSystem __instance, AudioClip __0, LoudspeakersMode __1)
        {
            if (__1 != LoudspeakersMode.Music || __0 == null ||
                __instance.LoudspeakersMode != LoudspeakersMode.Music ||
                !string.IsNullOrEmpty(__instance.MusicStationName) || __instance.Tracks != null) return;
            DiveResume.CancelFor(__instance);
            CaptureRandomStartForTrackRequest.Cancel(__instance);
            var mixer = SoundMixer.Instance;
            if (mixer != null) mixer.ReleaseStation(__instance);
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
