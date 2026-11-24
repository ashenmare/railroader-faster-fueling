using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Railroader.Modding;

namespace FasterFueling
{
    // Every setting is read live (each tick of a fill), so a save in Preferences > Mods takes effect at once.
    // The host's count: the game runs refuel loaders only on the host.
    internal sealed class Settings
    {
        // How fast each fuel refuels, as a multiple of the base game's speed (0.5 to 10, 1 = as shipped).
        public double coalSpeed = Logic.DefaultSpeed;
        public double waterSpeed = Logic.DefaultSpeed;
        public double dieselSpeed = Logic.DefaultSpeed;
        // How much coal a coal conveyor's bin holds, in short tons (2 to 50, 2 = as shipped). Conveyors only.
        public double coalBinTons = Logic.DefaultBinTons;
    }

    // The off state, game-free so the lifecycle can set it directly: the hook returns a factor of 1 at once while Live is
    // false. True after the patch is in; false from the first line of OnModUnload, and when the mod stands down.
    internal static class Switch
    {
        internal static volatile bool Live;
        internal static volatile bool World;   // a save is loaded (set by OnWorldLoad); the feed's "active" needs it
        internal static int Failures;
        internal static volatile bool Bins;    // the coal bin's game members are all there (Bins.Resolve found none missing)
    }

    // Railroader 0.6 entry point. Coal, water and diesel refuel at the speed set for each (Hooks.cs). Host only (Info.json
    // scope "optional"): the game's loaders run only on the host, so a client needs nothing.
    //
    // Mod load resolves every game member the mod reaches (Reflect.Resolve) and patches nothing unless all of them are
    // there; then it applies the one patch (Hooks.Patch), which checks the game's IL shape. Either way a game update that
    // breaks it leaves one warning and a vanilla game. The patch goes on at mod load, not world load.
    // The class-load rule: Mono loads every class a method names when it compiles that method, before the method's own
    // try runs, so the lifecycle methods name no game-typed class of ours (Hooks, Reflect) and reach them only through the
    // NoInlining trampolines below, each called inside a try. Switch, Settings and Logic are game-free.
    // : Railroader.Modding's IModEntryPoint, IWorldLifecycle, IModContext (ModDirectory, Log) and IModLogger, as
    // the other house mods use them (map 2.18: OnModLoad at boot, OnWorldLoad after the restore, unloads in reverse order).
    public sealed class Main : IModEntryPoint, IWorldLifecycle
    {
        private const string HarmonyId = "ashenmare.faster-fueling";
        internal static IModLogger Log;
        internal static Settings Settings = new Settings();
        private static readonly HashSet<string> Logged = new HashSet<string>();
        private Harmony _harmony;
        private static bool _ready;   // every member resolved and the patch in: the world callbacks may run

        internal static void WarnOnce(string key, string text) { if (Logged.Add(key)) Log?.Warning(text); }

        public void OnModLoad(IModContext context)
        {
            // Assemblies never unload and statics survive a disable/enable: reset everything here.
            Log = context.Log;
            string settingsPath = Path.Combine(context.ModDirectory, "settings.json");
            Settings = LoadSettings(settingsPath);
            Logged.Clear();
            _ready = false;
            Switch.Live = false;
            Switch.World = false;
            Switch.Bins = false;
            Switch.Failures = 0;
            Api.Reset();
            _harmony = new Harmony(HarmonyId);
            // A second OnModLoad with no unload between must not patch twice: every patch of ours comes off first.
            try { _harmony.UnpatchAll(HarmonyId); } catch (Exception) { }   // no double patch
            string missing;
            try { missing = ResolveGame(); }
            catch (Exception e)
            {
                Log.Warning("Faster Fueling is incompatible with this game version; nothing is patched and refueling runs at the game's own speed: "
                            + PathClean.CleanText(e.ToString(), 4000));
                return;
            }
            if (missing != null)
            {
                Log.Warning("Faster Fueling is incompatible with this game version (not found: " + missing
                            + "); nothing is patched and refueling runs at the game's own speed");
                return;
            }
            try { PatchGame(_harmony); }
            catch (Exception e)
            {
                try { _harmony.UnpatchAll(HarmonyId); } catch (Exception) { }
                Log.Warning("Faster Fueling is incompatible with this game version (the hook wouldn't go on); nothing is patched and refueling runs at the game's own speed: "
                            + PathClean.CleanText(e.ToString(), 4000));
                return;
            }
            _ready = true;
            Switch.Live = true;
            // The coal bin resolves after the refuel hook is in (a failed hook turns it off too, and a stand-down puts the bins
            // back); if only the bin's own members are missing, the speeds keep working.
            try
            {
                string noBins = ResolveBins();
                Switch.Bins = noBins == null;
                if (noBins != null) Log.Warning("Faster Fueling: the coal conveyor bin isn't available on this game version (not found: " + noBins + "); the fill speeds work");
            }
            catch (Exception e)
            {
                Switch.Bins = false;
                Log.Warning("Faster Fueling: the coal conveyor bin isn't available on this game version; the fill speeds work: " + PathClean.CleanText(e.ToString(), 4000));
            }
            // The feed goes on the shared list (ModFeeds.cs) so any mod can find and read it. ModFeeds and Api name no game
            // type at class level, so this is safe here; a refusal (another mod holds the id) is one log line.
            try { if (!PublishFeed()) Log.Warning("Faster Fueling: another mod already publishes the feed id \"" + Api.Feed + "\", so this one isn't listed"); }
            catch (Exception) { }
            Log.Info("Faster Fueling loaded: " + Describe(Settings) + "; host only");
            try { SettingsUi.Start(_harmony, settingsPath); }
            catch (Exception e)
            {
                StopSettings();
                Log.Warning("Faster Fueling: the settings aren't in Preferences > Mods on this game version (the mod works without them): "
                            + PathClean.CleanText(e.Message));
            }
        }

        // The off state first, so the hook is inert from here; then the patch off, in its own try. Nothing to put back:
        // the mod only changes how much a loader adds in a tick, and a car's load is an ordinary value the game keeps.
        public void OnModUnload()
        {
            Switch.Live = false;
            Switch.World = false;
            bool hadBins = Switch.Bins;
            Switch.Bins = false;
            try { ModFeeds.Withdraw(Api.Feed); } catch (Exception) { }
            // The mod's one change to the game's own data: the coal bins go back to what the map set (nothing to do, and no
            // game type to touch, when the bin was never available).
            if (hadBins) try { RestoreBins(); } catch (Exception e) { Log?.Warning("Faster Fueling: couldn't put the coal bins back: " + PathClean.CleanText(e.Message)); }
            StopSettings();
            try { _harmony?.UnpatchAll(HarmonyId); }
            catch (Exception e) { Log?.Warning("Faster Fueling: couldn't take its hook off: " + PathClean.CleanText(e.Message)); }
            _harmony = null;
            _ready = false;
        }

        // After the save is restored: a stand-down from the last session is forgotten (the house latch rule).
        public void OnWorldLoad()
        {
            if (!_ready) return;
            Logged.Clear();
            Switch.Failures = 0;   // the count starts again with the world
            Switch.Live = true;   // a stand-down lasts one session: a new world tries again
            Switch.World = true;
            ApplyBins(true);
        }

        // The world is going: the coal bins are its own and go with it; the feed stops saying active.
        public void OnWorldUnload() { Switch.World = false; try { ForgetBins(); } catch (Exception) { } }

        // The coal conveyor bins, from the settings now: on a world load and after a save. Host only (Bins checks).
        // A failure is one log line (it can't repeat: this runs only on a load or a save), and the map's bins go back.
        internal static void ApplyBins(bool onLoad)
        {
            if (!Switch.Live || !Switch.World || !Switch.Bins) return;
            try
            {
                int n = ApplyBinsNow(Settings.coalBinTons);
                if (onLoad && n > 0) Log?.Info("Faster Fueling: coal conveyor bin " + Tons(Settings.coalBinTons) + " at " + BinSites());
            }
            catch (Exception e)
            {
                WarnOnce("bins|" + e.GetType().FullName, "Faster Fueling: the coal conveyor bin couldn't be set, so the bins stay as the map set them (logged once): " + PathClean.CleanText(e.ToString(), 4000));
                try { RestoreBins(); } catch (Exception) { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveBins() => Bins.Resolve();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ApplyBinsNow(double tons) => Bins.ApplyWorld(tons);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string BinSites() => Bins.Describe();
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RestoreBins() => Bins.Restore();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ForgetBins() => Bins.Forget();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveGame() => Reflect.Resolve();

        // The feed's entry on the shared list: Api.Read, with a line per top-level key (release/FEEDS.md has the full schema).
        private static bool PublishFeed()
        {
            Version v = typeof(Main).Assembly.GetName().Version;
            string version = v == null ? "" : v.Major + "." + v.Minor + "." + v.Build;
            var fields = new Dictionary<string, string>
            {
                { "active", "this game applies the refuel speeds now: the mod running, a save loaded, and this game is the host" },
                { "coalBinApplied", "this game applies the coal conveyor bin setting now: active, and the game members the bin needs were found" },
                { "settings", "the speeds this game uses, as multiples of the base game's (coalSpeed, waterSpeed, dieselSpeed), and coalBinTons, the coal conveyor bin in short tons (only the host's change anything)" },
            };
            return ModFeeds.Publish(Api.Feed, Api.Read, "Faster Fueling", "Faster Fueling", version, Api.Version, fields);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PatchGame(Harmony harmony) => Hooks.Patch(harmony);

        private static void StopSettings()
        {
            try { SettingsUi.Stop(); } catch (Exception) { }
        }

        // After a save in Preferences > Mods: the same read as at load, from the file just written. Every setting is read
        // live, so nothing else to do. A throw here is the section's to report.
        internal static void Applied(JObject saved)
        {
            Settings = saved.ToObject<Settings>() ?? new Settings();
            Log?.Info("Faster Fueling: " + Describe(Settings));
            ApplyBins(false);
        }

        // One line for the log: what the mod will do with these settings.
        private static string Describe(Settings s) =>
            "coal " + Speed(s.coalSpeed) + ", water " + Speed(s.waterSpeed) + ", diesel " + Speed(s.dieselSpeed) + ", coal conveyor bin " + Tons(s.coalBinTons);

        private static string Tons(double v) => Logic.ClampBin(v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " t";

        private static string Speed(double v) => Logic.Clamp(v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";

        // Mono puts the file's whole path, and so the player's account name, into an IO exception's message ("Access to
        // the path ... is denied."), and Player.log goes with bug reports: both logs below take it through PathClean.
        private static Settings LoadSettings(string path)
        {
            try
            {
                if (File.Exists(path)) return JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path)) ?? new Settings();
            }
            catch (Exception e) { Log?.Warning("Faster Fueling: couldn't read settings.json, using the defaults: " + PathClean.CleanText(e.Message)); return new Settings(); }
            // No file yet: write one with the defaults. Never in the zip, so an update can't overwrite someone's choice;
            // an existing file (even an unreadable one) is never touched.
            Settings d = new Settings();
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(d, Formatting.Indented));
                File.Move(tmp, path);
                Log?.Info("Faster Fueling: wrote settings.json with the defaults");
            }
            catch (Exception e)
            {
                Log?.Warning("Faster Fueling: couldn't write a default settings.json (the defaults apply anyway): " + PathClean.CleanText(e.Message));
                try { File.Delete(path + ".tmp"); } catch (Exception) { }
            }
            return d;
        }
    }

    // Everything typed by SettingsSection.cs (and so by the game's UI) lives here, off Main, behind NoInlining methods
    // called inside a try, so a game update that breaks the section can't take the speed-up with it (the house pattern).
    internal static class SettingsUi
    {
        private static object _section;   // a SettingsSection

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Start(Harmony harmony, string settingsPath)
        {
            Stop();
            var fields = new List<SettingField>
            {
                Speed("coalSpeed", "Coal fill speed (x)"),
                Speed("waterSpeed", "Water fill speed (x)"),
                Speed("dieselSpeed", "Diesel fill speed (x)"),
            };
            // Without the game members the bin needs, there is no row to promise it.
            if (Switch.Bins) fields.Add(SettingField.FloatSlider("coalBinTons", "Coal conveyor bin (t)", Logic.DefaultBinTons, Logic.MinBinTons, Logic.MaxBinTons,
                1, 0, true, "Coal a conveyor holds; 2 is the base game.", "2 t", "50 t", "{0} t"));
            _section = new SettingsSection("Faster Fueling", settingsPath, fields.ToArray(), Main.Applied, m => Main.Log?.Warning("Faster Fueling: " + m),
                "Coal, water and diesel refuel speeds, and the coal conveyor bin.");
            PreferencesModsTab.Add(harmony, b => (_section as SettingsSection)?.Build(b, true), m => Main.Log?.Warning("Faster Fueling: " + m));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SettingField Speed(string key, string label) =>
            SettingField.FloatSlider(key, label, Logic.DefaultSpeed, Logic.MinSpeed, Logic.MaxSpeed, 0.5, 1, true, "Times the base game's speed.", "0.5x", "10x", "{0}x");

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop()
        {
            PreferencesModsTab.Remove();
            _section = null;
        }
    }
}
