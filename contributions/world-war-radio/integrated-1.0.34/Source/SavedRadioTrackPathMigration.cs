// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System;
using System.Collections.Generic;
using System.Reflection;
using DWS.Common.Resources;
using HarmonyLib;
using UBOAT.Game.Sandbox;
using UBOAT.Game.Sandbox.Messages;
using UBOAT.Game.Scene.Tasks;
using UnityEngine;

namespace WorldWarRadio
{
    [HarmonyPatch(typeof(Sandbox), "SavesManagerOnLoaded")]
    internal static class SavedRadioTrackPathMigration
    {
        private const string RetiredFolder = "Radio/Germany/Music/1940";
        private const string RetiredTrack = RetiredFolder + "/Hilde Hildebrand - Ich Sehn' Mich So Nach Dir Zur\u00fcck 1940.ogg";

        private static readonly FieldInfo Register =
            AccessTools.Field(typeof(SandboxEntity), "radioTransmissionsRegister");
        private static readonly FieldInfo Resources =
            AccessTools.Field(typeof(RadioTransmissionsController), "resourceManager");
        private static readonly FieldInfo Tracks =
            AccessTools.Field(typeof(RadioTransmission), "tracks");

        private static readonly KeyValuePair<string, string>[] FolderMoves =
        {
            new KeyValuePair<string, string>("Radio/England/Broadcast/1939/Oktober-November",
                "Radio/England/Broadcast/1939/October-November"),
            new KeyValuePair<string, string>("Radio/France/Broadcast/1942/July - November",
                "Radio/France/Broadcast/1942/July-November"),
            new KeyValuePair<string, string>("Radio/USA/Broadcast/1942/January_March",
                "Radio/USA/Broadcast/1942/January-March"),
        };

        [HarmonyPriority(Priority.First)]
        private static void Postfix()
        {
            try
            {
                var register = (IRadioTransmissionsRegister)Register.GetValue(null);
                var resources = (ResourceManager)Resources.GetValue(null);
                if (register?.ActiveTransmissions == null || resources == null) return;

                var available = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                HashSet<string> AvailableTracks(string folder)
                {
                    if (!available.TryGetValue(folder, out var tracks))
                    {
                        tracks = new HashSet<string>(resources.GetAssetsBelow(folder) ??
                            Array.Empty<string>(), StringComparer.Ordinal);
                        available.Add(folder, tracks);
                    }
                    return tracks;
                }

                foreach (var transmission in register.ActiveTransmissions)
                {
                    if (transmission == null || transmission.Type != RadioTransmissionType.RadioStation ||
                        transmission.Source == null || transmission.Source.Transmission != transmission)
                        continue;

                    var saved = transmission.Tracks;
                    var migrated = MigrateTracks(saved, AvailableTracks, out int moved);
                    var updated = RemoveRetiredTrack(migrated, AvailableTracks);
                    if (ReferenceEquals(saved, updated)) continue;

                    Tracks.SetValue(transmission, updated);
                    if (moved != 0)
                        Debug.Log($"[WWR] Remapped {moved} saved track paths for {transmission.Key}.");
                    if (updated.Length < migrated.Length)
                        Debug.Log($"[WWR] Removed {migrated.Length - updated.Length} retired track entries for {transmission.Key}.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WWR] Saved track path migration skipped: " + ex);
            }
        }

        internal static string[] RemoveRetiredTrack(string[] tracks, Func<string, HashSet<string>> available)
        {
            if (tracks == null || Array.IndexOf(tracks, RetiredTrack) < 0 ||
                available(RetiredFolder).Contains(RetiredTrack))
                return tracks;

            var filtered = Array.FindAll(tracks, track => track != RetiredTrack);
            return Array.Exists(filtered, track => !string.IsNullOrEmpty(track)) ? filtered : tracks;
        }

        internal static string[] MigrateTracks(string[] tracks, Func<string, HashSet<string>> available, out int moved)
        {
            moved = 0;
            if (tracks == null) return null;
            var result = tracks;
            for (int i = 0; i < tracks.Length; i++)
            {
                string track = tracks[i];
                if (string.IsNullOrEmpty(track)) continue;

                foreach (var move in FolderMoves)
                {
                    string prefix = move.Key + "/";
                    if (!track.StartsWith(prefix, StringComparison.Ordinal)) continue;

                    string replacement = move.Value + track.Substring(move.Key.Length);
                    if (available(move.Value).Contains(replacement))
                    {
                        if (moved == 0) result = (string[])tracks.Clone();
                        result[i] = replacement;
                        moved++;
                    }
                    break;
                }
            }
            return result;
        }
    }
}
