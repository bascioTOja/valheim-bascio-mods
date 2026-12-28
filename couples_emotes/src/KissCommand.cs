using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// ;kiss (also /kiss and "kiss" in the F5 console): hearts above the kissing player and every player within KissRadius
    /// of them, for everyone with the mod. It does not start the Kiss emote from the wheel.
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
        private const float SendCooldown = 1.0f;
        private const float ReceiveCooldownPerSender = 0.5f;

        private static float _lastSend = -100f;
        private static readonly Dictionary<long, float> LastReceive = new Dictionary<long, float>();

        // ---------------------------------------------------------------- pure parts, tested offline

        /// <summary>True for "/kiss" or ";kiss", alone or followed by whitespace and any text. The command character has to be
        /// the first character: " ;kiss", "hey ;kiss" and ";kissx" are not the command.</summary>
        public static bool IsKiss(string raw)
        {
            if (string.IsNullOrEmpty(raw) || (raw[0] != '/' && raw[0] != ';')) return false;
            int end = 1 + Name.Length;
            return string.Compare(raw, 1, Name, 0, Name.Length, StringComparison.OrdinalIgnoreCase) == 0
                && (raw.Length == end || char.IsWhiteSpace(raw[end]));
        }

        public static ZPackage BuildPackage(IList<ZDOID> targets)
        {
            var pkg = new ZPackage();
            pkg.Write(ProtocolVersion);
            int count = Math.Min(targets.Count, MaxTargets);
            pkg.Write(count);
            for (int i = 0; i < count; i++) pkg.Write(targets[i]);
            return pkg;
        }

        /// <summary>Returns null for an unknown version or a malformed package.</summary>
        public static List<ZDOID> ReadPackage(ZPackage pkg)
        {
            try
            {
                if (pkg.ReadInt() != ProtocolVersion) return null;
                int count = pkg.ReadInt();
                if (count < 0 || count > MaxTargets) return null;
                var list = new List<ZDOID>(count);
                for (int i = 0; i < count; i++) list.Add(pkg.ReadZDOID());
                return list;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---------------------------------------------------------------- in game

        /// <summary>Takes the line before the game and Server Devcommands (which splits chat at ';') see it.</summary>
        [HarmonyPatch(typeof(Chat), nameof(Chat.InputText))]
        private static class Chat_InputText_Patch
        {
            private static bool Prefix(Chat __instance)
            {
                try
                {
                    if (!Plugin.EnableKiss.Value || !IsKiss(__instance.m_input.text)) return true;
                    Trigger();
                    return false;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("The kiss command failed, message handled by the game: " + e.Message);
                    return true;
                }
            }
        }

        /// <summary>Call once per session, for its new ZRoutedRpc.</summary>
        internal static void RegisterRpc()
        {
            LastReceive.Clear();
            ZRoutedRpc.instance.Register<ZPackage>(RpcName, OnRpc);
        }

        internal static void RunFromConsole(Terminal context)
        {
            if (!Plugin.EnableKiss.Value) context.AddString("Couples Emotes: the kiss command is turned off in the settings");
            else if (Player.m_localPlayer == null) context.AddString("kiss: join a world first");
            else Trigger();
        }

        /// <summary>Sends a kiss from the local player. Repeats within the cooldown are silently ignored.</summary>
        private static void Trigger()
        {
            var self = Player.m_localPlayer;
            if (self == null || ZRoutedRpc.instance == null || Time.time - _lastSend < SendCooldown) return;

            var players = new List<Player>();
            Player.GetPlayersInRange(self.transform.position, Plugin.KissRadius.Value, players);
            if (!players.Contains(self)) players.Insert(0, self);

            var ids = new List<ZDOID>();
            foreach (var p in players)
            {
                if (p == null) continue;
                var id = p.GetZDOID();
                if (!id.IsNone() && !ids.Contains(id)) ids.Add(id);
            }

            _lastSend = Time.time;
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
                    var go = ZNetScene.instance.FindInstance(id);
                    var player = go == null ? null : go.GetComponent<Player>();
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
