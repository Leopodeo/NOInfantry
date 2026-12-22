using BepInEx.Configuration;

namespace NOInfantry.Squads
{
    // A one-time local audio preference migration; reflection volume is unchanged.
    internal static class InfantryAudioDefaults0915
    {
        internal const float Gain = 1.5f;

        internal static void Migrate(ConfigFile config, ConfigEntry<float> report,
            ConfigEntry<float> steps, ConfigEntry<float> equipment)
        {
            var migrated = config.Bind("Compatibility", "AudioGainDefaultsMigration0915", false,
                "One-time audio default migration: upgrade legacy 1.0 report, boots and equipment gains. Preserve other custom values and subsequent user changes.");
            if(migrated.Value) return;
            if(report.Value == 1f) report.Value = Gain;
            if(steps.Value == 1f) steps.Value = Gain;
            if(equipment.Value == 1f) equipment.Value = Gain;
            migrated.Value = true;
            config.Save();
        }
    }
}
