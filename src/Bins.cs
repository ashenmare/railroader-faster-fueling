using System;
using System.Collections.Generic;
using System.Reflection;
using Game;
using Game.Builtins;
using Model.Ops;
using Track.Data;

namespace FasterFueling
{
    // The coal conveyor's bin (the setting "Coal conveyor bin"). Game-typed: Main reaches it only through NoInlining
    // trampolines inside a try.
    //
    // A conveyor engine service is an Industry whose IndustryUnloader of coal has a small maxStorage (4,000 lb on the
    // shipped map); the unloader stops taking coal from a hopper once the bin holds that much. This sets that unloader's
    // own maxStorage field and puts the map's value back when the setting is at or under it, on a world load and after a
    // save in Preferences > Mods. Nothing is patched: the game's Service, its panel (:196) and
    // anything else that reads the field all read the one number. The field is not saved with the game.
    internal static class Bins
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // The bins this mod has set, each with the map's own value (what it puts back).
        private static readonly List<IndustryUnloader> Units = new List<IndustryUnloader>();
        private static readonly List<float> Originals = new List<float>();
        // The industries with a conveyor, found once per world (the map's objects don't change inside one).
        private static HashSet<string> _sites;

        internal static int Count => Units.Count;

        // Null when every member is there, else the missing ones. The compiler binds the rest.
        internal static string Resolve()
        {
            var missing = new List<string>();
            // : IndustryUnloader's loadId, storageConsumptionRate and maxStorage are public instance fields
            //: the bin is maxStorage, a plain field the game reads, never a property.
            FieldInfo f = typeof(IndustryUnloader).GetField("maxStorage", Inst | BindingFlags.DeclaredOnly);
            if (f == null || f.FieldType != typeof(float) || f.IsStatic || f.IsInitOnly) missing.Add("IndustryUnloader.maxStorage");
            f = typeof(IndustryUnloader).GetField("storageConsumptionRate", Inst | BindingFlags.DeclaredOnly);
            if (f == null || f.FieldType != typeof(float) || f.IsStatic) missing.Add("IndustryUnloader.storageConsumptionRate");
            f = typeof(IndustryUnloader).GetField("loadId", Inst | BindingFlags.DeclaredOnly);
            if (f == null || f.FieldType != typeof(string) || f.IsStatic) missing.Add("IndustryUnloader.loadId");
            // : the map's objects are MapObjectManager.Shared.Objects, a read-only
            // dictionary of MapObjectDTO; a "Builtin" one is a BuiltinDTO with BuiltinId and Params.
            PropertyInfo p = typeof(MapObjectManager).GetProperty("Objects", Inst | BindingFlags.DeclaredOnly);
            if (p == null || p.PropertyType != typeof(IReadOnlyDictionary<string, MapObjectDTO>)) missing.Add("MapObjectManager.Objects");
            p = typeof(BuiltinDTO).GetProperty("BuiltinId", Inst | BindingFlags.DeclaredOnly);
            if (p == null || p.PropertyType != typeof(string)) missing.Add("BuiltinDTO.BuiltinId");
            // : a builtin's Params for a loader are a CarLoaderParams (Supply, SourceIndustryId), read the way the
            // game reads them, and CarLoaderBuiltin.TryResolveSupply is the game's own rule for
            // which industry that names.
            MethodInfo m = typeof(CarLoaderBuiltin).GetMethod("TryResolveSupply", BindingFlags.Static | BindingFlags.Public);
            if (m == null || m.ReturnType != typeof(bool) || m.GetParameters().Length != 4) missing.Add("CarLoaderBuiltin.TryResolveSupply");
            // : OpsController.Shared.AllIndustries is the industries; an Industry has
            // identifier and Components, whose IndustryUnloader entries are the bins.
            p = typeof(OpsController).GetProperty("AllIndustries", Inst | BindingFlags.DeclaredOnly);
            if (p == null || p.PropertyType != typeof(Industry[])) missing.Add("OpsController.AllIndustries");
            p = typeof(Industry).GetProperty("Components", Inst | BindingFlags.DeclaredOnly);
            if (p == null) missing.Add("Industry.Components");
            return missing.Count == 0 ? null : string.Join(", ", missing.ToArray());
        }

        // The industries with a coal conveyor, from the map's own objects.
        // : the shipped map's coal conveyors are map objects with builtinId "coal-conveyor" and params supply
        // "industry" plus sourceIndustryId (Map.json: mc-int-coal-conveyor, nantahala-coaling-tower and
        // whittier-coaling-tower, whatever their names say); its coaling towers are "coaling-tower-wooden".
        internal static HashSet<string> FindSites(IReadOnlyDictionary<string, MapObjectDTO> objects)
        {
            var conveyors = new HashSet<string>();
            var towers = new HashSet<string>();
            if (objects != null)
            {
                foreach (KeyValuePair<string, MapObjectDTO> kv in objects)
                {
                    BuiltinDTO b = kv.Value as BuiltinDTO;
                    if (b == null || b.Params == null) continue;
                    if (b.BuiltinId != Logic.ConveyorBuiltin && b.BuiltinId != Logic.TowerBuiltin) continue;
                    CarLoaderParams cp = b.Params.ToObject<CarLoaderParams>();
                    string industryId, problem;
                    if (cp == null || !CarLoaderBuiltin.TryResolveSupply(cp.Supply, cp.SourceIndustryId, out industryId, out problem)) continue;
                    Logic.Source(b.BuiltinId, industryId, conveyors, towers);
                }
            }
            Logic.Conveyors(conveyors, towers);
            return conveyors;
        }

        // Sets every conveyor bin in these industries to what tons says (never under the map's own), remembering the map's
        // value the first time it sees each. Returns how many bins it holds.
        internal static int Apply(Industry[] industries, HashSet<string> sites, double tons)
        {
            if (industries == null || sites == null) return Units.Count;
            foreach (Industry industry in industries)
            {
                if (industry == null || !sites.Contains(industry.identifier)) continue;
                // : an engine bin is the industry's coal IndustryUnloader that doesn't draw from its storage
                // (storageConsumptionRate 0 on the shipped three; ConsumesFromStorage).
                foreach (IndustryComponent c in industry.Components)
                {
                    IndustryUnloader u = c as IndustryUnloader;
                    if (u == null || !Logic.IsBin(u.loadId, u.storageConsumptionRate)) continue;
                    int i = IndexOf(u);
                    if (i < 0) { Units.Add(u); Originals.Add(u.maxStorage); i = Units.Count - 1; }
                    float from = u.maxStorage;
                    u.maxStorage = Logic.BinLb(Originals[i], tons);
                    // The proof in the debug log, one line a bin on a world load or a save: the setting, the
                    // map's own bin, and the bin before and after.
                    if (DebugLog.On) DebugLog.Event(Main.Id, "bin", "site", industry.identifier, "tons", Logic.ClampBin(tons), "mapLb", Originals[i], "fromLb", from, "lb", u.maxStorage);
                }
            }
            return Units.Count;
        }

        private static int IndexOf(IndustryUnloader u)
        {
            for (int i = 0; i < Units.Count; i++) if (ReferenceEquals(Units[i], u)) return i;
            return -1;
        }

        // The settings or a world changed: find the sites (once per world) and apply. Host only: the game runs industries
        // on the host, and a client's copy of the map has no coal moving through it.
        // (StateManager.IsHost).
        internal static int ApplyWorld(double tons)
        {
            if (!Game.State.StateManager.IsHost) return 0;
            if (MapObjectManager.Shared == null || OpsController.Shared == null) return 0;
            if (_sites == null) _sites = FindSites(MapObjectManager.Shared.Objects);
            return Apply(OpsController.Shared.AllIndustries, _sites, tons);
        }

        // The map's own bins back, and the list forgotten (a world change, an off switch, an unload). Returns how many.
        internal static int Restore()
        {
            int n = Units.Count;
            for (int i = 0; i < Units.Count; i++) Units[i].maxStorage = Originals[i];
            Forget();
            return n;
        }

        // A world is going or has come: the bins of the old one are gone with it; the sites are found again.
        internal static void Forget()
        {
            Units.Clear(); Originals.Clear(); _sites = null;
        }

        internal static string Describe()
        {
            var ids = new List<string>();
            foreach (IndustryUnloader u in Units) ids.Add(u.Industry != null ? u.Industry.identifier : "?");
            return string.Join(", ", ids.ToArray());
        }
    }
}
