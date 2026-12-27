using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// Free camera during a couple emote (round 3c).
    /// - Default while posed: camera and head behave as in vanilla (mouse orbits, head look-at as vanilla).
    ///   Only the body is pinned to its planned spot/direction (SessionManager).
    /// - FreeLookKey (default LeftAlt) toggles a real fly camera, detached from the character. It reuses Valheim's own
    ///   free-fly camera (GameCamera.m_freeFly, the one behind the "freefly" console command): mouse looks around,
    ///   Forward/Backward/Left/Right (WASD) fly, Jump/Crouch (Space/Ctrl) go up/down, scroll wheel changes speed.
    ///   While it is on, vanilla PlayerController.TakeInput() returns false, so no movement reaches the character and
    ///   the emote is NOT ended by WASD/jump/crouch. Extra here: hold FreeCamFastKey (LeftShift) to fly faster,
    ///   and the camera can't go further than FreeCamMaxDistance from the character (0 = unlimited).
    /// - Toggle again, or the emote ends in any way (partner, timeout, death, new session): the fly camera is
    ///   switched off and the normal player camera and input come back.
    /// Stuck-proof: re-checked every frame; we only ever switch off a fly camera that we switched on.
    /// Nothing is sent over the network.
    /// </summary>
    internal static class FreeLook
    {
        internal static bool On;            // our fly camera is active
        private static int _sessionId;

        /// <summary>Diagnostics only (RemoteControl): simulate one key press.</summary>
        internal static bool ForceToggle;

        private static bool Typing() =>
            (Chat.instance != null && Chat.instance.HasFocus()) || Console.IsVisible() || TextInput.IsVisible()
            || Menu.IsVisible() || InventoryGui.IsVisible() || Minimap.IsOpen() || StoreGui.IsVisible() || Hud.InRadial();

        internal static void Update()
        {
            var p = Player.m_localPlayer;
            var s = SessionManager.Current;
            var cam = GameCamera.instance;
            bool inPose = p != null && cam != null && s != null && s.Phase == SessionManager.Phase.Active
                          && Plugin.FreeLookEnabled.Value;

            // Any change of session (ended, replaced) or a lost camera: make sure our fly camera is off.
            if (!inPose || s.Id != _sessionId)
            {
                if (On) SetFly(false);
                _sessionId = s != null ? s.Id : 0;
                ForceToggle = false;
                if (!inPose) return;
            }
            // Someone else (console "freefly") switched it off under us: follow.
            if (On && !GameCamera.InFreeFly()) On = false;

            bool pressed = ForceToggle || (ZInput.GetKeyDown(Plugin.FreeLookKey.Value, true) && !Typing());
            ForceToggle = false;
            if (!pressed) return;
            if (On) SetFly(false);
            else if (!GameCamera.InFreeFly()) SetFly(true); // don't take over a console freefly
        }

        private static void SetFly(bool on)
        {
            var cam = GameCamera.instance;
            if (cam != null && GameCamera.InFreeFly() != on) cam.ToggleFreeFly();
            On = on && GameCamera.InFreeFly();
            Plugin.Debug("free camera " + (On ? "on" : "off"));
        }

        /// <summary>Speed modifier, max distance, and no flying while typing - only for our own fly camera.</summary>
        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateFreeFly))]
        private static class GameCamera_UpdateFreeFly_Patch
        {
            private const float DefaultSpeedMultiplier = 0.25f;

            private static bool Prefix(GameCamera __instance, out float __state)
            {
                __state = __instance.m_freeFlySpeed;
                if (!On) return true;
                if (Typing()) return false; // chat / menus: camera stays still
                float speedMultiplier = DefaultSpeedMultiplier;
                if (ZInput.GetKey(Plugin.FreeCamFastKey.Value, true))
                    speedMultiplier *= Mathf.Max(1f, Plugin.FreeCamFastMultiplier.Value);
                __instance.m_freeFlySpeed = __state * speedMultiplier;
                return true;
            }

            private static void Postfix(GameCamera __instance, float __state)
            {
                if (!On) return;
                __instance.m_freeFlySpeed = __state; // the multiplier is only applied while the key is held
                float max = Plugin.FreeCamMaxDistance.Value;
                var p = Player.m_localPlayer;
                if (max <= 0f || p == null) return;
                Vector3 center = p.transform.position + Vector3.up * 1.2f;
                Vector3 d = __instance.transform.position - center;
                if (d.sqrMagnitude > max * max)
                {
                    __instance.transform.position = center + d.normalized * max;
                    __instance.m_freeFlyVel = Vector3.zero;
                }
            }
        }
    }
}
