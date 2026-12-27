using HarmonyLib;
using UnityEngine;

namespace GrappleIt
{
    /// <summary>Recognises the grappling hook by what it does, not by its name: its projectile leaves a GrapplingPoint.</summary>
    internal static class Hook
    {
        internal static bool Is(Projectile projectile)
        {
            return projectile != null && projectile.m_spawnOnHit != null && projectile.m_spawnOnHit.GetComponent<GrapplingPoint>() != null;
        }

        internal static bool Is(ItemDrop.ItemData item)
        {
            GameObject projectile = item?.m_shared?.m_attack?.m_attackProjectile;
            return projectile != null && Is(projectile.GetComponent<Projectile>());
        }

        internal static bool IsLocal(Character character)
        {
            return character != null && character == Player.m_localPlayer;
        }
    }

    /// <summary>
    /// Range, part 1: the flight. Speed and gravity of this one projectile grow by the same factor, so in the same flight time
    /// it follows the vanilla path enlarged by exactly that factor, in every direction. The prefab is not touched.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
    internal static class FlightPatch
    {
        private static void Prefix(Projectile __instance, Character owner, ref Vector3 velocity)
        {
            float range = GrapplePlugin.RangeMultiplier.Value;
            if (range == 1f || !Hook.IsLocal(owner) || !Hook.Is(__instance)) return;
            velocity *= range;
            __instance.m_gravity *= range;
        }
    }

    /// <summary>Range, part 2: the rope. Awake runs once per spawned point, so the factor cannot be applied twice.</summary>
    [HarmonyPatch(typeof(GrapplingPoint), nameof(GrapplingPoint.Awake))]
    internal static class RopePatch
    {
        private static void Prefix(GrapplingPoint __instance)
        {
            __instance.m_maxLength *= GrapplePlugin.RangeMultiplier.Value;
        }
    }

    /// <summary>
    /// Range, part 3: the pull. The game ends it after half a second of frames that brought the player no closer, summed over the
    /// whole pull. Frames between two physics steps count as well, so long pulls stop halfway, sooner the higher the frame rate
    /// (after about 14 m at 144 fps). Here the sum starts again whenever the player gets closer, so only being stuck counts.
    /// </summary>
    [HarmonyPatch(typeof(GrapplingPoint), nameof(GrapplingPoint.Update))]
    internal static class PullPatch
    {
        private const float Progress = 0.1f; // more than the jitter of a player pressed against an obstacle

        private static GrapplingPoint _point;
        private static float _closest;

        private static void Prefix(GrapplingPoint __instance)
        {
            if (GrapplePlugin.RangeMultiplier.Value == 1f || __instance != GrapplingPoint.m_localGrappler || !Hook.IsLocal(__instance.m_character)) return;
            if (__instance != _point || __instance.m_secondary)
            {
                _point = __instance;
                _closest = float.MaxValue;
            }
            float distance = Vector3.Distance(__instance.transform.position, __instance.m_character.transform.position);
            if (distance > _closest - Progress) return;
            _closest = distance;
            __instance.m_breakingTime = 0f;
        }
    }

    /// <summary>
    /// Range, part 4: the game keeps objects only in the zones near the player, and the hook's anchor is such an object. Vanilla
    /// ropes are too short to get out of them, longer ones are not. The anchor would vanish without ending the grapple (rope
    /// animation, no fall damage and slow falling would stay on), so the rope is broken the normal way just before that.
    /// </summary>
    [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.CreateDestroyObjects))]
    internal static class AnchorPatch
    {
        private static void Prefix()
        {
            GrapplingPoint anchor = GrapplingPoint.m_localGrappler;
            if (anchor == null || GrapplePlugin.RangeMultiplier.Value == 1f || !Hook.IsLocal(anchor.m_character)) return;
            Vector2s here = ZoneSystem.GetZone(ZNet.instance.GetReferencePosition());
            Vector2s there = ZoneSystem.GetZone(anchor.transform.position);
            SimulationDistance simulated = ZNet.instance.GetSyncedSimulationDistance();
            bool kept = simulated.IsClassic
                ? Mathf.Max(Mathf.Abs(here.x - there.x), Mathf.Abs(here.y - there.y)) <= simulated.NearSimulationDistance
                : ZoneSystem.instance.ZonesWithinRadius(here, there, simulated.NearSimulationDistance, false);
            if (!kept) anchor.Break(true);
        }
    }

    /// <summary>Cooldown, part 1: the pause after a shot before the reload may begin.</summary>
    [HarmonyPatch(typeof(Attack), nameof(Attack.ProjectileAttackTriggered))]
    internal static class ReloadDelayPatch
    {
        private static void Postfix(Attack __instance)
        {
            if (__instance.m_blockReloadTime <= 0f || !Hook.IsLocal(__instance.m_character) || !Hook.Is(__instance.m_weapon)) return;
            Player.m_localPlayer.m_blockReload = GrappleRules.Cooldown(__instance.m_blockReloadTime, GrapplePlugin.CooldownPercent.Value);
        }
    }

    /// <summary>Cooldown, part 2: the reload itself.</summary>
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetWeaponLoadingTime))]
    internal static class ReloadTimePatch
    {
        private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
        {
            if (GrapplePlugin.CooldownPercent.Value < 100 && Hook.Is(__instance))
                __result = GrappleRules.Cooldown(__result, GrapplePlugin.CooldownPercent.Value);
        }
    }

    /// <summary>Cooldown at (almost) 0%: loads the hook directly, under the game's own conditions, without queueing a reload.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.QueueReloadAction))]
    internal static class InstantReloadPatch
    {
        private static bool Prefix(Player __instance)
        {
            if (GrapplePlugin.CooldownPercent.Value >= 100 || !Hook.IsLocal(__instance)) return true;
            ItemDrop.ItemData weapon = __instance.GetCurrentWeapon();
            if (!Hook.Is(weapon) || !weapon.m_shared.m_attack.m_requiresReload || !GrappleRules.IsInstant(weapon.GetWeaponLoadingTime())) return true;

            bool blocked = __instance.m_grappling > 0f || __instance.m_blockReload > 0f || __instance.InAttack()
                || (__instance.m_running && !GrapplePlugin.ReloadWhileSprinting.Value);
            if (!blocked) __instance.SetWeaponLoaded(weapon);
            return false;
        }
    }

    /// <summary>Cooldown, part 3: the end of the reload animation, during which the loaded hook cannot be fired yet.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.SetWeaponLoaded))]
    internal static class LoadedPatch
    {
        internal static float Time;

        private static void Prefix(Player __instance, ItemDrop.ItemData weapon)
        {
            if (weapon != null && weapon != __instance.m_weaponLoaded && Hook.IsLocal(__instance)) Time = UnityEngine.Time.time;
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
    internal static class StartAttackPatch
    {
        internal static bool Ready;

        private static void Prefix(Humanoid __instance)
        {
            int percent = GrapplePlugin.CooldownPercent.Value;
            Ready = percent < 100 && Hook.IsLocal(__instance) && Player.m_localPlayer.m_weaponLoaded != null
                && Player.m_localPlayer.m_weaponLoaded == __instance.GetCurrentWeapon() && Hook.Is(__instance.GetCurrentWeapon())
                && Time.time - LoadedPatch.Time >= GrappleRules.Cooldown(GrappleRules.ReloadAnimationEnd, percent);
        }

        private static void Finalizer()
        {
            Ready = false;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.InMinorAction))]
    internal static class MinorActionPatch
    {
        private static void Postfix(ref bool __result)
        {
            if (StartAttackPatch.Ready) __result = false;
        }
    }

    /// <summary>Marks the time in which the game empties the action queue because the player sprints.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.CheckRun))]
    internal static class SprintPatch
    {
        internal static bool Checking;

        private static void Prefix(Player __instance)
        {
            Checking = GrapplePlugin.ReloadWhileSprinting.Value && Hook.IsLocal(__instance);
        }

        private static void Finalizer()
        {
            Checking = false;
        }
    }

    /// <summary>Sprinting still cancels everything else (equipping, other weapons' reloads); jumping and dodging still cancel all.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.ClearActionQueue))]
    internal static class KeepReloadPatch
    {
        private static bool Prefix(Player __instance)
        {
            if (!SprintPatch.Checking) return true;
            var queue = __instance.m_actionQueue;
            for (int i = queue.Count - 1; i >= 0; i--)
                if (queue[i].m_type != Player.MinorActionData.ActionType.Reload || !Hook.Is(queue[i].m_item))
                    queue.RemoveAt(i);
            return false;
        }
    }

    /// <summary>The reload animation limits the player to walking speed. Not while sprinting with the hook.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.InMinorActionSlowdown))]
    internal static class SprintSpeedPatch
    {
        private static void Postfix(Player __instance, ref bool __result)
        {
            if (__result && __instance.m_running && GrapplePlugin.ReloadWhileSprinting.Value && Hook.IsLocal(__instance)
                && Hook.Is(__instance.GetCurrentWeapon()))
                __result = false;
        }
    }
}
