// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System;
using System.Collections.Generic;
using System.Reflection;
using DWS.Common.InjectionFramework;
using HarmonyLib;
using UBOAT.Game.Scene.Tasks;
using UBOAT.Game.Core;
using UBOAT.Game.Core.Data;
using UBOAT.Game.Core.Time;
using UBOAT.Game.Sandbox;
using UBOAT.Game.Sandbox.Messages;
using UnityEngine;

namespace WorldWarRadio
{
    // The sandbox owns one destructive queue. Its cursor is not restored with the
    // ship. Reconstruct it only after deserialization, never on a new campaign.
    [HarmonyPatch(typeof(RadioTransmissionsController), "ParseNextRow")]
    internal static class RadioSchedule
    {
        private static readonly Type Controller = typeof(RadioTransmissionsController);
        private static readonly FieldInfo Rows = AccessTools.Field(Controller, "rows");
        private static readonly string Berlin = Identity("Berlin", "Radio Berlin");
        private const string BerlinFebruary = "(DE) RRG \u2013 Berlin 1943 February \u2013 August";
        private const string BerlinSeptember = "(DE) RRG \u2013 Berlin 1943 September \u2013 December";
        private static readonly DateTime BerlinSeptemberStart = new DateTime(1943, 9, 1);

        private static string Identity(string group, string entity)
        {
            return string.IsNullOrEmpty(entity) ? null : group + "\0" + entity;
        }

        private static string Playlist(GameDataRow row)
        {
            string key = row.GetString(0), type = row.GetString(3);
            if (string.IsNullOrEmpty(key) ||
                !(string.Equals(type, "Radio", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(type, "RadioStation", StringComparison.OrdinalIgnoreCase))) return null;
            var assets = row.GetString(11);
            if (string.IsNullOrEmpty(assets) || !assets.TrimStart().StartsWith("/Radio/", StringComparison.OrdinalIgnoreCase)) return null;
            return Identity(row.GetString(1), row.GetString(2));
        }

        internal static void Restore()
        {
            try
            {
                var controller = ScriptableObjectSingleton.LoadSingleton<RadioTransmissionsController>();
                var data = (GameData)AccessTools.Field(Controller, "gameData").GetValue(null);
                var clock = (GameTime)AccessTools.Field(Controller, "gameTime").GetValue(null);
                var queue = (ExecutionQueue)AccessTools.Field(Controller, "executionQueue").GetValue(null);
                var register = (IRadioTransmissionsRegister)AccessTools.Field(typeof(SandboxEntity),
                    "radioTransmissionsRegister").GetValue(null);
                var original = (Queue<GameDataRow>)Rows.GetValue(controller);
                if (controller == null || original == null || register == null || register.ActiveTransmissions == null) return;
                DateTime now = clock.CurrentDateTime;
                var all = (GameDataRow[])data.GetDataRows("Sandbox/Radio").Clone();
                if (all.Length == 0) return;
                Array.Sort(all, (a,b) => a.GetDateTime(6).CompareTo(b.GetDateTime(6)));
                var active = new Dictionary<string,string>();
                foreach (var t in register.ActiveTransmissions)
                {
                    if (t == null || t.Source == null || t.Source.Group == null || t.Type != RadioTransmissionType.RadioStation) continue;
                    var id = Identity(t.Source.Group.Name, t.Source.Name);
                    if (id != null) active[id] = t.Key;
                }

                // Saved transmissions and their timers are authoritative. Never
                // resurrect a missing broadcast, or synthesize a station in a gap.
                var latest = new Dictionary<string,int>();
                var dated = new HashSet<string>();
                int first = 0;
                while (first < all.Length && all[first].GetDateTime(6) <= now)
                {
                    var row = all[first];
                    var id = Playlist(row);
                    if (id != null)
                    {
                        latest[id] = first;
                        if (active.TryGetValue(id, out var key) && key == row.GetString(0)) dated.Add(id);
                    }
                    ++first;
                }
                // The old workbook started September's broadcast in February.
                // Recognize that saved key before its corrected start date.
                if (active.TryGetValue(Berlin, out var savedBerlin) && savedBerlin == BerlinSeptember &&
                    latest.TryGetValue(Berlin, out int berlinIndex) && all[berlinIndex].GetString(0) == BerlinFebruary &&
                    now < BerlinSeptemberStart && Array.Exists(all, row =>
                        row.GetDateTime(6) == BerlinSeptemberStart && row.GetString(0) == BerlinSeptember &&
                        Playlist(row) == Berlin))
                    dated.Add(Berlin);

                var next = new Queue<GameDataRow>();
                // Repair an already stale WWR station only when the saved and
                // replacement keys both belong to this exact transmitter.
                var repair = new List<int>();
                foreach (string id in dated)
                    if (active[id] != all[latest[id]].GetString(0)) repair.Add(latest[id]);
                repair.Sort();
                foreach (int index in repair) next.Enqueue(all[index]);
                for (int i = first; i < all.Length; i++) next.Enqueue(all[i]);
                var parse = (Action)Delegate.CreateDelegate(typeof(Action), controller,
                    AccessTools.Method(Controller, "ParseNextRow"));
                long oldTime = queue.GetDateListenerTicks(parse);
                DateTime due = next.Count == 0 ? DateTime.MaxValue :
                    repair.Count != 0 ? now.AddSeconds(1) : next.Peek().GetDateTime(6);
                try
                {
                    queue.RemoveDateListener(parse);
                    Rows.SetValue(controller, next);
                    if (next.Count != 0) queue.AddDateListener(parse, due, false, null);
                }
                catch
                {
                    Rows.SetValue(controller, original);
                    queue.RemoveDateListener(parse);
                    if (oldTime > 0 && oldTime < DateTime.MaxValue.Ticks)
                        queue.AddDateListener(parse, new DateTime(oldTime), false, null);
                    throw;
                }
                Debug.Log("[WWRSchedule] restored=" + now.ToString("s") + " past=" + first +
                    " repairs=" + repair.Count + " pending=" + next.Count + " next=" + due.ToString("s"));
            }
            catch (Exception ex) { Debug.LogWarning("[WWRSchedule] Restore skipped: " + ex); }
        }

        // If time skips across several playlists, only start the last due
        // playlist per transmitter. Preserve unrelated rows and their order.
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Queue<GameDataRow> ___rows, GameTime ___gameTime)
        {
            if (___rows == null || ___rows.Count < 2 || ___gameTime == null) return;
            try
            {
                var now = ___gameTime.CurrentDateTime;
                var head = ___rows.Peek();
                if (head.GetDateTime(6) > now) return;
                var id = Playlist(head);
                if (id == null) return;
                bool newer = false;
                foreach (var row in ___rows)
                {
                    if (row.GetDateTime(6) > now) break;
                    if (!ReferenceEquals(row, head) && Playlist(row) == id) { newer = true; break; }
                }
                if (!newer) return;
                var rows = ___rows.ToArray();
                var keep = new bool[rows.Length];
                var seen = new HashSet<string>();
                for (int i = rows.Length - 1; i >= 0; --i)
                {
                    string station = rows[i].GetDateTime(6) <= now ? Playlist(rows[i]) : null;
                    keep[i] = station == null || seen.Add(station);
                }
                ___rows.Clear();
                for (int i = 0; i < rows.Length; i++) if (keep[i]) ___rows.Enqueue(rows[i]);
            }
            catch (Exception ex) { Debug.LogWarning("[WWRSchedule] Coalescing skipped: " + ex.Message); }
        }
    }
}

