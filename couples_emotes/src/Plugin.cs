using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("valheim.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "bascio.valheim.couplesemotes";
        public const string Name = "Couples Emotes";
        public const string Version = "1.3.0";

        internal static Plugin Instance;
        internal static ManualLogSource Log;

        internal static ConfigEntry<KeyCode> WheelKey;
        internal static ConfigEntry<float> MaxDistance;
        internal static ConfigEntry<float> FacingAngle;
        internal static ConfigEntry<float> HugDuration;
        internal static ConfigEntry<float> KissDuration;
        internal static ConfigEntry<float> AlignTime;
        internal static ConfigEntry<bool> ShowLabelAboveHead;
        internal static ConfigEntry<float> WheelFontSize;
        internal static ConfigEntry<KeyCode> FreeLookKey;
        internal static ConfigEntry<bool> FreeLookEnabled;
        internal static ConfigEntry<KeyCode> FreeCamFastKey;
        internal static ConfigEntry<float> FreeCamFastMultiplier;
        internal static ConfigEntry<float> FreeCamMaxDistance;
        internal static ConfigEntry<bool> EnableKiss;
        internal static ConfigEntry<bool> ShowKissHearts;
        internal static ConfigEntry<float> KissRadius;
        internal static ConfigEntry<float> KissHeartsSeconds;
        internal static ConfigEntry<bool> EnableEffects;
        internal static ConfigEntry<bool> ShowEffects;
        internal static ConfigEntry<float> EffectRange;
        internal static ConfigEntry<float> EffectRadius;
        internal static ConfigEntry<float> PetalsSeconds;
        internal static ConfigEntry<float> FirefliesSeconds;
        internal static ConfigEntry<bool> DebugLog;

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // Section names and descriptions stay in English: a section is part of a setting's identity.
            ConfigMigration.Apply(Config);
            WheelKey = Config.Bind(ConfigMigration.Controls, "WheelKey", KeyCode.H,
                "Key that opens the couple emote wheel.");
            FreeLookKey = Config.Bind(ConfigMigration.Controls, "FreeLookKey", KeyCode.LeftAlt,
                "During an emote: press once for the free camera (fly with WASD, Space/Ctrl = up/down, mouse wheel = speed; your character does not move), press again for the normal camera. It also returns by itself when the emote ends.");
            FreeLookEnabled = Config.Bind(ConfigMigration.Controls, "FreeLookEnabled", true, "Turns on the free camera during an emote.");
            FreeCamFastKey = Config.Bind(ConfigMigration.Controls, "FreeCamFastKey", KeyCode.LeftShift, "Hold to fly the free camera faster.");
            FreeCamFastMultiplier = Config.Bind(ConfigMigration.Controls, "FreeCamFastMultiplier", 3f, "How many times faster with FreeCamFastKey held.");
            FreeCamMaxDistance = Config.Bind(ConfigMigration.Controls, "FreeCamMaxDistance", 40f, "Greatest distance of the free camera from your character (m). 0 = no limit.");
            MaxDistance = Config.Bind(ConfigMigration.Partner, "MaxDistance", 1.5f,
                new ConfigDescription("Greatest distance to the partner (m, centre to centre). Characters are about 1 m wide, so at 1 m they practically touch.",
                    new AcceptableValueRange<float>(0.5f, 5f)));
            FacingAngle = Config.Bind(ConfigMigration.Partner, "FacingAngle", 60f,
                new ConfigDescription("Greatest angle (degrees) between where a player faces and the direction to the other one. Checked for both players.",
                    new AcceptableValueRange<float>(10f, 180f)));
            HugDuration = Config.Bind(ConfigMigration.Duration, "HugDuration", 6f,
                "How long a hug lasts, in seconds. 0 = until someone moves.");
            KissDuration = Config.Bind(ConfigMigration.Duration, "KissDuration", 4f,
                "How long a kiss lasts, in seconds (at least 1).");
            AlignTime = Config.Bind(ConfigMigration.Appearance, "AlignTime", 0.5f,
                "Time (s) in which the characters slide into position.");
            WheelFontSize = Config.Bind(ConfigMigration.Appearance, "WheelFontSize", 24f,
                new ConfigDescription("Size of the text on the wheel.", new AcceptableValueRange<float>(12f, 40f)));
            ShowLabelAboveHead = Config.Bind(ConfigMigration.Appearance, "ShowLabelAboveHead", true,
                "Briefly show the emote's name above the head of the player who started it.");
            EnableKiss = Config.Bind(ConfigMigration.Kiss, "EnableKiss", true,
                "Turns on ;kiss (also /kiss and 'kiss' in the console): hearts above you and nearby players.");
            ShowKissHearts = Config.Bind(ConfigMigration.Kiss, "ShowKissHearts", true,
                "Show the hearts when you or another player with this mod uses ;kiss.");
            KissRadius = Config.Bind(ConfigMigration.Kiss, "KissRadius", 1.5f,
                new ConfigDescription("Players within this distance (m) of the one who uses ;kiss get hearts too.",
                    new AcceptableValueRange<float>(0f, 20f)));
            KissHeartsSeconds = Config.Bind(ConfigMigration.Kiss, "KissHeartsSeconds", 2.5f,
                new ConfigDescription("How long new hearts keep appearing after ;kiss, in seconds.",
                    new AcceptableValueRange<float>(0.5f, 15f)));
            EnableEffects = Config.Bind(ConfigMigration.Effects, "EnableEffects", true,
                "Turns on ;blowkiss, ;cupid, ;flower, ;petals and ;fireflies (also with / and in the console, except blowkiss,\n" +
                "which is an emote of the game there).");
            ShowEffects = Config.Bind(ConfigMigration.Effects, "ShowEffects", true,
                "Show these effects when you or another player with this mod uses them.");
            EffectRange = Config.Bind(ConfigMigration.Effects, "EffectRange", 15f,
                new ConfigDescription("How far ;blowkiss, ;cupid and ;flower fly (m).",
                    new AcceptableValueRange<float>(2f, ChatEffects.MaxRange)));
            EffectRadius = Config.Bind(ConfigMigration.Effects, "EffectRadius", 5f,
                new ConfigDescription("Players within this distance (m) of the one who uses ;petals or ;fireflies get the effect too.",
                    new AcceptableValueRange<float>(0f, ChatEffects.MaxRadius)));
            PetalsSeconds = Config.Bind(ConfigMigration.Effects, "PetalsSeconds", 8f,
                new ConfigDescription("About how long ;petals lasts, in seconds.", new AcceptableValueRange<float>(5f, 60f)));
            FirefliesSeconds = Config.Bind(ConfigMigration.Effects, "FirefliesSeconds", 12f,
                new ConfigDescription("About how long ;fireflies lasts, in seconds.", new AcceptableValueRange<float>(5f, 60f)));
            DebugLog = Config.Bind(ConfigMigration.Debug, "DebugLog", false, "Extra logging in BepInEx/LogOutput.log.");

            EmoteRegistry.RegisterBuiltIns();
            AnimationBundle.TryLoad(System.IO.Path.GetDirectoryName(Info.Location));

            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"{Name} {Version} loaded, {EmoteRegistry.All.Count} emotes registered, wheel key {WheelKey.Value}");
        }

        private void Update()
        {
#if COUPLES_AUTOTEST
            AutoTest.Tick();
#endif
#if COUPLES_REMOTE
            RemoteControl.Tick();
#endif
            CoupleWheel.HandleHotkey();
            SessionManager.Update();
            FreeLook.Update();
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }

        internal static void Debug(string msg)
        {
#if COUPLES_AUTOTEST
            if (AutoTest.Enabled) { Log.LogInfo(msg); return; } // without changing the user's setting
#endif
            if (DebugLog != null && DebugLog.Value) Log.LogInfo(msg);
        }
    }
}
