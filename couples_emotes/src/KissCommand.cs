using System;
using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// ;kiss (also /kiss and "kiss" in the F5 console): hearts above the kissing player and every player within KissRadius
    /// of them, for everyone with the mod. It does not start the Kiss emote from the wheel. The input is handled in ChatCommands.
    ///
    /// Sync: one routed RPC to ZRoutedRpc.Everybody carrying the ZDOIDs of the chosen players. Vanilla handles it locally for
    /// the sender and the server forwards it to all other peers. A client or server without the mod ignores the unknown RPC.
    /// </summary>
    public static class KissCommand
    {
        public const string Name = "kiss";
        public const string RpcName = "CouplesEmotes_KissHearts";
        public const int ProtocolVersion = 1;
        public const int MaxTargets = 32;
        private const float ReceiveCooldownPerSender = 0.5f;

        private static readonly Dictionary<long, float> LastReceive = new Dictionary<long, float>();

        // ---------------------------------------------------------------- pure parts, tested offline

        public static ZPackage BuildPackage(IList<ZDOID> targets)
        {
            var pkg = new ZPackage();
            pkg.Write(ProtocolVersion);
            WriteIds(pkg, targets);
            return pkg;
        }

        /// <summary>Returns null for an unknown version or a malformed package.</summary>
        public static List<ZDOID> ReadPackage(ZPackage pkg)
        {
            try
            {
                return pkg.ReadInt() == ProtocolVersion ? ReadIds(pkg) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The count and the ids, at most MaxTargets.</summary>
        internal static void WriteIds(ZPackage pkg, IList<ZDOID> ids)
        {
            int count = Math.Min(ids.Count, MaxTargets);
            pkg.Write(count);
            for (int i = 0; i < count; i++) pkg.Write(ids[i]);
        }

        /// <summary>Returns null for a bad count; throws if the package is too short.</summary>
        internal static List<ZDOID> ReadIds(ZPackage pkg)
        {
            int count = pkg.ReadInt();
            if (count < 0 || count > MaxTargets) return null;
            var list = new List<ZDOID>(count);
            for (int i = 0; i < count; i++) list.Add(pkg.ReadZDOID());
            return list;
        }

        // ---------------------------------------------------------------- in game

        /// <summary>Call once per session, for its new ZRoutedRpc.</summary>
        internal static void RegisterRpc()
        {
            LastReceive.Clear();
            ZRoutedRpc.instance.Register<ZPackage>(RpcName, OnRpc);
        }

        /// <summary>Sends a kiss from the local player.</summary>
        internal static void Send()
        {
            var ids = ChatCommands.PlayersNear(Player.m_localPlayer, Plugin.KissRadius.Value);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RpcName, BuildPackage(ids));
            Plugin.Debug($"Kiss sent: {ids.Count} player(s) within {Plugin.KissRadius.Value} m");
        }

        private static void OnRpc(long sender, ZPackage pkg)
        {
            try
            {
                var ids = ReadPackage(pkg);
                if (ids == null)
                {
                    Plugin.Debug("Ignored a kiss with unknown version/malformed data from peer " + sender);
                    return;
                }
                if (!Plugin.ShowKissHearts.Value || ZNetScene.instance == null) return;
                if (LastReceive.TryGetValue(sender, out float last) && Time.time - last < ReceiveCooldownPerSender) return;
                LastReceive[sender] = Time.time;

                int shown = 0;
                foreach (var id in ids)
                {
                    var player = ChatCommands.FindPlayer(id);
                    if (player == null) continue; // not loaded on this client (too far away)
                    HeartsEffect.Play(player.transform, Plugin.KissHeartsSeconds.Value);
                    shown++;
                }
                Plugin.Debug($"Kiss from peer {sender}: hearts above {shown}/{ids.Count} player(s)");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Showing a kiss failed: " + e.Message);
            }
        }
    }
}
