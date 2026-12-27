using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UBOAT.Game.Scene.Audio;
using UBOAT.Game.Scene.Items;
using UnityEngine;

namespace WorldWarRadio.Patches
{
    [HarmonyPatch(typeof(SpeakerSystem), "StopLoudspeakers", new[] { typeof(bool) })]
    internal static class RadioStopSound
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            int scratch = code.FindIndex(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "Gramophone Scratch"));
            var stop = AccessTools.Method(typeof(DeepAudioSource), "Stop", System.Type.EmptyTypes);
            var play = AccessTools.Method(typeof(DeepAudioSource), "Play", System.Type.EmptyTypes);
            var station = AccessTools.Field(typeof(SpeakerSystem), "previousMusicStationName");

            // The game remembers the station before clearing it. Its record-player overload clears the name.
            // Only bypass the vanilla ApplyTo + Play block after the speaker's original Stop has run.
            int start = scratch - 2;
            int end = scratch + 12;
            if (station == null || start <= 0 || end >= code.Count || !code[start - 1].Calls(stop)
                || !code[end - 1].Calls(play) || code.FindLastIndex(i => Equals(i.operand, "Gramophone Scratch")) != scratch)
            {
                Debug.LogWarning("[WorldWarRadio] Unrecognized radio stop sound path. Keeping original game audio.");
                return code;
            }

            var replaced = generator.DeclareLocal(typeof(bool));
            var afterSound = generator.DefineLabel();
            code[end].labels.Add(afterSound);
            code.InsertRange(start, new[] {
                new CodeInstruction(OpCodes.Ldloc, replaced),
                new CodeInstruction(OpCodes.Brtrue, afterSound),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, station),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SoundMixer), "TryPlayRadioStop")),
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Stloc, replaced),
                new CodeInstruction(OpCodes.Brtrue, afterSound)
            });
            code.InsertRange(0, new[] {
                new CodeInstruction(OpCodes.Ldc_I4_0),
                new CodeInstruction(OpCodes.Stloc, replaced)
            });
            return code;
        }
    }
}
