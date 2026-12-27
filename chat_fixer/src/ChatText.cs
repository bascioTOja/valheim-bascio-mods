using System.Text;

namespace ValheimChatFixer
{
    /// <summary>Pure text helpers (no Unity, no Harmony) so they can be unit-tested offline.</summary>
    public static class ChatText
    {
        /// <summary>
        /// U+200B ZERO WIDTH SPACE. TextMeshPro always synthesises a zero-width glyph for it
        /// (TMP_FontAsset.AddSynthesizedCharactersAndFaceMetrics), so it never renders as a box.
        /// </summary>
        public const char ZeroWidthSpace = '​';

        /// <summary>
        /// Makes a chat text safe for a TextMeshPro field with rich text enabled while keeping the characters
        /// visible: every '&lt;' is followed by a zero-width space, so it can never open a rich-text tag
        /// ("&lt;color=red&gt;" is shown as text). '&gt;' cannot open a tag and is left as is.
        /// </summary>
        public static string EscapeRichText(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0)
                return text;

            var sb = new StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                sb.Append(c);
                if (c == '<')
                    sb.Append(ZeroWidthSpace);
            }
            return sb.ToString();
        }

        /// <summary>True when the first character of the raw chat input is one of the command characters.</summary>
        public static bool StartsWithCommandChar(string raw, string commandChars)
        {
            if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(commandChars))
                return false;
            return commandChars.IndexOf(raw[0]) >= 0;
        }

        /// <summary>
        /// True when the raw chat input is an ordinary chat message (not a command): not empty, and its very
        /// first character is not a command character. A leading space therefore makes the message plain.
        /// </summary>
        public static bool IsPlainChatMessage(string raw, string commandChars)
        {
            return !string.IsNullOrEmpty(raw) && !StartsWithCommandChar(raw, commandChars);
        }
    }
}
