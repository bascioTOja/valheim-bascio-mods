using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimChatFixer
{
    /// <summary>
    /// ;kiss - hearts above the kissing player and every player within KissRadius of them, for everyone with the mod.
    ///
    /// Sync: one routed RPC to ZRoutedRpc.Everybody carrying the ZDOIDs of the chosen players. Vanilla handles it
    /// locally for the sender and the server forwards it to all other peers. A client or server WITHOUT the mod
    /// does not know the method hash and silently ignores it (ZRoutedRpc.HandleRoutedRPC: unknown hash -> nothing),
    /// so players without the mod are not affected - they simply see no hearts.
    /// </summary>
    public static class KissHearts
    {
        public const string RpcName = "ValheimChatFixer_KissHearts";
        public const int ProtocolVersion = 1;
        public const int MaxTargets = 32;
        public const float SendCooldown = 1.0f;
        public const float ReceiveCooldownPerSender = 0.5f;

        private static ZRoutedRpc _registeredOn;
        private static float _lastSend = -100f;
        private static readonly Dictionary<long, float> LastReceive = new Dictionary<long, float>();

        public static void RegisterRpc()
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null || ReferenceEquals(rpc, _registeredOn))
                return;
            rpc.Register<ZPackage>(RpcName, OnRpc);
            _registeredOn = rpc;
            LastReceive.Clear();
            ChatPatches.Debug("Kiss RPC registered");
        }

        // ------------------------------------------------------------------ package (pure, tested offline)

        public static ZPackage BuildPackage(IList<ZDOID> targets)
        {
            var pkg = new ZPackage();
            pkg.Write(ProtocolVersion);
            int count = Math.Min(targets.Count, MaxTargets);
            pkg.Write(count);
            for (int i = 0; i < count; i++)
                pkg.Write(targets[i]);
            return pkg;
        }

        /// <summary>Reads a kiss package; returns null for an unknown version or a malformed package.</summary>
        public static List<ZDOID> ReadPackage(ZPackage pkg)
        {
            try
            {
                int version = pkg.ReadInt();
                if (version != ProtocolVersion)
                    return null;
                int count = pkg.ReadInt();
                if (count < 0 || count > MaxTargets)
                    return null;
                var list = new List<ZDOID>(count);
                for (int i = 0; i < count; i++)
                    list.Add(pkg.ReadZDOID());
                return list;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------ in game

        /// <summary>Sends a kiss from the local player. Returns a short status line for the chat.</summary>
        public static string Trigger()
        {
            var self = Player.m_localPlayer;
            if (self == null)
                return "kiss: no local player (join a world first)";
            if (ZRoutedRpc.instance == null)
                return "kiss: not connected";
            if (Time.time - _lastSend < SendCooldown)
                return null; // silently ignore spam

            RegisterRpc();
            float radius = Mathf.Clamp(Settings.KissRadius, 0f, 20f);
            var players = new List<Player>();
            Player.GetPlayersInRange(self.transform.position, radius, players); // 3D distance from the kisser
            if (!players.Contains(self))
                players.Insert(0, self);

            var ids = new List<ZDOID>();
            foreach (var p in players)
            {
                if (p == null) continue;
                var id = p.GetZDOID();
                if (!id.IsNone() && !ids.Contains(id)) ids.Add(id);
            }

            _lastSend = Time.time;
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RpcName, BuildPackage(ids));
            ChatPatches.Debug(string.Format("Kiss sent: {0} player(s) within {1} m", ids.Count, radius));
            return null;
        }

        private static void OnRpc(long sender, ZPackage pkg)
        {
            try
            {
                var ids = ReadPackage(pkg);
                if (ids == null)
                {
                    ChatPatches.Debug("Ignored kiss RPC with unknown version/malformed data from peer " + sender);
                    return;
                }
                if (!Settings.ShowKissHearts || ZNetScene.instance == null)
                    return;
                float last;
                if (LastReceive.TryGetValue(sender, out last) && Time.time - last < ReceiveCooldownPerSender)
                    return;
                LastReceive[sender] = Time.time;

                int shown = 0;
                foreach (var id in ids)
                {
                    var go = ZNetScene.instance.FindInstance(id);
                    var player = go == null ? null : go.GetComponent<Player>();
                    if (player == null) continue; // not loaded on this client (too far away)
                    HeartsEffect.Play(player.transform, Settings.KissHeartsSeconds);
                    shown++;
                }
                ChatPatches.Debug(string.Format("Kiss from peer {0}: hearts above {1}/{2} player(s)", sender, shown, ids.Count));
            }
            catch (Exception e)
            {
                ChatPatches.Warn("Kiss RPC failed: " + e.Message);
            }
        }
    }
}
