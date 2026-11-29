using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using Model.Definition.Data;
using RollingStock;

namespace FasterFueling
{
    // The game members the mod reaches by reflection or relies on by signature, resolved once at mod load. Null from
    // Resolve means every one is there; otherwise the missing ones, comma separated, and nothing is patched.
    internal static class Reflect
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static MethodInfo Load;       // CarLoadTargetLoader.Load(Car, LoadSlot, int, float)
        internal static FieldInfo OutputRate;  // CarLoadTargetLoader.outputRate (float)
        internal static FieldInfo Source;      // CarLoadTargetLoader.sourceIndustryId (string): the debug log's only, may be null

        internal static string Resolve()
        {
            var missing = new List<string>();
            Load = null; OutputRate = null; Source = null;

            // : CarLoadTargetLoader.Load(Car, LoadSlot, int, float) is a private instance method returning void
            //, the one place a refuel loader adds to a car: LoadLoop calls it once a second
            // (:172) and it takes min(outputRate / dt, room) (:184). outputRate is a public float field (:31). There is
            // one such method and no other reader of outputRate in the class.
            Load = typeof(CarLoadTargetLoader).GetMethod("Load", Inst | BindingFlags.DeclaredOnly, null,
                new[] { typeof(Car), typeof(LoadSlot), typeof(int), typeof(float) }, null);
            if (Load == null || Load.ReturnType != typeof(void) || Load.IsStatic) { Load = null; missing.Add("CarLoadTargetLoader.Load(Car, LoadSlot, int, float)"); }
            OutputRate = typeof(CarLoadTargetLoader).GetField("outputRate", Inst | BindingFlags.DeclaredOnly);
            if (OutputRate == null || OutputRate.FieldType != typeof(float) || OutputRate.IsStatic) { OutputRate = null; missing.Add("CarLoadTargetLoader.outputRate"); }

            // : CarLoadTargetLoader.loadId is a public string field (:28), the load a loader dispenses: rr/coal,
            // rr/water or rr/diesel-fuel on the five shipped loader prefabs (conductor-refuel.md, resources.assets).
            FieldInfo id = typeof(CarLoadTargetLoader).GetField("loadId", Inst | BindingFlags.DeclaredOnly);
            if (id == null || id.FieldType != typeof(string) || id.IsStatic) missing.Add("CarLoadTargetLoader.loadId");

            // : CarLoadTargetLoader.sourceIndustryId is a private string field (:23), the industry a loader
            // draws from: CarLoaderBuiltin sets it and it is null for an unlimited loader.
            // Read only for the debug log's fill line. Not found: the line's site is empty, nothing else changes.
            Source = typeof(CarLoadTargetLoader).GetField("sourceIndustryId", Inst | BindingFlags.DeclaredOnly);
            if (Source != null && (Source.FieldType != typeof(string) || Source.IsStatic)) Source = null;

            return missing.Count == 0 ? null : string.Join(", ", missing.ToArray());
        }
    }

    // The one patch: a transpiler on CarLoadTargetLoader.Load that multiplies the loader's own rate where the game reads
    // it. The game's line is Mathf.Clamp(outputRate / dt, 0, room); the patched line reads
    // Mathf.Clamp(outputRate * Hooks.Scale(this) / dt, 0, room). Nothing else in the game's method, the loop that calls
    // it or the capacity, supply and full checks is replaced or skipped.
    //
    // Fail safe to vanilla: the transpiler only patches the exact IL shape the game ships (one ldfld outputRate,
    // straight into an ldarg and a div) and reports it; if the shape isn't found Hooks.Patch throws and Main takes the patch
    // off, so the game runs as shipped. Scale is the only thing called per tick: off (Switch.Live false) or any exception
    // means a factor of exactly 1, and five exceptions stand the mod down for the session.
    internal static class Hooks
    {
        // Set by the transpiler: how many places it patched (it must be exactly one).
        internal static int Patched;

        internal static void Patch(Harmony harmony)
        {
            // Compile the hook now: a game-typed failure surfaces here, at mod load, not inside a refuel.
            RuntimeHelpers.PrepareMethod(typeof(Hooks).GetMethod(nameof(Scale), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
            Patched = 0;
            harmony.Patch(Reflect.Load, transpiler: new HarmonyMethod(typeof(Hooks).GetMethod(nameof(Transpile), BindingFlags.Static | BindingFlags.NonPublic)));
            if (Patched != 1) throw new InvalidOperationException("the game's Load method has a different shape (" + Patched + " rate reads patched, 1 expected)");
        }

        // : in Load, outputRate is read once (ldfld at IL_0040) and the next two instructions are ldarg dt and div
        // (IL_0045 ldarg.s dt, IL_0047 div): outputRate / dt. The shape is read from the game's dll at every patch, so a
        // game update that changes it is caught at mod load and nothing is patched.
        private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var scale = typeof(Hooks).GetMethod(nameof(Scale), BindingFlags.Static | BindingFlags.NonPublic);
            int reads = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].opcode == OpCodes.Ldfld && ReferenceEquals(list[i].operand, Reflect.OutputRate)) reads++;
            if (reads != 1) return list;   // not the shape the mod knows: unchanged, and Patched stays 0
            var result = new List<CodeInstruction>(list.Count + 2);
            for (int i = 0; i < list.Count; i++)
            {
                result.Add(list[i]);
                if (list[i].opcode == OpCodes.Ldfld && ReferenceEquals(list[i].operand, Reflect.OutputRate)
                    && i + 2 < list.Count && IsDt(list[i + 1]) && list[i + 2].opcode == OpCodes.Div
                    && i > 0 && list[i - 1].opcode == OpCodes.Ldarg_0)
                {
                    result.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    result.Add(new CodeInstruction(OpCodes.Call, scale));
                    result.Add(new CodeInstruction(OpCodes.Mul));
                    Patched++;
                }
            }
            return result;
        }

        // ldarg.s dt: the float parameter, argument 4 (this, car, loadSlot, slotIndex, dt). Harmony hands the operand as the
        // index or as the parameter, by version; both are read.
        private static bool IsDt(CodeInstruction ci)
        {
            if (ci.opcode != OpCodes.Ldarg_S && ci.opcode != OpCodes.Ldarg) return false;
            ParameterInfo p = ci.operand as ParameterInfo;
            if (p != null) return p.Name == "dt";
            try { return Convert.ToInt32(ci.operand) == 4; }
            catch (Exception) { return false; }
        }

        // The factor for this loader's rate, read every tick, so a settings change applies on the next one. Exactly 1 when
        // off, for any other load, and on any failure.
        // (loadId).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float Scale(CarLoadTargetLoader loader)
        {
            if (!Switch.Live) return 1f;
            try
            {
                Settings s = Main.Settings;
                if (s == null || loader == null) return 1f;
                float m = Logic.Multiplier(loader.loadId, s.coalSpeed, s.waterSpeed, s.dieselSpeed);
                // The proof of the speeds in the debug log: one "fill" line when this loader starts a fill or
                // its factor changes (Logic's Fills decides: never one a tick), with the game's own rate, the factor and
                // the rate this tick asks for (the game still holds a tick to the car's room and the supply). With the
                // log off this is one test. Its own try: a line that can't be written never costs a tick its factor.
                try { if (DebugLog.On && Fills.Tick(RuntimeHelpers.GetHashCode(loader), NowMs(), m)) DebugLog.Event(Main.Id, "fill", "load", loader.loadId ?? "", "site", Site(loader), "loader", RuntimeHelpers.GetHashCode(loader), "gameRate", loader.outputRate, "x", m, "rate", loader.outputRate * m); }
                catch (Exception) { }
                return m;
            }
            catch (Exception e)
            {
                try { Failed("a refuel rate", e); } catch (Exception) { Switch.Live = false; }
                return 1f;
            }
        }

        // The industry the loader draws from, for the fill line ("" for an unlimited loader, or when the field isn't there).
        // (sourceIndustryId).
        private static string Site(CarLoadTargetLoader loader)
        {
            FieldInfo f = Reflect.Source;
            return f == null ? "" : (f.GetValue(loader) as string ?? "");
        }

        // Milliseconds, for the fill line's two waits only (read with the debug log on, never otherwise). TestNowMs is a
        // check's own clock (tools/gamecheck steps it a second a tick); it stays -1 in the game.
        internal static long TestNowMs = -1;
        private static long NowMs() => TestNowMs >= 0 ? TestNowMs : (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1000.0 / System.Diagnostics.Stopwatch.Frequency));

        private const int MaxFailures = 5;

        private static void Failed(string where, Exception e)
        {
            Switch.Failures++;
            Main.WarnOnce("fail|" + where + "|" + e.GetType().FullName,
                "Faster Fueling: " + where + " couldn't be read, so that tick ran at the game's own speed (logged once): " + PathClean.CleanText(e.ToString(), 4000));
            if (Switch.Failures >= MaxFailures && Switch.Live)
            {
                Switch.Live = false;
                try { Main.RestoreBins(); } catch (Exception) { }
                Main.Log?.Warning("Faster Fueling stands down for this session after " + Switch.Failures
                                  + " failures: every refuel runs at the game's own speed. Loading a save tries again.");
            }
        }
    }
}
