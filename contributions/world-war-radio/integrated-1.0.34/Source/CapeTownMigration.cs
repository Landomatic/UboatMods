// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System;
using System.Collections.Generic;
using System.Reflection;
using DWS.Common.Resources;
using HarmonyLib;
using UBOAT.Game.Core.Data;
using UBOAT.Game.Core.Time;
using UBOAT.Game.Sandbox;
using UBOAT.Game.Sandbox.Messages;
using UnityEngine;

namespace WorldWarRadio
{
    [HarmonyPatch(typeof(Sandbox), "SavesManagerOnLoaded")]
    internal static class CapeTownMigration
    {
        private const string GroupName = "Capetown";
        private const string TransmitterName = "Radio Cape Town";
        private static readonly Type Controller = typeof(RadioTransmissionsController);
        private static readonly FieldInfo DataField = AccessTools.Field(Controller, "gameData");
        private static readonly FieldInfo ClockField = AccessTools.Field(Controller, "gameTime");
        private static readonly FieldInfo ResourcesField = AccessTools.Field(Controller, "resourceManager");

        private static void Postfix(Sandbox __instance, Queue<Action> __0)
        {
            // The native save loader has already applied the static-entity sheet.
            // Defer until the other save-load callbacks have finished.
            __0.Enqueue(() => RestoreBroadcast(__instance));
        }

        private static void RestoreBroadcast(Sandbox sandbox)
        {
            try
            {
                var group = sandbox.FindPublicGroup(GroupName);
                var transmitter = group?.GetEntity<SandboxEntity>(TransmitterName);
                if (transmitter == null || !transmitter.Enabled || transmitter.Transmission != null)
                    return;

                var data = (GameData)DataField.GetValue(null);
                var clock = (GameTime)ClockField.GetValue(null);
                var rows = data.GetDataRows("Sandbox/Radio");
                var row = FindDueBroadcast(rows, clock.CurrentDateTime);
                if (row == null)
                    return;

                var resources = (ResourceManager)ResourcesField.GetValue(null);
                var tracks = GetTracks(resources, row.GetString(11));
                if (tracks.Length == 0)
                {
                    Debug.LogWarning("[WWR] Cape Town broadcast skipped: no playlist assets found.");
                    return;
                }

                var broadcast = new RadioTransmission(RadioTransmissionType.RadioStation, row.GetString(0),
                    row.GetParameter(7), row.GetParameter(8), row.GetParameter(9), 0f,
                    EncryptionMethod.Raw, (IMessage[])null, RadioTransmissionFlags.LowPriority, tracks);
                if (transmitter.StartTransmission(broadcast))
                    Debug.Log("[WWR] Restored the Cape Town broadcast in the loaded campaign.");
                else
                    Debug.LogWarning("[WWR] Cape Town broadcast skipped: transmitter cannot broadcast.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WWR] Cape Town broadcast migration skipped: " + ex);
            }
        }

        private static GameDataRow FindDueBroadcast(GameDataRow[] rows, DateTime now)
        {
            GameDataRow latest = null;
            DateTime latestDate = DateTime.MinValue;
            foreach (var row in rows)
            {
                if (row.GetString(1) != GroupName || row.GetString(2) != TransmitterName ||
                    string.IsNullOrWhiteSpace(row.GetString(0)))
                    continue;

                DateTime date = row.GetDateTime(6);
                if (date <= now && date >= latestDate)
                {
                    latest = row;
                    latestDate = date;
                }
            }

            // Only backfill the transmitter's music broadcast. Other row types
            // and any future change to the schedule go through the game loader.
            if (latest == null || !string.IsNullOrEmpty(latest.GetString(4)) ||
                !Enum.TryParse(latest.GetString(3), true, out RadioTransmissionType type) ||
                type != RadioTransmissionType.RadioStation)
                return null;
            return latest;
        }

        private static string[] GetTracks(ResourceManager resources, string playlist)
        {
            var tracks = new List<string>();
            foreach (string entry in playlist.Split(','))
            {
                string path = entry.Trim();
                if (path.StartsWith("/", StringComparison.Ordinal))
                {
                    var assets = resources.GetAssetsBelow(path.Substring(1));
                    if (assets != null)
                        tracks.AddRange(assets);
                }
                else if (path.Length != 0)
                {
                    tracks.Add("Music/" + path);
                }
            }
            return tracks.ToArray();
        }
    }
}
