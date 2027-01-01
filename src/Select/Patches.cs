using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using ColossalFramework.Math;
using HarmonyLib;

namespace CS1Select
{
    /// <summary>
    /// The four places in the game's code where the mod steps in. Only this file knows Harmony, so the rest works without it.
    /// </summary>
    public static class Patches
    {
        private const string Id = "cs1.select";
        /// <summary>As a plain object, so the game can read this type also when Harmony is not there.</summary>
        private static object _harmony;

        public static void Apply()
        {
            if (_harmony != null) return;
            Harmony h = new Harmony(Id);
            try
            {
                foreach (MethodBase m in Drawing) h.Patch(m, null, null, Mine("Recolor"), null);
                h.Patch(typeof(PropManager).GetMethod("ReleaseProp"), null, Mine("Released"), null, null);
                h.Patch(typeof(PropManager).GetMethod("CreateProp"), null, Mine("Created"), null, null);
            }
            catch (Exception) { h.UnpatchAll(Id); throw; }
            _harmony = h;
        }

        private static HarmonyMethod Mine(string name) { return new HarmonyMethod(typeof(Patches).GetMethod(name)); }

        public static void Remove()
        {
            if (_harmony == null) return;
            ((Harmony)_harmony).UnpatchAll(Id);
            _harmony = null;
        }

        /// <summary>One prop at a time when it is near, and many together for some kinds.</summary>
        public static IEnumerable<MethodBase> Drawing
        {
            get
            {
                yield return typeof(PropInstance).GetMethod("RenderInstance", new Type[] { typeof(RenderManager.CameraInfo), typeof(ushort), typeof(int) });
                foreach (MethodInfo m in typeof(PropInstance).GetMethods()) if (m.Name == "PopulateGroupData" && !m.IsStatic) yield return m;
            }
        }

        public static IEnumerable<CodeInstruction> Recolor(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
        {
            MethodInfo asked = typeof(PropInfo).GetMethod("GetColor", new Type[] { typeof(Randomizer).MakeByRefType() });
            ParameterInfo[] all = __originalMethod.GetParameters();
            int at = Array.FindIndex(all, delegate(ParameterInfo p) { return p.ParameterType == typeof(ushort); }) + 1;
            int found = 0;
            foreach (CodeInstruction i in code)
            {
                if ((i.opcode == OpCodes.Callvirt || i.opcode == OpCodes.Call) && Equals(i.operand, asked))
                {
                    found++;
                    CodeInstruction number = new CodeInstruction(OpCodes.Ldarg_S, (byte)at);
                    number.labels.AddRange(i.labels);
                    i.labels.Clear();
                    yield return number;
                    yield return new CodeInstruction(OpCodes.Call, typeof(Colors).GetMethod("Draw"));
                }
                else yield return i;
            }
            if (found != 1) throw new InvalidOperationException("The game asks for the color of a prop " + found + " times in " + __originalMethod.Name + ", and not once.");
        }

        public static void Released(ushort prop) { Colors.Released(prop); }
        public static void Created(ushort prop, bool __result) { if (__result) Colors.Placed(prop); }
    }
}
