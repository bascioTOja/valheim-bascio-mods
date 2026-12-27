using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ZoomIt
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInIncompatibility("FrostJack.Zoom")] // sets the field of view in the same place, also on a held key + wheel
    [BepInProcess("valheim.exe")]
    public class ZoomPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "bascio.valheim.zoomit";
        public const string PluginName = "Zoom It";
        public const string PluginVersion = "1.2.1";

        internal static readonly ZoomState State = new ZoomState();

        internal static ConfigEntry<KeyCode> ZoomKey;
        internal static ConfigEntry<float> DefaultPower;
        internal static ConfigEntry<float> MinPower;
        internal static ConfigEntry<float> MaxPower;
        internal static ConfigEntry<float> ScrollStep;
        internal static ConfigEntry<float> TransitionSpeed;
        internal static ConfigEntry<bool> ScaleLookSensitivity;

        private Harmony _harmony;

        private void Awake()
        {
            ZoomKey = Config.Bind("General", "ZoomKey", KeyCode.Z, "Hold this key to zoom.");
            DefaultPower = BindRange("DefaultPower", 4f, 0.03f, 100f,
                "Magnification at the start of every zoom (4 = x4). Kept within MinPower and MaxPower.");
            MinPower = BindRange("MinPower", 0.06f, 0.03f, 4f,
                "Lowest zoom reachable with the mouse wheel. 1 = normal view, below 1 the camera moves away from the character (0.1 = 10 times the game's largest camera distance).");
            MaxPower = BindRange("MaxPower", 50f, 1f, 100f, "Highest magnification reachable with the mouse wheel.");
            ScrollStep = BindRange("ScrollStep", 1.25f, 1.01f, 3f,
                "One notch of the mouse wheel multiplies or divides the magnification by this number.");
            TransitionSpeed = BindRange("TransitionSpeed", 12f, 1f, 60f,
                "How fast the view follows zooming in, out and the wheel. Higher = faster; 95% of the way takes 3 / TransitionSpeed seconds (12 = 0.25 s).");
            ScaleLookSensitivity = Config.Bind("General", "ScaleLookSensitivity", true,
                "Slow down looking around in proportion to the magnification, so that aiming feels the same while zoomed.");

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(ZoomPlugin).Assembly);
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded, zoom key {ZoomKey.Value}");
        }

        private ConfigEntry<float> BindRange(string key, float value, float min, float max, string description)
        {
            return Config.Bind("General", key, value,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
        }

        private void Update()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
                State.Reset(); // main menu, logout
            else if (!State.Held)
            {
                if (ZInput.GetKeyDown(ZoomKey.Value, false) && CanZoom(player))
                    State.Press(DefaultPower.Value, MinPower.Value, MaxPower.Value);
            }
            else if (!ZInput.GetKey(ZoomKey.Value, false) || !CanZoom(player))
                State.Release(); // after an interruption (menu, death...) the key has to be pressed again
            else
                State.Scroll(WheelPatch.ReadNotches(), ScrollStep.Value, MinPower.Value, MaxPower.Value);
        }

        /// <summary>
        /// Player.TakeInput is the game's own "may the player act" check: false for chat, console, text input, menu,
        /// inventory, shop, map, build search, runestone text, barber, free camera, death, cutscene and teleport.
        /// </summary>
        private static bool CanZoom(Player player)
        {
            return Application.isFocused && player.TakeInput() && !Hud.InRadial() && !Hud.IsPieceSelectionVisible();
        }

        private void OnDestroy()
        {
            if (_harmony != null)
                _harmony.UnpatchSelf();
        }
    }
}
