using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// The mod's chat commands (";name", also "/name", and "name" in the F5 console, unless the game has an emote with that
    /// name): one table, one prefix on the chat input
    /// and one shared cooldown. What a command sends and shows is in KissCommand and ChatEffects.
    /// </summary>
    public static class ChatCommands
    {
        private const float Cooldown = 1.0f;
        private static float _lastRun = -100f;

        public sealed class Command
        {
            public readonly string Name, Help;
            /// <summary>The game has its own emote with this name: "/name" and the console command stay the game's.</summary>
            public readonly bool IsGameEmote;
            internal readonly Func<bool> Enabled;
            internal readonly Action Send; // from the local player, who exists

            internal Command(string name, string help, Func<bool> enabled, Action send, bool isGameEmote = false)
            {
                Name = name;
                Help = help;
                Enabled = enabled;
                Send = send;
                IsGameEmote = isGameEmote;
            }
        }

        public static readonly Command[] All =
        {
            new Command(KissCommand.Name, "hearts above you and nearby players", () => Plugin.EnableKiss.Value, KissCommand.Send),
            Effect("blowkiss", "a heart flies to the player you look at", ChatEffect.BlowKiss, isGameEmote: true),
            Effect("cupid", "Cupid's arrow flies to the player you look at", ChatEffect.Cupid),
            Effect("flower", "a flower flies to the player you look at", ChatEffect.Flower),
            Effect("petals", "rose petals fall on you and nearby players", ChatEffect.Petals),
            Effect("fireflies", "fireflies around you and nearby players", ChatEffect.Fireflies),
        };

        private static Command Effect(string name, string help, ChatEffect effect, bool isGameEmote = false) =>
            new Command(name, help, () => Plugin.EnableEffects.Value, () => ChatEffects.Send(effect), isGameEmote);

        /// <summary>The command in ";name" or "/name", alone or followed by whitespace and any text, otherwise null. The command
        /// character has to be the first character: " ;kiss", "hey ;kiss" and ";kissx" are not commands.</summary>
        public static Command Find(string raw)
        {
            if (string.IsNullOrEmpty(raw) || (raw[0] != '/' && raw[0] != ';')) return null;
            foreach (var c in All)
            {
                if (c.IsGameEmote && raw[0] == '/') continue;
                int end = 1 + c.Name.Length;
                if (string.Compare(raw, 1, c.Name, 0, c.Name.Length, StringComparison.OrdinalIgnoreCase) == 0
                    && (raw.Length == end || char.IsWhiteSpace(raw[end]))) return c;
            }
            return null;
        }

        /// <summary>Takes the line before the game and Server Devcommands (which splits chat at ';') see it.</summary>
        [HarmonyPatch(typeof(Chat), nameof(Chat.InputText))]
        private static class Chat_InputText_Patch
        {
            private static bool Prefix(Chat __instance)
            {
                try
                {
                    var command = Find(__instance.m_input.text);
                    if (command == null || !command.Enabled()) return true;
                    Run(command);
                    return false;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("A chat command failed, message handled by the game: " + e.Message);
                    return true;
                }
            }
        }

        internal static void RunFromConsole(Command command, Terminal context)
        {
            if (!command.Enabled()) context.AddString($"Couples Emotes: the {command.Name} command is turned off in the settings");
            else if (Player.m_localPlayer == null) context.AddString(command.Name + ": join a world first");
            else Run(command);
        }

        /// <summary>Repeats within the cooldown are silently ignored.</summary>
        private static void Run(Command command)
        {
            if (Player.m_localPlayer == null || ZRoutedRpc.instance == null || Time.time - _lastRun < Cooldown) return;
            _lastRun = Time.time;
            command.Send();
        }

        // ---------------------------------------------------------------- shared by the commands

        /// <summary>The player and everyone within the radius.</summary>
        internal static List<ZDOID> PlayersNear(Player self, float radius)
        {
            var players = new List<Player>();
            Player.GetPlayersInRange(self.transform.position, radius, players);
            if (!players.Contains(self)) players.Insert(0, self);

            var ids = new List<ZDOID>();
            foreach (var p in players)
            {
                if (p == null) continue;
                var id = p.GetZDOID();
                if (!id.IsNone() && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        /// <summary>Null if the player is not loaded on this client (too far away).</summary>
        internal static Player FindPlayer(ZDOID id)
        {
            var go = ZNetScene.instance == null ? null : ZNetScene.instance.FindInstance(id);
            return go == null ? null : go.GetComponent<Player>();
        }
    }
}
