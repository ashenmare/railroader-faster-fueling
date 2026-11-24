using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FasterFueling
{
    // Faster Fueling's public feed, in the ashenmare feed shape (release/FEEDS.md, shipped in the zip): other mods
    // (Railroad Books, Aux Fuel Cars, Tender Love) can read it by reflection or through ModFeeds, so none depends on another.
    //  - Version (const int): the schema version. Within a version fields are only added; a rename, retype or removal
    //    raises it.
    //  - Feed (const string): the stable feed id, "faster-fueling".
    //  - Read(): { "api": 1, "feed": "faster-fueling", "active": bool,
    //    "settings": { "coalSpeed", "waterSpeed", "dieselSpeed" } }.
    //    Plain BCL data only, a new dictionary on every call, floats always finite. Never throws: on a failure it answers
    //    { "api": 1, "feed": "faster-fueling", "error": "..." }, logged once. Read only.
    //
    // The house class-load rule: Read names only BCL types, PathClean (BCL only) and this class. Main names the game's and
    // the mod loader's types; on Mono, compiling a method that names them loads those types, and a failure there throws at
    // the CALLER of that method, before any try inside it runs. So Read reaches them only through ReadFeed and LogOnce,
    // NoInlining methods called inside Read's own try (tools/nogame calls Read with the game's assemblies refused).
    public static class Api
    {
        public const int Version = 1;
        public const string Feed = "faster-fueling";

        // One log line per load; reset by Main.OnModLoad (statics survive a mod-set change).
        private static bool _logged;

        internal static void Reset() => _logged = false;

        public static object Read()
        {
            try { return ReadFeed(); }
            catch (Exception e)
            {
                string why;
                try { why = e.GetType().Name + ": " + PathClean.CleanText(e.Message); }
                catch (Exception) { why = "the feed failed"; }
                if (!_logged)
                {
                    _logged = true;
                    try { LogOnce(why); } catch (Exception) { }
                }
                try { return new Dictionary<string, object> { { "api", Version }, { "feed", Feed }, { "error", why } }; }
                catch (Exception) { return null; }
            }
        }

        // active: the speeds apply now (the mod running, a world loaded, the host or single player). settings: the speeds
        // this game uses (the host's are the ones that count).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object ReadFeed() => new Dictionary<string, object>
        {
            { "api", Version },
            { "feed", Feed },
            { "active", Active() },
            { "coalBinApplied", Switch.Bins && Active() },
            { "settings", SettingsFeed(Main.Settings ?? new Settings()) },
        };

        // The one game type read: the host flag (StateManager.IsHost).
        // : StateManager.IsHost is a public static bool, Multiplayer.IsHost.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Active() => Switch.Live && Switch.World && Game.State.StateManager.IsHost;

        // Game-free: the settings as the mod uses them (clamped into their ranges).
        private static Dictionary<string, object> SettingsFeed(Settings s) => new Dictionary<string, object>
        {
            { "coalSpeed", Logic.Clamp(s.coalSpeed) },
            { "waterSpeed", Logic.Clamp(s.waterSpeed) },
            { "dieselSpeed", Logic.Clamp(s.dieselSpeed) },
            { "coalBinTons", Logic.ClampBin(s.coalBinTons) },
        };

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogOnce(string why) => Main.Log?.Warning("Faster Fueling: the feed couldn't answer: " + why);
    }
}
