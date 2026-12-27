using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ValheimChatFixer
{
    /// <summary>
    /// Wiring of ;shrug and ;kiss into the game:
    /// - chat input starting with a command character is intercepted in Chat.InputText (see ChatPatches.InputTextPrefix),
    ///   before Server Devcommands could split it at ';';
    /// - the same names are registered as Terminal.ConsoleCommand so the F5 console, key binds and aliases can use them;
    /// - the kiss RPC is registered on every Game.Start (a new ZRoutedRpc exists per session).
    /// </summary>
    public static class CommandPatches
    {
        public static bool ConsoleCommandsRegistered;

        public static void Apply(Harmony harmony)
        {
            ChatCommands.Sink = Run;

            var initTerminal = AccessTools.DeclaredMethod(typeof(Terminal), "InitTerminal");
            if (initTerminal != null)
                harmony.Patch(initTerminal, postfix: new HarmonyMethod(typeof(CommandPatches), "InitTerminalPostfix"));
            RegisterConsoleCommands(); // in case the terminal was already initialised before this plugin loaded

            var gameStart = AccessTools.DeclaredMethod(typeof(Game), "Start");
            if (gameStart != null)
                harmony.Patch(gameStart, postfix: new HarmonyMethod(typeof(CommandPatches), "GameStartPostfix"));
            else
                ChatPatches.Warn("Game.Start not found - kiss hearts RPC will be registered on first use only.");
        }

        private static void InitTerminalPostfix() { RegisterConsoleCommands(); }

        private static void GameStartPostfix()
        {
            try { KissHearts.RegisterRpc(); }
            catch (Exception e) { ChatPatches.Warn("Registering the kiss RPC failed: " + e.Message); }
        }

        private static void RegisterConsoleCommands()
        {
            if (ConsoleCommandsRegistered)
                return;
            var commands = AccessTools.Field(typeof(Terminal), "commands").GetValue(null) as Dictionary<string, Terminal.ConsoleCommand>;
            if (commands == null || commands.Count == 0)
                return; // terminal not initialised yet; the InitTerminal postfix will call again
            ConsoleCommandsRegistered = true;
            Register(commands, ChatCommands.Shrug, "[Chat Fixer] shrug [text] - says \"[text] " + ChatCommands.ShrugText + "\" in chat");
            Register(commands, ChatCommands.Kiss, "[Chat Fixer] kiss - hearts above you and players within the configured radius");
        }

        private static void Register(Dictionary<string, Terminal.ConsoleCommand> commands, string name, string description)
        {
            if (commands.ContainsKey(name))
            {
                // Never overwrite another mod's command. ;name in chat still works (handled before the command table).
                ChatPatches.Warn("Console command '" + name + "' already exists (another mod) - not replaced; ;" + name + " in chat still works.");
                return;
            }
            new Terminal.ConsoleCommand(name, description, args => Run(name, args.ArgsAll));
        }

        /// <summary>In-game execution of a mod command.</summary>
        public static void Run(string command, string rest)
        {
            try
            {
                if (!ChatCommands.IsEnabled(command))
                {
                    Say("Chat Fixer: command '" + command + "' is disabled in the config.");
                    return;
                }
                ChatPatches.Debug("Running command '" + command + "' rest=\"" + rest + "\"");
                if (command == ChatCommands.Shrug)
                {
                    if (Chat.instance == null || Player.m_localPlayer == null) { Say("shrug: join a world first"); return; }
                    Chat.instance.SendText(Talker.Type.Normal, ChatCommands.BuildShrugMessage(rest));
                }
                else if (command == ChatCommands.Kiss)
                {
                    string status = KissHearts.Trigger();
                    if (status != null) Say(status);
                }
            }
            catch (Exception e)
            {
                ChatPatches.Warn("Command '" + command + "' failed: " + e.Message);
            }
        }

        private static void Say(string line)
        {
            if (Chat.instance != null) Chat.instance.AddString(line);
        }
    }
}
