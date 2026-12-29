// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System;
using System.Collections.Generic;
using System.Linq;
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
    internal static class SavedRadioPlaylistRepair
    {
        private static readonly Type Controller = typeof(RadioTransmissionsController);
        private static readonly FieldInfo GameDataField = AccessTools.Field(Controller, "gameData");
        private static readonly FieldInfo GameTimeField = AccessTools.Field(Controller, "gameTime");
        private static readonly FieldInfo ResourcesField = AccessTools.Field(Controller, "resourceManager");
        private static readonly FieldInfo TracksField = AccessTools.Field(typeof(RadioTransmission), "tracks");

        private static readonly string[] Groups = { "Berlin", "London", "New York", "Paris" };
        // Only repair the audited playlists, with their corrected sheet paths.
        private static readonly Dictionary<string, string> CorrectedPlaylists = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "(DE) RRG \u2013 Berlin 1939 October \u2013 December", "/Radio/Germany/Music/1933-1939,/Radio/Germany/Broadcast/1939/October-November,/Radio/Germany/Advertisement/early" },
            { "(DE) RRG \u2013 Berlin 1940 January \u2013 March", "/Radio/Germany/Music/1933-1939,/Radio/Germany/Music/1940,/Radio/Germany/Broadcast/1940/January-March,/Radio/Germany/Advertisement/early" },
            { "(DE) RRG \u2013 Berlin 1944 July \u2013 December", "/Radio/Germany/Music/1942,/Radio/Germany/Music/1943,/Radio/Germany/Music/1944,/Radio/Germany/Broadcast/1944/July\u2013November,/Radio/Germany/Advertisement/late" },
            { "(GB) BBC \u2013 London 1939 October \u2013 December", "/Radio/England/Music/1933-1939,/Radio/England/Broadcast/1939/October-November,/Radio/England/Advertisement" },
            { "(GB) BBC \u2013 London 1940 January \u2013 April", "/Radio/England/Music/1940,/Radio/England/Broadcast/1940/January-April,/Radio/England/Advertisement" },
            { "(GB) BBC \u2013 London 1944 January \u2013 May", "/Radio/England/Music/1942,/Radio/England/Music/1943,/Radio/England/Music/1944,/Radio/England/Broadcast/1944/January-May,/Radio/England/Advertisement" },
            { "(GB) BBC \u2013 London 1945 January \u2013 February", "/Radio/England/Music/1942,/Radio/England/Music/1943,/Radio/England/Music/1944,/Radio/England/Music/1945,/Radio/England/Broadcast/1945/January-February,/Radio/England/Advertisement" },
            { "(FR) RN \u2013 Paris 1940 January \u2013 May", "/Radio/France/Music/1933-1940,/Radio/France/Broadcast/1940/January-May" },
            { "(FR) RN \u2013 Paris 1942 July \u2013 December", "/Radio/France/Music/1941-1944,/Radio/France/Broadcast/1942/July-November" },
            { "(US) CBS \u2013 New York 1940 January \u2013 March", "/Radio/USA/Music/1933-1939,/Radio/USA/Music/1940,/Radio/USA/Broadcast/1940/January-March,/Radio/USA/Advertisement/early" },
            { "(US) CBS \u2013 New York 1940 Christmas", "/Radio/USA/Music/Christmas/early" },
            { "(US) CBS \u2013 New York 1941 Christmas", "/Radio/USA/Music/Christmas/late" },
            { "(US) CBS \u2013 New York 1942 January \u2013 March", "/Radio/USA/Music/1940,/Radio/USA/Music/1941,/Radio/USA/Music/1942,/Radio/USA/Broadcast/1942/January-March,/Radio/USA/Advertisement/late" },
            { "(US) CBS \u2013 New York 1944 Christmas", "/Radio/USA/Music/Christmas/late,/Radio/USA/Broadcast/1944/December" },
        };

        private static void Postfix(Sandbox __instance)
        {
            try
            {
                var now = ((GameTime)GameTimeField.GetValue(null)).CurrentDateTime;
                var rows = ((GameData)GameDataField.GetValue(null)).GetDataRows("Sandbox/Radio");
                var resources = (ResourceManager)ResourcesField.GetValue(null);
                foreach (var group in Groups)
                    Repair(__instance, rows, now, resources, group);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WWR] Saved playlist repair skipped: " + ex);
            }
        }

        private static void Repair(Sandbox sandbox, GameDataRow[] rows, DateTime now, ResourceManager resources, string group)
        {
            string transmitter = "Radio " + group;
            var source = sandbox.FindPublicGroup(group)?.GetEntity<SandboxEntity>(transmitter);
            var active = source?.Transmission;
            if (active == null || active.Source != source || active.Type != RadioTransmissionType.RadioStation ||
                active.RemainingTransmissionDuration <= 0f || string.IsNullOrEmpty(active.Key) ||
                !CorrectedPlaylists.TryGetValue(active.Key, out string expected))
                return;

            // A retained station can be stale after its scheduled window. Leave
            // transitions to the regular radio schedule.
            var latest = LatestRadioRow(rows, now, group, transmitter);
            if (latest == null || latest.GetString(0) != active.Key)
                return;
            var folders = latest.GetString(11)?.Split(',').Select(path => path.Trim()).ToArray();
            if (folders == null || !folders.SequenceEqual(expected.Split(','), StringComparer.Ordinal))
                return;

            var tracks = new List<string>();
            foreach (var folder in folders)
            {
                if (!folder.StartsWith("/", StringComparison.Ordinal)) return;
                var assets = resources.GetAssetsBelow(folder.Substring(1));
                if (assets == null || assets.Length == 0)
                {
                    Debug.LogWarning("[WWR] Saved playlist repair skipped for " + active.Key + ": no assets at " + folder);
                    return;
                }
                tracks.AddRange(assets);
            }

            var saved = active.Tracks;
            if (saved != null && saved.Length == tracks.Count &&
                saved.OrderBy(path => path, StringComparer.Ordinal)
                    .SequenceEqual(tracks.OrderBy(path => path, StringComparer.Ordinal), StringComparer.Ordinal))
                return;

            // Keep the same transmission so station selection, subscribers and
            // timing are preserved. Only future track choices use the new list.
            TracksField.SetValue(active, tracks.ToArray());
            Debug.Log("[WWR] Repaired saved playlist for " + active.Key + ": " +
                (saved?.Length ?? 0) + " -> " + tracks.Count + " tracks.");
        }

        private static GameDataRow LatestRadioRow(GameDataRow[] rows, DateTime now, string group, string transmitter)
        {
            GameDataRow latest = null;
            DateTime latestTime = DateTime.MinValue;
            foreach (var row in rows)
            {
                if (row.GetString(1) != group || row.GetString(2) != transmitter ||
                    string.IsNullOrWhiteSpace(row.GetString(0)) ||
                    !Enum.TryParse(row.GetString(3), true, out RadioTransmissionType type) ||
                    type != RadioTransmissionType.RadioStation)
                    continue;

                DateTime scheduled = row.GetDateTime(6);
                if (scheduled > now || scheduled < latestTime) continue;
                latest = row;
                latestTime = scheduled;
            }
            return latest;
        }
    }
}
