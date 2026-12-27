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
        public const string Version = "1.0.1";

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
        internal static ConfigEntry<bool> DebugLog;

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            WheelKey = Config.Bind("1. Sterowanie", "WheelKey", KeyCode.H,
                "Klawisz otwierający koło emotek dla par.");
            FreeLookKey = Config.Bind("1. Sterowanie", "FreeLookKey", KeyCode.LeftAlt,
                "W trakcie emotki: naciśnij raz = wolna kamera (latasz WASD, Spacja/Ctrl góra/dół, kółko = prędkość; postać się nie rusza), naciśnij znowu = zwykła kamera. Wraca też sama po końcu emotki.");
            FreeLookEnabled = Config.Bind("1. Sterowanie", "FreeLookEnabled", true, "Włącza wolną kamerę w trakcie emotki.");
            FreeCamFastKey = Config.Bind("1. Sterowanie", "FreeCamFastKey", KeyCode.LeftShift, "Przytrzymaj, aby wolna kamera latała szybciej.");
            FreeCamFastMultiplier = Config.Bind("1. Sterowanie", "FreeCamFastMultiplier", 3f, "Ile razy szybciej z klawiszem FreeCamFastKey.");
            FreeCamMaxDistance = Config.Bind("1. Sterowanie", "FreeCamMaxDistance", 40f, "Maksymalna odległość wolnej kamery od postaci (m). 0 = bez limitu.");
            MaxDistance = Config.Bind("2. Wybór partnera", "MaxDistance", 1.5f,
                new ConfigDescription("Maksymalna odległość (m, środek-środek) do partnera. Postacie Valheim mają kapsułę o promieniu ~0.5 m, więc 1 m to praktycznie 'stykają się'.",
                    new AcceptableValueRange<float>(0.5f, 5f)));
            FacingAngle = Config.Bind("2. Wybór partnera", "FacingAngle", 60f,
                new ConfigDescription("Maksymalny kąt (stopnie) między kierunkiem patrzenia a kierunkiem do partnera. Sprawdzane dla obu graczy.",
                    new AcceptableValueRange<float>(10f, 180f)));
            HugDuration = Config.Bind("3. Czas trwania", "HugDuration", 6f,
                "Czas przytulenia w sekundach. 0 = do momentu ruchu.");
            KissDuration = Config.Bind("3. Czas trwania", "KissDuration", 4f,
                "Czas pocałunku w sekundach (min. 1).");
            AlignTime = Config.Bind("4. Wygląd", "AlignTime", 0.5f,
                "Czas (s) płynnego przesunięcia postaci na pozycje startowe.");
            WheelFontSize = Config.Bind("4. Wygląd", "WheelFontSize", 24f,
                new ConfigDescription("Wielkość napisów na kole.", new AcceptableValueRange<float>(12f, 40f)));
            ShowLabelAboveHead = Config.Bind("4. Wygląd", "ShowLabelAboveHead", true,
                "Pokaż krótko nazwę emotki nad głową inicjatora.");
            DebugLog = Config.Bind("9. Debug", "DebugLog", false, "Dodatkowe logi w BepInEx/LogOutput.log.");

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
            if (DebugLog != null && DebugLog.Value) Log.LogInfo(msg);
        }
    }
}
