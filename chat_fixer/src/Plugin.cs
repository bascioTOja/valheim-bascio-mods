using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace ValheimChatFixer
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(ChatPatches.ServerDevcommandsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ChatPatches.ChatterGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInProcess("valheim.exe")]
    public class ChatFixerPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "valheim.chatfixer";
        public const string PluginName = "Chat Fixer";
        public const string PluginVersion = "1.3.0";

        private Harmony _harmony;
        private ConfigEntry<bool> _commandsOnlyAtStart;
        private ConfigEntry<string> _commandStartChars;
        private ConfigEntry<bool> _keepAngleBrackets;
        private ConfigEntry<bool> _debugLogging;
        private ConfigEntry<bool> _literalPlainMessages;
        private ConfigEntry<bool> _enableShrug;

        private void Awake()
        {
            _commandsOnlyAtStart = Config.Bind("General", "CommandsOnlyAtStart", true,
                "A chat message is treated as a command only when its FIRST character is a command character. " +
                "A ';' later in the message (e.g. 'smutno mi ;_;') stays part of the message.");
            _commandStartChars = Config.Bind("General", "CommandStartChars", "/;",
                "Characters that make a chat message a command when they are its first character.");
            _keepAngleBrackets = Config.Bind("General", "KeepAngleBrackets", true,
                "Show '<' and '>' literally in chat instead of spaces. Rich-text tags typed in chat are shown as text, not applied.");
            _literalPlainMessages = Config.Bind("General", "LiteralPlainMessages", true,
                "Ordinary chat messages (not starting with a command character) are sent exactly as typed: Server Devcommands' " +
                "'condition?a:b' word syntax and '<input>' prompts are not applied to them. Fixes messages like 'test:cos?' not being sent.");
            _debugLogging = Config.Bind("Debug", "DebugLogging", false,
                "Write detailed debug messages (including chat texts) to the BepInEx log.");
            _enableShrug = Config.Bind("Commands", "EnableShrug", true,
                "Enable ;shrug (also /shrug and console 'shrug'): says '[text] " + ChatCommands.ShrugText + "' in chat.");

            SyncSettings();
            Config.SettingChanged += OnSettingChanged; // any entry of this plugin's config changed (file reload, F1 manager)

            ChatPatches.Log = Logger;
            _harmony = new Harmony(PluginGuid);
            ChatPatches.Apply(_harmony,
                FindPluginAssembly(ChatPatches.ServerDevcommandsGuid),
                FindPluginAssembly(ChatPatches.ChatterGuid));
            CommandPatches.Apply(_harmony);
        }

        private void OnDestroy()
        {
            if (_harmony != null)
                _harmony.UnpatchSelf();
        }

        private void OnSettingChanged(object sender, EventArgs e)
        {
            SyncSettings();
        }

        private void SyncSettings()
        {
            Settings.CommandsOnlyAtStart = _commandsOnlyAtStart.Value;
            Settings.CommandStartChars = _commandStartChars.Value ?? "";
            Settings.KeepAngleBrackets = _keepAngleBrackets.Value;
            Settings.DebugLogging = _debugLogging.Value;
            Settings.LiteralPlainMessages = _literalPlainMessages.Value;
            Settings.EnableShrug = _enableShrug.Value;
        }

        private static Assembly FindPluginAssembly(string guid)
        {
            PluginInfo info;
            if (Chainloader.PluginInfos.TryGetValue(guid, out info) && info != null && info.Instance != null)
                return info.Instance.GetType().Assembly;
            return null;
        }
    }
}
