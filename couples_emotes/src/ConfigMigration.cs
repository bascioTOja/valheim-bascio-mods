using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace CouplesEmotes
{
    /// <summary>Up to 1.0.1 the config sections had Polish names. The section is part of a setting's identity, so without
    /// this the renamed sections would silently reset everyone's settings.</summary>
    public static class ConfigMigration
    {
        public const string Controls = "1. Controls", Partner = "2. Finding a partner", Duration = "3. Duration",
            Appearance = "4. Appearance", Kiss = "5. Kiss command", Effects = "6. Chat effects", Debug = "9. Debug";

        private static readonly Dictionary<string, string> Renamed = new Dictionary<string, string>
        {
            ["1. Sterowanie"] = Controls,
            ["2. Wybór partnera"] = Partner,
            ["3. Czas trwania"] = Duration,
            ["4. Wygląd"] = Appearance,
        };

        /// <summary>Call before the first Bind: moves values read from the file under an old section to the new one.
        /// A value already present under the new name wins.</summary>
        public static void Apply(ConfigFile config)
        {
            // Values from the file that no Bind has claimed yet. BepInEx has no public access to them.
            var prop = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (!(prop?.GetValue(config, null) is Dictionary<ConfigDefinition, string> values)) return;
            foreach (var old in values.Keys.Where(d => Renamed.ContainsKey(d.Section)).ToList())
            {
                var renamed = new ConfigDefinition(Renamed[old.Section], old.Key);
                if (!values.ContainsKey(renamed)) values[renamed] = values[old];
                values.Remove(old);
            }
        }
    }
}
