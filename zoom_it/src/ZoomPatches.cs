using HarmonyLib;
using UnityEngine;

namespace ZoomIt
{
    /// <summary>
    /// Narrows the field of view after the game has set it for this frame. The game's own values (GameCamera.m_fov) are never
    /// changed, and the cameras get their original value back before the next update, because the free camera reads it from them.
    /// </summary>
    [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateCamera))]
    internal static class CameraPatch
    {
        private static bool _applied;
        private static float _fov, _skyFov;

        [HarmonyPriority(Priority.First)]
        private static void Prefix(GameCamera __instance, float dt)
        {
            ZoomPlugin.State.Tick(dt, ZoomPlugin.TransitionSpeed.Value);
            if (!_applied) return;
            _applied = false;
            __instance.m_camera.fieldOfView = _fov;
            __instance.m_skyCamera.fieldOfView = _skyFov;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(GameCamera __instance)
        {
            ZoomState state = ZoomPlugin.State;
            if (!state.Zoomed) return;
            _applied = true;
            _fov = __instance.m_camera.fieldOfView;
            _skyFov = __instance.m_skyCamera.fieldOfView;
            __instance.m_camera.fieldOfView = (float)ZoomState.Fov(_fov, state.Magnification);
            __instance.m_skyCamera.fieldOfView = (float)ZoomState.Fov(_skyFov, state.Magnification);
        }
    }

    /// <summary>
    /// Moves the camera to the zoom's own distance while the game works out its position (collisions included). The
    /// player's distance (GameCamera.m_distance) is put back right after.
    /// </summary>
    [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.GetCameraPosition))]
    internal static class DistancePatch
    {
        private const float MinThirdPerson = 0.01f; // at 0 the game jumps to its first person offset

        private static void Prefix(GameCamera __instance, out float __state)
        {
            float own = __state = __instance.m_distance;
            double power = ZoomPlugin.State.Power;
            if (power == 1 || (power > 1 && own <= MinThirdPerson)) return;
            __instance.m_distance = (float)ZoomState.Distance(own, Mathf.Max(__instance.m_minDistance, MinThirdPerson),
                Mathf.Max(__instance.m_maxDistance, own), power);
        }

        private static void Finalizer(GameCamera __instance, float __state)
        {
            __instance.m_distance = __state;
        }
    }

    /// <summary>The one place all wheel users (camera distance, build piece rotation, map, other mods) read from.</summary>
    [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetMouseScrollWheel))]
    internal static class WheelPatch
    {
        private const float Notch = 0.15f; // scale factor of the game's wheel action, i.e. its value for one notch

        private static bool _reading;

        /// <summary>Wheel movement of this frame in notches, limited to one per frame like the game's camera distance.</summary>
        internal static float ReadNotches()
        {
            _reading = true;
            try { return Mathf.Clamp(ZInput.GetMouseScrollWheel() / Notch, -1f, 1f); }
            finally { _reading = false; }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref float __result)
        {
            if (ZoomPlugin.State.Held && !_reading) __result = 0f;
        }
    }

    /// <summary>Mouse, gamepad and gyro looking all end up here.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.SetMouseLook))]
    internal static class LookPatch
    {
        private static void Prefix(ref Vector2 mouseLook)
        {
            if (ZoomPlugin.State.Zoomed && ZoomPlugin.ScaleLookSensitivity.Value) mouseLook /= (float)ZoomPlugin.State.Magnification;
        }
    }
}
