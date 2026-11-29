using System;
using System.Collections.Generic;

namespace FasterFueling
{
    // The mod's decisions, with no game types (tests/LogicCheck.csproj compiles this file alone).
    internal static class Logic
    {
        // The speed settings are a multiple of the base game's refuel speed: 1 is the game as shipped.
        internal const double MinSpeed = 0.5, MaxSpeed = 10.0, DefaultSpeed = 1.0;


        // The coal conveyor's bin, in short tons (2,000 lb; coal is counted in pounds). 2 is the base game's bin.
        internal const double MinBinTons = 2.0, MaxBinTons = 50.0, DefaultBinTons = 2.0;
        internal const float PoundsPerTon = 2000f;

        // The builtin ids of the two coal loaders, as the map names them (a builtin's map object carries which industry
        // supplies it).
        internal const string ConveyorBuiltin = "coal-conveyor", TowerBuiltin = "coaling-tower-wooden";

        // Into the range; a value that isn't a number is the default.
        internal static double ClampBin(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? DefaultBinTons : (v < MinBinTons ? MinBinTons : (v > MaxBinTons ? MaxBinTons : v));

        // One conveyor bin in pounds: the setting, but never below what the map set. At the default (2 t, which is what a
        // setting below the range becomes too) and at or under the map's own bin, the answer is the map's bin itself, the
        // very same float, so the base game's number is never rebuilt from the setting (a map's 1 t bin stays 1 t at 2).
        internal static float BinLb(float original, double tons)
        {
            double t = ClampBin(tons);
            if (t <= DefaultBinTons) return original;
            float want = (float)(t * PoundsPerTon);
            return want > original ? want : original;
        }

        // Which industries have a coal conveyor: every industry a "coal-conveyor" builtin takes its coal from, except one a
        // coaling tower takes coal from too (one storage feeds both, so the bin is left as the map set it).
        // builtinId and industryId are one map object's (an unknown industry id is null or empty).
        internal static void Source(string builtinId, string industryId, HashSet<string> conveyors, HashSet<string> towers)
        {
            if (string.IsNullOrWhiteSpace(industryId)) return;
            if (builtinId == ConveyorBuiltin) conveyors.Add(industryId);
            else if (builtinId == TowerBuiltin) towers.Add(industryId);
        }

        internal static void Conveyors(HashSet<string> conveyors, HashSet<string> towers) => conveyors.ExceptWith(towers);

        // Whether a coal unloader on a conveyor industry is the engine bin: coal, and not fed by a production line that
        // draws it down (the game's own ConsumesFromStorage is storageConsumptionRate > 0.001).
        internal static bool IsBin(string loadId, float storageConsumptionRate) => loadId == Coal && !(storageConsumptionRate > 0.001f);

        // The load ids of the three fuels (the loader's own loadId strings).
        internal const string Coal = "rr/coal", Water = "rr/water", Diesel = "rr/diesel-fuel";

        // Into the range; a value that isn't a number (a hand-edited file) is the default.
        internal static double Clamp(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? DefaultSpeed : (v < MinSpeed ? MinSpeed : (v > MaxSpeed ? MaxSpeed : v));

        // The factor for one loader's rate: its fuel's setting, and exactly 1 for any other load (a loader the game or
        // another mod adds for something else keeps its own rate). x * 1f is x, so the base game's number is untouched
        // at 1.
        internal static float Multiplier(string loadId, double coal, double water, double diesel)
        {
            switch (loadId)
            {
                case Coal: return (float)Clamp(coal);
                case Water: return (float)Clamp(water);
                case Diesel: return (float)Clamp(diesel);
                default: return 1f;
            }
        }
    }

    // Which ticks of a loader get the debug log's "fill" line (the line proves the speed, it is never one a
    // tick). Game-free, so tests/LogicCheck.cs runs it with a clock of its own. A loader's first tick gets the line. So
    // does the first tick after a pause (more than GapMs with no tick: a fill ticks once a second, so that is a new
    // fill), but only once EveryMs has passed since that loader's last line (an engine left under a spout is topped up
    // every few seconds). A tick whose factor differs from the loader's last one gets it at once (a save in the middle
    // of a fill). A loader is known by a number, nothing of the game's is held, and Forget empties the list.
    internal static class Fills
    {
        internal const long GapMs = 3000, EveryMs = 60000;

        private struct Seen { internal long Tick, Line; internal float Factor; }
        private static readonly Dictionary<int, Seen> Table = new Dictionary<int, Seen>();

        internal static bool Tick(int loader, long nowMs, float factor)
        {
            Seen s;
            bool line = !Table.TryGetValue(loader, out s) || factor != s.Factor || (nowMs - s.Tick > GapMs && nowMs - s.Line >= EveryMs);
            s.Tick = nowMs; s.Factor = factor;
            if (line) s.Line = nowMs;
            Table[loader] = s;   // a struct in place: nothing is allocated for a loader already in the list
            return line;
        }

        internal static void Forget() => Table.Clear();
    }
}
