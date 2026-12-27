using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace GrappleIt
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("valheim.exe")]
    public class GrapplePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "bascio.valheim.grappleit";
        public const string PluginName = "Grapple It";
        public const string PluginVersion = "1.0.0";

        internal static ConfigEntry<float> RangeMultiplier;
        internal static ConfigEntry<int> CooldownPercent;
        internal static ConfigEntry<bool> ReloadWhileSprinting;

        private Harmony _harmony;

        private void Awake()
        {
            RangeMultiplier = Config.Bind("General", "RangeMultiplier", 2f, new ConfigDescription(
                "How many times farther the grappling hook reaches (1 = vanilla, about 40 m). Works from the next shot.",
                new AcceptableValueRange<float>(1f, 3f)));
            CooldownPercent = Config.Bind("General", "CooldownPercent", 33, new ConfigDescription(
                "Reload time of the grappling hook as a percentage of the vanilla one (100 = vanilla, 33 = 3 times shorter, 0 = instant).",
                new AcceptableValueRange<int>(0, 100)));
            ReloadWhileSprinting = Config.Bind("General", "ReloadWhileSprinting", true,
                "The grappling hook also reloads while you sprint, without slowing you down. Off = vanilla: sprinting cancels the reload.");

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(GrapplePlugin).Assembly);
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded, range x{RangeMultiplier.Value}, cooldown {CooldownPercent.Value}%, reload while sprinting {ReloadWhileSprinting.Value}");
        }

        private void OnDestroy()
        {
            if (_harmony != null)
                _harmony.UnpatchSelf();
        }
    }
}
