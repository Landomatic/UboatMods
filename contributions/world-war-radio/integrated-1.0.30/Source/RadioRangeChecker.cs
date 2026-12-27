using System.Collections;
using System;
using HarmonyLib;
using UnityEngine;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;

public class RadioRangeChecker : MonoBehaviour
{
    private PlayerShipRadio playerShipRadio;
    private bool isRadioInitialized = false;

    private float checkInterval = 5f;
    private float nextCheckTime = 0f;

    public static bool StationIsManned;
    private bool receiverWasReady;
    private static readonly Func<PlayerShipRadio, float> RefreshReception =
        (Func<PlayerShipRadio, float>)Delegate.CreateDelegate(typeof(Func<PlayerShipRadio, float>),
            AccessTools.DeclaredMethod(typeof(PlayerShipRadio), "LowFrequencyUpdate"));

    void Start()
    {
        StartCoroutine(InitializePlayerShipRadioCoroutine());
    }

    void Update()
    {
        if (!isRadioInitialized)
            return;

        StationIsManned = IsRadioManned();
        // Match the native scan prerequisites before treating an absent station as out of range.
        bool ready = StationIsManned && playerShipRadio.ReceiveRange > 0f
            && (float)playerShipRadio.Performance >= 0.1f && playerShipRadio.ParentEntity.SandboxEntity != null;
        if (!ready)
        {
            receiverWasReady = false;
            return;
        }

        if (!receiverWasReady)
        {
            receiverWasReady = true;
            RefreshReception(playerShipRadio);
            nextCheckTime = Time.time;
            Debug.Log("[WorldWarRadio] Radio seat ready, refreshed reception. Nearby transmissions="
                + playerShipRadio.NearbyTransmissions.Count);
        }

        ModifySpeakerSystem.DiveResume.TryResume(playerShipRadio);

        if (Time.time >= nextCheckTime)
        {
            nextCheckTime = Time.time + checkInterval;
            CheckRadioTransmissionRange();
        }
    }

    private IEnumerator InitializePlayerShipRadioCoroutine()
    {
        while (!isRadioInitialized)
        {
            playerShipRadio = FindObjectOfType<PlayerShipRadio>();

            if (playerShipRadio != null)
            {
                isRadioInitialized = true;
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }
        }
    }

    private void CheckRadioTransmissionRange()
    {
        if (playerShipRadio == null)
            return;

        SpeakerSystem speakerSystem = playerShipRadio.ParentEntity.GetDevice<SpeakerSystem>();
        if (speakerSystem == null)
            return;

        if (speakerSystem.LoudspeakersMode != LoudspeakersMode.Music)
            return;

        string currentMusicStation = speakerSystem.MusicStationName;
        if (string.IsNullOrEmpty(currentMusicStation))
            return;

        bool isInRange = playerShipRadio.NearbyTransmissions
            .Exists(transmission => transmission.Key == currentMusicStation);

        if (!isInRange)
        {
            var ship = playerShipRadio.ParentEntity as PlayerShip;
            bool diving = ship != null && (ship.Depth >= 12f || ship.TargetDepth >= 12f);
            speakerSystem.StopLoudspeakers(diving && ModifySpeakerSystem.DiveResume.CanResume(speakerSystem));
        }
    }

    private bool IsRadioManned()
    {
        if (playerShipRadio == null)
            return false;

        var chars = playerShipRadio.Interactable.InteractingCharacters;
        return chars.Count > 0;
    }
}
