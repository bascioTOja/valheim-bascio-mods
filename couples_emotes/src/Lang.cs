namespace CouplesEmotes
{
    /// <summary>Texts in the language selected in the game's settings, English for languages the mod does not have.
    /// Looked up at the moment of display, so changing the language needs no restart.</summary>
    internal static class Lang
    {
        internal static string T(string key, params object[] args)
        {
            string text = LangTable.Get(Localization.instance?.GetSelectedLanguage(), key);
            return args.Length == 0 ? text : string.Format(text, args);
        }
    }
}
