using System;
using Cysharp.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DWS.Common.InjectionFramework;
using HarmonyLib;
using UBOAT.Game;
using UBOAT.Game.Core.Serialization;
using UBOAT.Game.Scene.Audio;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WorldWarRadioSpeakerFix
{
    [NonSerializedInGameState]
    public sealed class Loader : IUserMod
    {
        private const string PatchId = "worldwarradio.speaker-fix";

        public void OnLoaded()
        {
            var harmony = new Harmony(PatchId);
            try
            {
                if (SpeakerFix.Install(harmony))
                    Debug.Log("[WWRSpeakerFix] READY version=0.1.2 World War Radio 3342143865");
                else
                    Debug.Log("[WWRSpeakerFix] INACTIVE World War Radio assembly is absent");
            }
            catch (Exception ex)
            {
                harmony.UnpatchAll(PatchId);
                Debug.LogWarning("[WWRSpeakerFix] INACTIVE " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }

    [NonSerializedInGameState]
    internal static class SpeakerFix
    {
        private static FieldInfo pendingReset, gameSpeakers;
        private static FieldInfo musicSpeakers, baseMusicVolume, allAudioSources, fadeCoroutine, fadeInFactor;
        private static FieldInfo lastStation, stationLostTimestamp, lastClip, lastTrackTime, randomizeTrack;

        private static FieldInfo mixerRadio, mixerSpeakers, mixerEffects, currentSignal, lastSignal, noiseMultiplier;
        private static FieldInfo rangeRadio, initialized, receiverReady, nextCheck, manned;
        private static FieldInfo lastManned, lastUnmanned;
        private static MonoBehaviour rangeChecker;
        private static MonoBehaviour soundMixer;
        private static PlayerShipRadio liveRadio;
        private static SpeakerSystem liveSpeakers;
        private static DeepAudioSource[] liveMusic;
        private static string signalStation;
        private static bool hasTransmission;

        internal static bool Install(Harmony harmony)
        {
            var assembly = AccessTools.AllAssemblies().FirstOrDefault(a => a.GetName().Name == "3342143865");
            if (assembly == null) return false;

            var mixer = assembly.GetType("SoundMixer", true);
            var range = assembly.GetType("RadioRangeChecker", true);
            pendingReset = Field(mixer, "NeedsResetAfterLoad", typeof(bool));
            gameSpeakers = Field(typeof(SpeakerSystem), "speakers", typeof(DeepAudioSource[]));
            musicSpeakers = Field(mixer, "musicSpeakers", typeof(DeepAudioSource[]));
            baseMusicVolume = Field(mixer, "baseMusicVolume", typeof(Dictionary<DeepAudioSource, float>));
            allAudioSources = Field(mixer, "allAudioSources", typeof(List<AudioSource>));
            fadeCoroutine = Field(mixer, "fadeCoroutine", typeof(Coroutine));
            fadeInFactor = Field(mixer, "fadeInFactor", typeof(float));
            lastStation = Field(mixer, "lastStation", typeof(string));
            stationLostTimestamp = Field(mixer, "stationLostTimestamp", typeof(float));
            lastClip = Field(mixer, "lastClip", typeof(AudioClip));
            lastTrackTime = Field(mixer, "lastTrackTime", typeof(float));
            randomizeTrack = Field(mixer, "shouldRandomizeNextTrack", typeof(bool));

            mixerRadio = Field(mixer, "playerShipRadio", typeof(PlayerShipRadio));
            mixerSpeakers = Field(mixer, "speakerSystem", typeof(SpeakerSystem));
            mixerEffects = Field(mixer, "staticEffects", typeof(List<ISoundEffect>));
            currentSignal = Field(mixer, "currentSignal", typeof(float));
            lastSignal = Field(mixer, "lastKnownSignal", typeof(float));
            noiseMultiplier = Field(mixer, "musicNoiseMultiplier", typeof(float));
            rangeRadio = Field(range, "playerShipRadio", typeof(PlayerShipRadio));
            initialized = Field(range, "isRadioInitialized", typeof(bool));
            receiverReady = Field(range, "wasMannedLastFrame", typeof(bool));
            nextCheck = Field(range, "nextCheckTime", typeof(float));
            manned = Field(range, "StationIsManned", typeof(bool));
            lastManned = Field(range, "LastMannedTimestamp", typeof(float));
            lastUnmanned = Field(range, "LastUnmannedTimestamp", typeof(float));

            Prefix(harmony, mixer, "InitializeCoroutine", "BeforeMixerInitialize");
            Prefix(harmony, range, "Start", "BeforeRangeStart");
            Prefix(harmony, mixer, "StartStaticNoise", "BeforeStaticStart");
            Prefix(harmony, mixer, "UpdateSignalStrength", "BeforeSignalUpdate");
            return true;
        }

        private static FieldInfo Field(Type owner, string name, Type type)
        {
            var field = AccessTools.DeclaredField(owner, name);
            if (field == null || field.FieldType != type)
                throw new MissingFieldException(owner.FullName, name);
            return field;
        }

        private static void Prefix(Harmony harmony, Type owner, string original, string prefix)
        {
            var target = AccessTools.DeclaredMethod(owner, original, Type.EmptyTypes);
            if (target == null) throw new MissingMethodException(owner.FullName, original);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(SpeakerFix), prefix));
        }

        private static bool BeforeMixerInitialize(MonoBehaviour __instance, ref IEnumerator __result)
        {
            soundMixer = __instance;
            var listener = __instance.gameObject.AddComponent<SpeakerLifecycle>();
            __result = listener.Initialize();
            return false;
        }

        private static bool BeforeRangeStart(MonoBehaviour __instance)
        {
            rangeChecker = __instance;
            initialized.SetValue(__instance, false);
            return false;
        }

        internal static void Suspend()
        {
            if (soundMixer != null)
            {
                soundMixer.enabled = false;
                Silence((List<ISoundEffect>)mixerEffects.GetValue(soundMixer), true);
                mixerRadio.SetValue(soundMixer, null);
                mixerSpeakers.SetValue(soundMixer, null);
            }
            if (rangeChecker != null)
            {
                initialized.SetValue(rangeChecker, false);
                rangeRadio.SetValue(rangeChecker, null);
                manned.SetValue(null, false);
            }
            liveRadio = null;
            liveSpeakers = null;
            liveMusic = null;
            signalStation = null;
            hasTransmission = false;
        }

        internal static bool Bound
        {
            get { return liveRadio != null && liveSpeakers != null && rangeChecker != null; }
        }

        internal static bool TryBind(PlayerShip ship)
        {
            if (rangeChecker == null || soundMixer == null || ship == null || !ship.isActiveAndEnabled)
                return false;
            var radio = ship.GetDevice<PlayerShipRadio>();
            var speakers = ship.GetDevice<SpeakerSystem>();
            if (radio == null || speakers == null || radio.Interactable == null || radio.NearbyTransmissions == null)
                return false;
            var sources = (DeepAudioSource[])gameSpeakers.GetValue(speakers);
            if (sources == null || sources.Length == 0 || !Array.Exists(sources, source => source != null))
                return false;

            liveMusic = sources;
            RefreshPlayback(soundMixer);
            mixerRadio.SetValue(soundMixer, radio);
            mixerSpeakers.SetValue(soundMixer, speakers);
            currentSignal.SetValue(soundMixer, 1f);
            lastSignal.SetValue(soundMixer, 1f);
            noiseMultiplier.SetValue(soundMixer, 1f);
            rangeRadio.SetValue(rangeChecker, radio);
            receiverReady.SetValue(rangeChecker, false);
            nextCheck.SetValue(rangeChecker, Time.time);
            lastManned.SetValue(null, 0f);
            lastUnmanned.SetValue(null, 0f);
            initialized.SetValue(rangeChecker, true);
            liveRadio = radio;
            liveSpeakers = speakers;
            pendingReset.SetValue(null, true);
            soundMixer.enabled = true;
            Debug.Log("[WWRSpeakerFix] BOUND ship=" + ship.name + " radio=" + radio.GetInstanceID()
                + " speakers=" + speakers.GetInstanceID());
            return true;
        }

        private static void RefreshPlayback(MonoBehaviour mixer)
        {
            var fade = (Coroutine)fadeCoroutine.GetValue(mixer);
            if (fade != null) mixer.StopCoroutine(fade);
            fadeCoroutine.SetValue(mixer, null);
            fadeInFactor.SetValue(mixer, 1f);
            lastStation.SetValue(mixer, null);
            stationLostTimestamp.SetValue(mixer, -1f);
            lastClip.SetValue(mixer, null);
            lastTrackTime.SetValue(mixer, 0f);
            randomizeTrack.SetValue(mixer, false);

            var previous = (Dictionary<DeepAudioSource, float>)baseMusicVolume.GetValue(mixer);
            var volumes = new Dictionary<DeepAudioSource, float>();
            foreach (var speaker in liveMusic)
            {
                if (speaker == null) continue;
                float original;
                volumes[speaker] = previous.TryGetValue(speaker, out original) ? original : speaker.volume;
            }
            baseMusicVolume.SetValue(mixer, volumes);
            musicSpeakers.SetValue(mixer, liveMusic);
            var sources = (List<AudioSource>)allAudioSources.GetValue(mixer);
            sources.Clear();
            sources.AddRange(Object.FindObjectsOfType<AudioSource>());
        }

        private static void BeforeStaticStart(List<ISoundEffect> ___staticEffects)
        {
            Silence(___staticEffects, false);
        }

        private static void Silence(List<ISoundEffect> effects, bool stop)
        {
            foreach (var effect in effects)
            {
                if (effect == null || (effect is Object && (Object)effect == null) || !effect.valid) continue;
                effect.volume = 0f;
                if (stop) effect.Stop();
            }
        }

        private static bool BeforeSignalUpdate(PlayerShipRadio ___playerShipRadio, SpeakerSystem ___speakerSystem,
            ref float ___currentSignal, ref float ___lastKnownSignal)
        {
            string station = ___speakerSystem.LoudspeakersMode == LoudspeakersMode.Music
                ? ___speakerSystem.MusicStationName : null;
            if (signalStation != station || string.IsNullOrEmpty(station))
            {
                signalStation = station;
                hasTransmission = false;
                ___currentSignal = 1f;
                ___lastKnownSignal = 1f;
            }
            if (string.IsNullOrEmpty(station)) return false;

            if (___playerShipRadio.ReceiveRange <= 0f || ___playerShipRadio.ParentEntity.SandboxEntity == null)
            {
                hasTransmission = false;
                ___currentSignal = 1f;
                ___lastKnownSignal = 1f;
                return false;
            }

            if (!hasTransmission)
            {
                var transmissions = ___playerShipRadio.NearbyTransmissions;
                if (transmissions == null) return false;
                foreach (var transmission in transmissions)
                {
                    if (transmission == null || transmission.Source == null || transmission.Key != station ||
                        transmission.SignalStrength <= 0f) continue;
                    hasTransmission = true;
                    break;
                }
            }
            return hasTransmission;
        }
    }

    // Lives on WWR's persistent mixer object. Unity runs this coroutine while the mixer
    // component is disabled, so its Update cannot rebuild speakers against a departing boat.
    [NonSerializedInGameState]
    public sealed class SpeakerLifecycle : MonoBehaviour
    {
        private SavesManager saves;
        private PlayerShipProxy proxy;
        private PlayerShip boundShip;
        private bool pending;

        internal IEnumerator Initialize()
        {
            Invalidate();
            while (saves == null)
            {
                saves = ScriptableObjectSingleton.LoadSingleton<SavesManager>();
                if (saves == null) yield return new WaitForSecondsRealtime(0.5f);
            }
            saves.LoadingStarted += Invalidate;
            saves.Loaded += OnLoaded;
            // Wall-clock time keeps the fallback inexpensive even at high time compression.
            var interval = new WaitForSecondsRealtime(1f);
            while (true)
            {
                yield return interval;
                CheckReferences();
            }
        }

        private void OnLoaded(Queue<Action> actions)
        {
            Invalidate();
        }

        private UniTaskVoid OnShipChanged(PlayerShipChangeEvent change)
        {
            Invalidate();
            return default(UniTaskVoid);
        }

        private void OnEquipmentChanged(Equipment equipment)
        {
            if (equipment is PlayerShipRadio || equipment is SpeakerSystem)
                Invalidate();
        }

        // A destroyed Unity object can disappear without raising an equipment event.
        private void CheckReferences()
        {
            if (!pending && (proxy == null || boundShip == null || !boundShip.isActiveAndEnabled ||
                !SpeakerFix.Bound || proxy.CurrentShip != boundShip))
                Invalidate();
        }

        private void Invalidate()
        {
            if (pending) return;
            pending = true;
            DetachShip();
            SpeakerFix.Suspend();
            StartCoroutine(BindWhenReady());
        }

        private IEnumerator BindWhenReady()
        {
            // Defer until load callbacks and equipment changes finish, including same-hull reloads.
            yield return null;
            var retry = new WaitForSecondsRealtime(0.25f);
            while (true)
            {
                if (proxy == null)
                {
                    proxy = Object.FindObjectOfType<PlayerShipProxy>();
                    if (proxy != null) proxy.AddChangeCallback(OnShipChanged);
                }
                if (saves != null && !saves.IsLoading && proxy != null)
                {
                    var ship = proxy.CurrentShip;
                    if (SpeakerFix.TryBind(ship))
                    {
                        boundShip = ship;
                        ship.EquipmentAdded += OnEquipmentChanged;
                        ship.EquipmentRemoved += OnEquipmentChanged;
                        pending = false;
                        yield break;
                    }
                }
                yield return retry;
            }
        }

        private void DetachShip()
        {
            if (boundShip != null)
            {
                boundShip.EquipmentAdded -= OnEquipmentChanged;
                boundShip.EquipmentRemoved -= OnEquipmentChanged;
            }
            boundShip = null;
        }

        private void OnDestroy()
        {
            DetachShip();
            if (proxy != null) proxy.RemoveChangeCallback(OnShipChanged);
            if (saves != null)
            {
                saves.LoadingStarted -= Invalidate;
                saves.Loaded -= OnLoaded;
            }
        }
    }
}
