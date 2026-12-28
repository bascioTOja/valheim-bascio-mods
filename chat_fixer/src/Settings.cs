namespace ValheimChatFixer
{
    /// <summary>
    /// Current option values. The plugin copies its BepInEx config entries here (and keeps them in sync),
    /// so the patch code and the offline tests do not depend on BepInEx's config system.
    /// </summary>
    public static class Settings
    {
        /// <summary>Commands are recognised only when a command character is the FIRST character of the message.</summary>
        public static bool CommandsOnlyAtStart = true;

        /// <summary>Characters that mark a chat message as a command when they are the first character.</summary>
        public static string CommandStartChars = "/;";

        /// <summary>Show '&lt;' and '&gt;' literally in chat instead of replacing them with spaces.</summary>
        public static bool KeepAngleBrackets = true;

        /// <summary>
        /// Ordinary chat messages are not rewritten by Server Devcommands' text syntax
        /// ("cond?a:b" per word, "&lt;input&gt;" prompts).
        /// </summary>
        public static bool LiteralPlainMessages = true;

        /// <summary>;shrug / /shrug / console "shrug".</summary>
        public static bool EnableShrug = true;

        /// <summary>Verbose logging to the BepInEx log.</summary>
        public static bool DebugLogging = false;
    }
}
