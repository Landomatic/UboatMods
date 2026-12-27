// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Reflection;
using UBOAT.Game.UI;
using HarmonyLib;
using UBOAT.Game.Core;
using UBOAT.Game.Core.Time;
using UBOAT.Game.Scene;
using UBOAT.Game.Scene.Audio;
using UBOAT.Game.Scene.Camera;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;
using UBOAT.Game.Scene.Tasks;
using UBOAT.Game.Sandbox;
using UnityEngine;

namespace WorldWarRadio
{
    internal enum DetectorMode { On, Off, OnAttenuation, SingleChirpAttenuation }

    [HarmonyPatch(typeof(RadarDetector), "PlayPing")]
    internal static class RadarDetectorAudio
    {
        // On: game default. Off: text only. OnAttenuation: quieter radio with every chirp.
        // SingleChirpAttenuation: quieter radio with one chirp per newly tracked contact.
        internal const DetectorMode DefaultMode = DetectorMode.On;
        internal static DetectorMode Mode { get { return CommunityPatchSettings.Current; } }

        // Use the same initialized report log as the game's HUD.
        private static readonly FieldInfo ReportLog = AccessTools.Field(typeof(ReportLogUI), "reportLogController");
        private static readonly FieldInfo NotificationBar = AccessTools.Field(typeof(PlayerShip), "notificationBarUI");
        private static RadarDetector activeDetector;
        private static ListeningRoom room;
        private static IList contacts;
        private static readonly FieldInfo SpeakerArray = AccessTools.Field(typeof(SpeakerSystem), "speakers");
        private static readonly FieldInfo ContactEntity = AccessTools.Field(
            AccessTools.Inner(typeof(RadarDetector), "TrackedContact"), "SandboxEntity");
        private static readonly Dictionary<DeepAudioSource, Transform> hullEmitters = new Dictionary<DeepAudioSource, Transform>();
        private static readonly List<ISoundEffect> playing = new List<ISoundEffect>();
        private static bool wasReceiving;
        private static int cleanupFrames;
        private static float checkAt;
        internal static string Tooltip() { return RadarSignals.Tooltip(activeDetector); }
        private struct Warning
        {
            internal object Contact;
            internal float Strength;
            internal float DetectedAt;
            internal GameTime Clock;
        }
        private static readonly Queue<Warning> waiting = new Queue<Warning>();
        private static object dueContact;
        private static MainCamera camera;
        private static ISoundEffectsDatabase effects;
        private static bool playingOnMap;

        private static bool reported;
        private static float lastNotice = float.NegativeInfinity;

        private static bool ReportDetection(GameTime clock)
        {
            if (clock == null) return false;
            var log = ReportLog?.GetValue(null) as IReportLogController;
            var bar = NotificationBar?.GetValue(null) as INotificationBarUI;
            if (log == null || bar == null) return false;
            // ReportLogUI shortens character names. Keep the full system sender.
            const string message = "Radio Room: Radar signal detected.";
            log.AddEntry(new ReportLogEntry(clock.CurrentDateTime, null,
                LocalizedString.CreateUnlocalized(message)));
            bar.Open(null, message, null);
            return true;
        }

        private static void Deliver(Warning warning)
        {
            if (!RadarSignals.Present(warning.Contact)) return;
            PlayWarning(warning.Strength);
            // Group by detection time, even when playback waits for earlier chirps.
            if (warning.DetectedAt - lastNotice >= 1f && ReportDetection(warning.Clock))
                lastNotice = warning.DetectedAt;
        }

        internal static bool HasSpeakerPriority
        {
            get { return Mode == DetectorMode.On && Receiving; }
        }

        private static bool Receiving
        {
            get
            {
                return activeDetector != null && activeDetector.isActiveAndEnabled && activeDetector.DisableFlags == 0
                    && contacts != null && contacts.Count > 0 && RadarSignals.Count > 0
                    && (room == null || (room.DisableFlags == 0 && room.Performance.Value > 0f));
            }
        }

        private static void Observe(RadarDetector detector, IList tracked)
        {
            if (activeDetector != detector)
            {
                Reset();
                activeDetector = detector;
                room = detector.ParentEntity.GetDevice<ListeningRoom>();
            }
            contacts = tracked;
            RadarSignals.Refresh(tracked);
        }

        private static void StopPing()
        {
            foreach (var sound in playing)
                if (sound.valid && sound.isPlaying) sound.Stop();
            playing.Clear();
        }

        private static void ClearWarnings()
        {
            StopPing();
            waiting.Clear();
            lastNotice = float.NegativeInfinity;
            dueContact = null;
            RadarSignals.Rearm();
        }

        internal static void Reset()
        {
            RadarContactIndicator.Show(0);
            RadarSignals.Reset();
            wasReceiving = false;
            cleanupFrames = 0;
            ClearWarnings();
            foreach (var emitter in hullEmitters.Values)
                if (emitter != null) Object.Destroy(emitter.gameObject);
            hullEmitters.Clear();
            effects = null;
            camera = null;
            activeDetector = null;
            contacts = null;
            room = null;
            reported = false;
        }

        internal static void ModeChanged()
        {
            ClearWarnings();
            RadarSignals.Dirty = true;
            ScheduleCleanup();
            reported = false;
            var mixer = SoundMixer.Instance;
            if (mixer != null) StopDetectorSpeakers(mixer.CurrentSpeakers);
        }

        private static void StopDetectorSpeakers(SpeakerSystem speakers)
        {
            if (speakers != null && speakers.LoudspeakersMode == LoudspeakersMode.Detector)
                speakers.StopLoudspeakers(false);
        }

        private static void ScheduleCleanup()
        {
            cleanupFrames = 4;
            checkAt = Time.unscaledTime + 0.75f;
        }

        // The game can leave a looping detector sample on an already disabled
        // speaker. Inspect only that ship's native outputs, for a bounded window.
        private static void Cleanup(SpeakerSystem system)
        {
            if (cleanupFrames <= 0 || system == null) return;
            if (cleanupFrames == 1 && Time.unscaledTime < checkAt) return;
            --cleanupFrames;
            if (system.LoudspeakersMode != LoudspeakersMode.Disabled) return;
            var sources = SpeakerArray.GetValue(system) as DeepAudioSource[];
            if (sources == null) return;
            foreach (var source in sources)
            {
                if (source == null || source.clip == null ||
                    !source.clip.name.StartsWith("Radar Detector ", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (source.isPlaying || source.loop) source.Stop();
                source.loop = false;
            }
        }

        [HarmonyPatch(typeof(SpeakerSystem), "StopLoudspeakers", new[] {typeof(bool)})]
        internal static class NativeStop
        {
            private static void Prefix(SpeakerSystem __instance)
            {
                if (__instance.LoudspeakersMode == LoudspeakersMode.Detector &&
                    __instance.ParentEntity is PlayerShip) ScheduleCleanup();
            }
        }

        private static void PlayWarning(float strength)
        {
            if (effects == null || camera == null) return;
            playingOnMap = camera.CurrentMode == CameraMode.Map;
            if (playingOnMap)
            {
                var ping = effects.GetClip("Radar Detector Ping", false);
                if (ping == null || !ping.valid) return;
                ping.spatialBlend = 0f;
                ping.volume = strength * 0.05f;
                StartPing(ping);
                return;
            }

            var system = activeDetector.ParentEntity.GetDevice<SpeakerSystem>();
            var speakers = system == null ? null : SpeakerArray.GetValue(system) as DeepAudioSource[];
            if (speakers == null) return;
            foreach (var speaker in speakers)
            {
                if (speaker == null || !speaker.isActiveAndEnabled) continue;
                Transform emitter;
                if (!hullEmitters.TryGetValue(speaker, out emitter) || emitter == null)
                {
                    // GetClip can reuse a source on its target. A child keeps BBC's source independent.
                    emitter = new GameObject("WWR Detector Speaker").transform;
                    emitter.SetParent(speaker.transform, false);
                    hullEmitters[speaker] = emitter;
                }
                var ping = effects.GetClip("Radar Detector Ping", emitter, false);
                if (ping == null || !ping.valid) continue;
                ping.outputAudioMixerGroup = speaker.outputAudioMixerGroup;
                ping.spatialBlend = 1f;
                ping.rolloffMode = speaker.rolloffMode;
                ping.minDistance = speaker.minDistance;
                ping.maxDistance = speaker.maxDistance;
                ping.dopplerLevel = 0f;
                if (speaker.Compartment != null) ping.OverrideCompartment(speaker.Compartment.gameObject);
                StartPing(ping);
            }
        }

        private static void StartPing(ISoundEffect ping)
        {
            // GetClip initializes the hull clip's own gain. Map gain already
            // includes native range falloff. Scale each warning exactly once.
            ping.volume *= CommunityPatchSettings.ChirpVolume(Mode);
            ping.loop = false;
            ping.Play();
            playing.Add(ping);
        }

        internal static void UpdatePlayback(SpeakerSystem speakers)
        {
            bool receiving = Receiving;
            bool lost = wasReceiving && !receiving;
            RadarContactIndicator.Show(receiving ? RadarSignals.Count : 0);
            if (lost) ScheduleCleanup();
            wasReceiving = receiving;
            if (!receiving)
            {
                if (lost || playing.Count != 0 || waiting.Count != 0) ClearWarnings();
                reported = false;
            }
            else
            {
                if (camera != null && playing.Count > 0 && playingOnMap != (camera.CurrentMode == CameraMode.Map))
                    StopPing();
                playing.RemoveAll(sound => !sound.valid || !sound.isPlaying);
                while (playing.Count == 0 && waiting.Count > 0)
                {
                    var warning = waiting.Dequeue();
                    Deliver(warning);
                }
            }

            // A vanilla hull warning owns the speaker system until explicitly released.
            if (Mode != DetectorMode.On || (activeDetector != null && !receiving))
                StopDetectorSpeakers(speakers);
            Cleanup(speakers);
        }

        internal static float RadioGain(SpeakerSystem speakers)
        {
            if (!Receiving || speakers.ParentEntity != activeDetector.ParentEntity ||
                speakers.LoudspeakersMode != LoudspeakersMode.Music) return 1f;
            if (Mode == DetectorMode.OnAttenuation) return CommunityPatchSettings.MusicRetained(Mode);
            if (Mode == DetectorMode.SingleChirpAttenuation)
            {
                foreach (var effect in playing)
                    if (effect.valid && effect.isPlaying) return CommunityPatchSettings.MusicRetained(Mode);
            }
            return 1f;
        }

        private static bool Prefix(RadarDetector __instance, IList ___trackedContacts, GameTime ___gameTime,
            MainCamera ___mainCamera, ISoundEffectsDatabase ___soundEffectDatabase, float __0)
        {
            if (!(__instance.ParentEntity is PlayerShip)) return true;
            Observe(__instance, ___trackedContacts);
            if (Mode == DetectorMode.On) return true;
            if (!Receiving) return false;
            if (Mode == DetectorMode.Off)
            {
                if (!reported) reported = ReportDetection(___gameTime);
                return false;
            }

            camera = ___mainCamera;
            effects = ___soundEffectDatabase;
            if (Mode == DetectorMode.SingleChirpAttenuation)
            {
                if (!RadarSignals.Claim(dueContact)) { dueContact = null; return false; }
                waiting.Enqueue(new Warning { Contact = dueContact, Strength = __0,
                    DetectedAt = Time.unscaledTime, Clock = ___gameTime });
                dueContact = null;
            }
            else
            {
                StopPing();
                PlayWarning(__0);
            }
            return false;
        }

        // UBOAT initializes NextPingTime to zero for each new contact and advances it
        // after PlayPing. Skip only the sound call on repeats; always run the timer update.
        [HarmonyPatch(typeof(RadarDetector), "DoUpdatePings")]
        internal static class SingleChirp
        {


            private static bool AllowPing(RadarDetector detector, SandboxEntity entity)
            {
                if (!(detector.ParentEntity is PlayerShip)) return true;
                if (Mode != DetectorMode.SingleChirpAttenuation) return true;
                dueContact = RadarSignals.Key(entity);
                return dueContact != null;
            }

            private static void Prefix(RadarDetector __instance, IList ___trackedContacts)
            {
                if (__instance.ParentEntity is PlayerShip) Observe(__instance, ___trackedContacts);
            }

            private static void Changed() { RadarSignals.Dirty = true; }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
                ILGenerator generator)
            {
                var code = new List<CodeInstruction>(instructions);
                var play = AccessTools.Method(typeof(RadarDetector), "PlayPing", new[] { typeof(float) });
                int call = code.FindIndex(i => i.Calls(play));
                var contactType = AccessTools.Inner(typeof(RadarDetector), "TrackedContact");
                var timer = contactType == null ? null : AccessTools.Field(contactType, "NextPingTime");
                int read = code.FindIndex(i => timer != null && i.opcode == OpCodes.Ldfld && Equals(i.operand, timer));
                if (ContactEntity == null || call < 2 || call + 1 >= code.Count || code[call - 2].opcode != OpCodes.Ldarg_0 ||
                    read < 1 || read >= call || !code[read - 1].IsLdloc() ||
                    code.FindLastIndex(i => i.Calls(play)) != call)
                {
                    UnityEngine.Debug.LogWarning("[WorldWarRadio] Unknown detector ping layout; single chirps unavailable.");
                    return code;
                }
                // Native pruning can clear one of two observations in place
                // without changing trackedContacts.Count.
                for (int i = code.Count - 1; i >= 0; --i)
                {
                    if (code[i].opcode != OpCodes.Stfld || !(code[i].operand is FieldInfo field) ||
                        field.DeclaringType != contactType ||
                        (field.Name != "DirectObservation" && field.Name != "GroupObservation")) continue;
                    code.Insert(i + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SingleChirp), "Changed")));
                    if (i < call) ++call;
                    if (i < read) ++read;
                }
                var after = generator.DefineLabel();
                code[call + 1].labels.Add(after);
                var guard = new CodeInstruction(OpCodes.Ldarg_0);
                guard.labels.AddRange(code[call - 2].labels);
                code[call - 2].labels.Clear();
                code.InsertRange(call - 2, new[] {
                    guard,
                    new CodeInstruction(code[read - 1].opcode, code[read - 1].operand),
                    new CodeInstruction(OpCodes.Ldfld, ContactEntity),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SingleChirp), "AllowPing")),
                    new CodeInstruction(OpCodes.Brfalse, after)
                });
                return code;
            }
        }

        [HarmonyPatch(typeof(RadarDetector), "DoUpdatePings")]
        internal static class ContactEnded
        {
            private static void Postfix(RadarDetector __instance, IList ___trackedContacts)
            {
                if (__instance.ParentEntity is PlayerShip)
                    Observe(__instance, ___trackedContacts);
            }
        }
    }
}
