using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// A posed body is held at its planned spot every physics step. If that spot overlaps furniture, a wall or a rock,
    /// physics pushes the body out and the pin pulls it back, which looks like shaking.
    /// While the local player is posed, collision with such objects is ignored; it is restored at the end.
    /// Whatever the player stands on is never ignored, so nobody falls through a floor.
    /// </summary>
    internal static class ObstacleCollision
    {
        private const float MinPenetration = 0.001f;
        private const float FloorNormalY = 0.7f; // pushed mostly upwards = floor

        private static readonly Collider[] Hits = new Collider[64];
        private static readonly List<Collider> Ignored = new List<Collider>();
        private static Collider _body;

        internal static void Step(Player player)
        {
            var body = player.m_collider;
            if (body == null) return;
            Vector3 pos = player.transform.position;
            Quaternion rot = player.transform.rotation;

            Vector3 center = player.transform.TransformPoint(body.center);
            Vector3 half = player.transform.up * Mathf.Max(0f, body.height * 0.5f - body.radius);
            int n = Physics.OverlapCapsuleNonAlloc(center - half, center + half, body.radius, Hits,
                SessionManager.ObstacleMask, QueryTriggerInteraction.Ignore);
            if (n == 0) return;

            Collider ground = Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out var hit, 3f,
                SessionManager.GroundMask, QueryTriggerInteraction.Ignore) ? hit.collider : null;
            for (int i = 0; i < n; i++)
            {
                var other = Hits[i];
                // Already ignored = by us, or by someone else whose setting must survive Restore().
                if (other == body || other == ground || Physics.GetIgnoreCollision(body, other)) continue;
                if (!Physics.ComputePenetration(body, pos, rot, other, other.transform.position, other.transform.rotation,
                        out Vector3 dir, out float depth)) continue;
                if (depth < MinPenetration || dir.y > FloorNormalY) continue;
                Physics.IgnoreCollision(body, other, true);
                _body = body;
                Ignored.Add(other);
                Plugin.Debug($"ignoring obstacle {other.name} ({depth:0.00} m into the body)");
            }
        }

        internal static void Restore()
        {
            foreach (var other in Ignored)
                if (_body != null && other != null) Physics.IgnoreCollision(_body, other, false);
            Ignored.Clear();
            _body = null;
        }
    }
}
