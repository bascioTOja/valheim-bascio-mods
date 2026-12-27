using System;

namespace ValheimChatFixer
{
    /// <summary>
    /// The mod's own chat commands (;shrug, ;kiss). Parsing is pure (no Unity) so it is tested offline;
    /// execution goes through <see cref="Sink"/>, which the plugin points at the in-game implementation.
    /// </summary>
    public static class ChatCommands
    {
        public const string Shrug = "shrug";
        public const string Kiss = "kiss";

        /// <summary>¯\_(ツ)_/¯</summary>
        public const string ShrugText = "¯\\_(ツ)_/¯";

        /// <summary>Executes a matched command (name, rest of the line). Replaced in offline tests.</summary>
        public static Action<string, string> Sink;

        public static bool IsEnabled(string command)
        {
            if (string.Equals(command, Shrug, StringComparison.Ordinal)) return Settings.EnableShrug;
            if (string.Equals(command, Kiss, StringComparison.Ordinal)) return Settings.EnableKiss;
            return false;
        }

        /// <summary>
        /// Matches "&lt;command char&gt;&lt;name&gt;[ whitespace rest]" where the command character is the FIRST character
        /// of the raw chat input (same rule as everywhere in this mod) and name is one of the mod's enabled commands
        /// (case-insensitive). ";shrugx", " ;shrug" and "hej ;shrug" do not match.
        /// </summary>
        public static bool TryMatch(string raw, string commandChars, out string command, out string rest)
        {
            command = null;
            rest = "";
            if (!ChatText.StartsWithCommandChar(raw, commandChars) || raw.Length < 2)
                return false;

            int end = 1;
            while (end < raw.Length && !char.IsWhiteSpace(raw[end]))
                end++;
            string name = raw.Substring(1, end - 1).ToLowerInvariant();
            if (!IsEnabled(name))
                return false;

            command = name;
            rest = end < raw.Length ? raw.Substring(end).Trim() : "";
            return true;
        }

        /// <summary>
        /// Text sent for ;shrug. Extra text is put BEFORE the shrug (as in Discord): ";shrug no cóż" -> "no cóż ¯\_(ツ)_/¯".
        /// The extra text is taken literally, including ';', '&lt;' and '&gt;'.
        /// </summary>
        public static string BuildShrugMessage(string rest)
        {
            rest = rest == null ? "" : rest.Trim();
            return rest.Length == 0 ? ShrugText : rest + " " + ShrugText;
        }

        /// <summary>Runs a command through the sink. Returns false when there is nothing to run it.</summary>
        public static bool Execute(string command, string rest)
        {
            var sink = Sink;
            if (sink == null)
                return false;
            sink(command, rest ?? "");
            return true;
        }
    }
}
