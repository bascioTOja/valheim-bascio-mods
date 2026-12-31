using System;
using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>The numbers are sent over the network: do not change them after release. 3 was the flower of 1.3.0 to
    /// 1.4.1: do not use it again.</summary>
    public enum ChatEffect { BlowKiss = 1, Cupid = 2, Petals = 4, Fireflies = 5 }

    /// <summary>
    /// ;blowkiss ;cupid (fly to the player you look at) and ;petals ;fireflies (around you and nearby players): choosing the
    /// players, sending and receiving. What it looks like is in Gesture, EffectFlight and
    /// AmbientEffect.
    ///
    /// Sync works as in KissCommand: one routed RPC to everybody per command. Every client then plays the effect by itself and
    /// follows the target's position as it sees it. Nothing is created in the world: no ZDOs, no colliders, no damage.
    /// </summary>
    public static class ChatEffects
    {
        public const string RpcName = "CouplesEmotes_Effect";
        public const int ProtocolVersion = 1;
        /// <summary>Upper limit of the EffectRange and EffectRadius settings. Received effects beyond it (+ Slack for lag) are ignored.</summary>
        public const float MaxRange = 50f, MaxRadius = 20f;
        private const float Slack = 10f;
        private const float ReceiveCooldownPerSender = 0.5f;

        /// <summary>Half angle of the aiming cone, and the half height of a body that is added to it, so close players are not harder to hit.</summary>
        private const double ConeDegrees = 6.0, BodyHalfHeight = 0.9;

        private static readonly Dictionary<long, float> LastReceive = new Dictionary<long, float>();

        // ---------------------------------------------------------------- pure parts, tested offline

        public sealed class Message
        {
            public int Effect;
            public ZDOID Sender;
            public List<ZDOID> Players; // flights: the target or nobody; the others: everyone who gets the effect
            public Vector3 End;         // where a flight without a target ends
            public bool Animated;       // the sender makes the gesture first; versions before 1.5.0 do not send it
        }

        public static bool IsKnown(int effect) => Enum.IsDefined(typeof(ChatEffect), effect);

        public static bool IsFlight(ChatEffect effect) => effect == ChatEffect.BlowKiss || effect == ChatEffect.Cupid;

        public static ZPackage BuildPackage(Message m)
        {
            var pkg = new ZPackage();
            pkg.Write(ProtocolVersion);
            pkg.Write(m.Effect);
            pkg.Write(m.Sender);
            KissCommand.WriteIds(pkg, m.Players);
            WriteMetres(pkg, m.End.x);
            WriteMetres(pkg, m.End.y);
            WriteMetres(pkg, m.End.z);
            pkg.Write(m.Animated); // older versions do not read this far
            return pkg;
        }

        /// <summary>Returns null for an unknown version or a malformed package. The effect may still be one this version does not know.</summary>
        public static Message ReadPackage(ZPackage pkg)
        {
            try
            {
                if (pkg.ReadInt() != ProtocolVersion) return null;
                var m = new Message { Effect = pkg.ReadInt(), Sender = pkg.ReadZDOID(), Players = KissCommand.ReadIds(pkg) };
                if (m.Players == null) return null;
                m.End = new Vector3(pkg.ReadInt() / 100f, pkg.ReadInt() / 100f, pkg.ReadInt() / 100f);
                m.Animated = pkg.GetPos() < pkg.Size() && pkg.ReadBool();
                return m;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Whole centimetres: unlike a float they are never NaN or infinite, whatever the other side sends. A coordinate
        /// that does not fit ends up at the edge of the number range, which LimitEnd refuses.</summary>
        private static void WriteMetres(ZPackage pkg, float metres)
        {
            double cm = Math.Round(metres * 100.0);
            pkg.Write(cm > int.MinValue && cm < int.MaxValue ? (int)cm : int.MinValue);
        }

        /// <summary>Index of the player nearest to the middle of the screen, or -1. The angle is measured from the camera, the range
        /// from the player. <paramref name="mustBeAhead"/> skips players between the camera and the player's back.</summary>
        public static int ChooseTarget(Vector3 camera, Vector3 look, Vector3 self, IList<Vector3> bodies, float range,
            bool mustBeAhead, Func<int, bool> isVisible)
        {
            int best = -1;
            double bestAngle = double.MaxValue;
            for (int i = 0; i < bodies.Count; i++)
            {
                Vector3 fromSelf = bodies[i] - self, fromCamera = bodies[i] - camera;
                double distance = fromCamera.magnitude;
                if (!(fromSelf.magnitude <= range) || distance < 0.01) continue; // also skips NaN
                if (mustBeAhead && Vector3.Dot(fromSelf, look) <= 0f) continue;
                double cos = Vector3.Dot(fromCamera, look) / (distance * look.magnitude);
                double angle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, cos)));
                double allowed = ConeDegrees * Math.PI / 180.0 + Math.Atan(BodyHalfHeight / distance);
                if (angle > allowed || angle >= bestAngle || !isVisible(i)) continue;
                best = i;
                bestAngle = angle;
            }
            return best;
        }

        /// <summary>Shortens a received flight to the range set on this client. False if the end point makes no sense at all.</summary>
        public static bool LimitEnd(Vector3 start, ref Vector3 end, float range)
        {
            Vector3 way = end - start;
            float distance = way.magnitude;
            if (!(distance <= MaxRange + Slack)) return false;
            if (distance > range) end = start + way * (range / distance);
            return true;
        }

        // ---------------------------------------------------------------- sending

        /// <summary>Call once per session, for its new ZRoutedRpc.</summary>
        internal static void RegisterRpc()
        {
            LastReceive.Clear();
            ZRoutedRpc.instance.Register<ZPackage>(RpcName, OnRpc);
        }

        internal static void Send(ChatEffect effect)
        {
            var self = Player.m_localPlayer;
            var m = new Message { Effect = (int)effect, Sender = self.GetZDOID(), End = self.transform.position };
            if (IsFlight(effect))
            {
                var target = Aim(self, out m.End);
                m.Players = new List<ZDOID>();
                if (target != null) m.Players.Add(target.GetZDOID());
                m.Animated = Gesture.CanStart(self);
                if (m.Animated && effect == ChatEffect.BlowKiss) m.Animated = self.StartEmote("blowkiss", true); // everybody sees it
                else if (m.Animated) self.SetCrouch(false);
                Plugin.Debug($"Effect sent: {effect}, {(target != null ? "to a player" : "no target")}, {(m.Animated ? "animated" : "effect only")}, {Vector3.Distance(self.transform.position, m.End):0.0} m");
            }
            else
            {
                m.Players = ChatCommands.PlayersNear(self, Plugin.EffectRadius.Value);
                Plugin.Debug($"Effect sent: {effect}, {m.Players.Count} player(s) within {Plugin.EffectRadius.Value} m");
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RpcName, BuildPackage(m));
        }

        /// <summary>The player being looked at, or null; and where the flight goes: to that player, otherwise straight ahead to the
        /// first obstacle or the end of the range.</summary>
        private static Player Aim(Player self, out Vector3 end)
        {
            float range = Plugin.EffectRange.Value;
            Vector3 head = Head(self), camera = head, look = self.GetLookDir();
            var cam = Camera.main;
            if (cam != null) { camera = cam.transform.position; look = cam.transform.forward; }

            var players = new List<Player>();
            var bodies = new List<Vector3>();
            foreach (var p in Player.GetAllPlayers())
            {
                if (p == null || p == self || p.IsDead() || p.GetZDOID().IsNone()) continue;
                players.Add(p);
                bodies.Add(Body(p));
            }
            // The free camera may look at the pair from any side.
            int i = ChooseTarget(camera, look, Body(self), bodies, range, !GameCamera.InFreeFly(),
                n => !Blocked(head, Head(players[n]), out _) || !Blocked(head, bodies[n], out _));
            if (i >= 0)
            {
                end = Head(players[i]);
                return players[i];
            }

            // The camera is behind and above the player: find what it points at beyond the player, then fly there from the head.
            Vector3 from = camera + look * Mathf.Max(0f, Vector3.Dot(head - camera, look));
            Vector3 way = (Blocked(from, from + look * range, out var seen) ? seen : from + look * range) - head;
            if (way.sqrMagnitude < 0.25f || Vector3.Dot(way, look) <= 0f) way = look;
            way.Normalize();
            end = head + way * range;
            if (Blocked(head, end, out var hit)) end = hit - way * Mathf.Min(0.15f, Vector3.Distance(head, hit));
            return null;
        }

        private static bool Blocked(Vector3 from, Vector3 to, out Vector3 point)
        {
            bool blocked = Physics.Linecast(from, to, out var hit, SessionManager.GroundMask, QueryTriggerInteraction.Ignore);
            point = blocked ? hit.point : to;
            return blocked;
        }

        internal static Vector3 Head(Player p) => p.m_head != null ? p.m_head.position : p.transform.position + Vector3.up * 1.7f;

        /// <summary>About the chest. Not from the collider, which is not always active (beds, chairs).</summary>
        internal static Vector3 Body(Player p) => Vector3.Lerp(p.transform.position, Head(p), 0.7f);

        // ---------------------------------------------------------------- receiving

        private static void OnRpc(long sender, ZPackage pkg)
        {
            try
            {
                var m = ReadPackage(pkg);
                if (m == null || !IsKnown(m.Effect))
                {
                    Plugin.Debug($"Ignored {(m == null ? "a malformed effect" : "unknown effect " + m.Effect)} from peer {sender}");
                    return;
                }
                if (!Plugin.ShowEffects.Value) return;
                if (LastReceive.TryGetValue(sender, out float last) && Time.time - last < ReceiveCooldownPerSender) return;
                LastReceive[sender] = Time.time;

                var from = ChatCommands.FindPlayer(m.Sender);
                if (from == null) return; // not loaded on this client (too far away)
                var effect = (ChatEffect)m.Effect;
                if (IsFlight(effect)) ShowFlight(effect, from, m);
                else ShowAround(effect, from, m);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Showing an effect failed: " + e.Message);
            }
        }

        private static void ShowFlight(ChatEffect effect, Player from, Message m)
        {
            var target = m.Players.Count > 0 ? ChatCommands.FindPlayer(m.Players[0]) : null;
            if (target != null && (target == from || target.IsDead() || !IsNear(from, target, MaxRange))) target = null;
            Vector3 end = m.End;
            if (target == null && !LimitEnd(Head(from), ref end, Plugin.EffectRange.Value))
            {
                Plugin.Debug("Ignored an effect that ends too far away");
                return;
            }
            if (!m.Animated || !Gesture.Begin(effect, from, target, end)) EffectFlight.Launch(effect, from, target, end);
            Plugin.Debug($"Effect shown: {effect}, {(target != null ? "to a player" : "no target")}");
        }

        private static void ShowAround(ChatEffect effect, Player from, Message m)
        {
            int shown = 0;
            foreach (var id in m.Players)
            {
                var player = ChatCommands.FindPlayer(id);
                if (player == null || !IsNear(from, player, MaxRadius)) continue;
                if (effect == ChatEffect.Petals) AmbientEffect.Play<PetalsEffect>(player, Plugin.PetalsSeconds.Value);
                else AmbientEffect.Play<FirefliesEffect>(player, Plugin.FirefliesSeconds.Value);
                shown++;
            }
            Plugin.Debug($"Effect shown: {effect}, around {shown}/{m.Players.Count} player(s)");
        }

        private static bool IsNear(Player a, Player b, float distance) =>
            Vector3.Distance(a.transform.position, b.transform.position) <= distance + Slack;
    }
}
