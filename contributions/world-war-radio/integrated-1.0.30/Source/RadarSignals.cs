// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using System.Collections;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UBOAT.Game.Sandbox;
using UBOAT.Game.Scene.Entities;
using UBOAT.Game.Scene.Items;
using UnityEngine;

namespace WorldWarRadio
{
    // Native trackedContacts contains a row per formation member, including
    // unresolved groups. Use a group as a single signal until directly resolved.
    internal static class RadarSignals
    {
        private static readonly System.Type Record = AccessTools.Inner(typeof(RadarDetector), "TrackedContact");
        private static readonly System.Reflection.FieldInfo Direct = AccessTools.Field(Record, "DirectObservation");
        private static readonly System.Reflection.FieldInfo Group = AccessTools.Field(Record, "GroupObservation");
        private static readonly System.Reflection.FieldInfo Entity = AccessTools.Field(Record, "SandboxEntity");

        private struct Signal
        {
            internal SandboxGroup Parent;
            internal bool Individual;
        }
        private static readonly Dictionary<object,Signal> signals = new Dictionary<object,Signal>();
        private static readonly Dictionary<SandboxEntity,object> keys = new Dictionary<SandboxEntity,object>();
        private static readonly HashSet<object> announced = new HashSet<object>();
        private static readonly HashSet<object> prior = new HashSet<object>();
        private static readonly HashSet<object> resolved = new HashSet<object>();
        private static readonly HashSet<object> priorResolved = new HashSet<object>();
        internal static bool Dirty = true;
        private static int size = -1;
        internal static int Count { get { return signals.Count; } }
        internal static void Rearm() { announced.Clear(); }
        internal static void Reset()
        {
            signals.Clear(); keys.Clear(); announced.Clear(); resolved.Clear();
            prior.Clear(); priorResolved.Clear(); Dirty = true; size = -1;
        }
        internal static object Key(SandboxEntity entity)
        {
            if (entity == null || !keys.TryGetValue(entity, out var key) || !signals.ContainsKey(key)) return null;
            return key;
        }
        internal static bool Claim(object key) { return key != null && announced.Add(key); }
        internal static bool Present(object key) { return key != null && signals.ContainsKey(key); }

        internal static void Refresh(IList records)
        {
            if (records == null) { Reset(); return; }
            if (!Dirty && size == records.Count) return;
            prior.Clear(); prior.UnionWith(announced);
            priorResolved.Clear();
            foreach (var pair in signals)
                if (pair.Value.Individual && prior.Contains(pair.Key) && pair.Value.Parent != null)
                    priorResolved.Add(pair.Value.Parent);
            resolved.Clear(); keys.Clear(); signals.Clear();
            foreach (object row in records)
            {
                var entity = Entity.GetValue(row) as SandboxEntity;
                if (entity == null) continue;
                var group = Group.GetValue(row) as GroupObservation;
                var direct = Direct.GetValue(row) as DirectObservation;
                var parent = entity.Group;
                if (group != null && (parent == null || group.Group != parent || group.IsLost ||
                    !group.IsObservedVia(GroupDetectionMethod.RadarDetector))) group = null;
                if (group != null)
                {
                    signals[parent] = new Signal { Parent = parent };
                    keys[entity] = parent;
                }
                if (direct == null || direct.IsCompletelyLost || !direct.IsObservedVia(DirectObservationType.RadarDetector)) continue;
                signals[entity] = new Signal { Parent = parent, Individual = true };
                keys[entity] = entity;
                if (parent != null) resolved.Add(parent);
            }
            foreach (object parent in resolved) signals.Remove(parent);
            announced.Clear();
            foreach (var pair in signals)
            {
                // Resolution and loss of detail are not new detections.
                if (prior.Contains(pair.Key) || priorResolved.Contains(pair.Key) ||
                    (pair.Value.Parent != null && prior.Contains(pair.Value.Parent))) announced.Add(pair.Key);
            }
            size = records.Count;
            Dirty = false;
        }

        internal static string Bearing(float east, float north, float bowEast, float bowNorth)
        {
            if (float.IsNaN(east) || float.IsNaN(north) || float.IsInfinity(east) ||
                float.IsInfinity(north) || east * east + north * north < 0.000001f) return "bearing unavailable";
            double azimuth = System.Math.Atan2(east, north) * 180 / System.Math.PI;
            string absolute = Degrees(azimuth) + "\u00B0";
            if (float.IsNaN(bowEast) || float.IsNaN(bowNorth) || float.IsInfinity(bowEast) ||
                float.IsInfinity(bowNorth) || bowEast * bowEast + bowNorth * bowNorth < 0.000001f)
                return absolute + " / relative unavailable";
            double heading = System.Math.Atan2(bowEast, bowNorth) * 180 / System.Math.PI;
            return absolute + " / " + Degrees(azimuth - heading) + "\u00B0R";
        }

        private static string Degrees(double value)
        {
            return (((int)System.Math.Round(value) + 360) % 360).ToString("000");
        }

        // Same controller used by the map. Only consult it on hover. Sector
        // splitting/merging must never rearm warnings or change speaker priority.
        private static readonly System.Reflection.FieldInfo MapController =
            AccessTools.Field(typeof(UBOAT.Game.UI.DynamicContactsVisualizationManagerUI), "dynamicContactsController");

        internal static string Tooltip(RadarDetector detector)
        {
            if (detector == null || detector.ParentEntity == null || Count == 0) return "Radar detector";
            try
            {
                var controller = MapController?.GetValue(null) as IDynamicContactsController;
                if (controller != null) return Describe(detector, controller.SoundOrRadarContacts);
            }
            catch (System.Exception)
            {
                // The map may be torn down during a save transition.
            }
            return "Radar signal detected";
        }

        // Keep early alerts independent of map rendering. Only vanilla detector
        // arcs supply counts and bearings. A chirp key is not a map contact.
        // A visual fix can hide a whole radar sector. Never reconstruct a sector
        // from ship coordinates or expand an unresolved group into emitters.
        private static bool HasVisualOverlap(CompoundContactInfo sector)
        {
            bool receiving = false;
            foreach (var member in sector.EntityInfos)
            {
                if (member == null || !member.IsValid) return false;
                var observation = member.DirectObservation;
                // Direct visual sightings also suppress the indirect visual wedge.
                bool seen = observation != null && !observation.IsLost &&
                    observation.IsObservedVia(DirectObservationType.Visual);
                if (!seen && (member.VisualContact == null || !member.VisualContact.IsValid ||
                    !member.VisualContact.IsVisible)) return false;
                if (observation != null && !observation.IsLost &&
                    observation.IsObservedVia(DirectObservationType.RadarDetector) &&
                    member.Entity != null && signals.TryGetValue(member.Entity, out var signal) &&
                    signal.Individual) receiving = true;
            }
            return receiving;
        }

        private static string Describe(RadarDetector detector, IReadOnlyList<CompoundContactInfo> sectors)
        {
            if (sectors == null) return "Radar signal detected";
            var bow = detector.ParentEntity.transform.forward;
            var text = new StringBuilder();
            int lines = 0;
            foreach (var arc in sectors)
            {
                if (arc == null || !arc.IsValid ||
                    (arc.PerceivedType != PerceivedDynamicContactType.RadarDetector &&
                     arc.PerceivedType != PerceivedDynamicContactType.RadarDetectorSingle) ||
                    arc.EntityInfos.Count == 0 || (!arc.IsVisible && !HasVisualOverlap(arc))) continue;
                double a = arc.Bearing;
                if (double.IsNaN(a) || double.IsInfinity(a)) continue;
                if (++lines > 12) continue;
                text.Append("\n");
                if (arc.IsVisible && arc.DisplayedMinimumEntityCount > 0 &&
                    arc.DisplayedMaximumEntityCount >= arc.DisplayedMinimumEntityCount)
                {
                    int low = arc.DisplayedMinimumEntityCount;
                    int high = arc.DisplayedMaximumEntityCount;
                    text.Append(low);
                    if (high > low) text.Append("-").Append(high);
                    text.Append(high == 1 ? " unit  " : " units  ");
                }
                text.Append(Bearing((float)System.Math.Sin(a), (float)System.Math.Cos(a), bow.x, bow.z));
            }
            if (lines == 0) return "Radar signal detected";
            if (lines > 12) text.Append("\n+ ").Append(lines - 12).Append(" more");
            return "Radar detector - " + lines + (lines == 1 ? " contact" : " contacts") + text;
        }

        [HarmonyPatch]
        internal static class Changes
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var m in AccessTools.GetDeclaredMethods(typeof(RadarDetector)))
                    if (m.Name == "AddObservation" || m.Name == "RemoveObservation") yield return m;
            }
            private static void Postfix(RadarDetector __instance)
            {
                if (__instance.ParentEntity is PlayerShip) Dirty = true;
            }
        }
    }
}
