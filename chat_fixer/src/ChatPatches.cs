using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using HarmonyLib;

namespace ValheimChatFixer
{
    /// <summary>
    /// All Harmony patches. They are applied by hand (not with attributes) so that targets inside other
    /// mods are patched only when those mods are installed, and nothing is logged as an error when they are not.
    /// </summary>
    public static class ChatPatches
    {
        public const string ServerDevcommandsGuid = "server_devcommands";
        public const string ChatterGuid = "redseiko.valheim.chatter";

        /// <summary>Null in the offline tests: messages then go to the console.</summary>
        public static ManualLogSource Log;

        /// <summary>Used when Log is null (offline tests).</summary>
        public static Action<string> FallbackWriter;

        // Diagnostics (also read by the offline tests).
        public static int VanillaReplaceCallsPatched;
        public static int ChatterRegexCallsPatched;
        public static bool ChatterUsesGameText;
        public static bool InputTextPatched;
        public static bool ServerDevcommandsSplitPatched;
        public static bool ServerDevcommandsCheckLogicPatched;
        public static bool ServerDevcommandsPlaceholdersPatched;

        private static FieldInfo _terminalInputField;

        // > 0 while Chat.InputText is handling an ordinary (non-command) chat message.
        [ThreadStatic] private static int _plainMessageDepth;

        public static bool IsProcessingPlainMessage { get { return _plainMessageDepth > 0; } }

        public static void Apply(Harmony harmony, Assembly serverDevcommands, Assembly chatter)
        {
            // 1) Chat.InputText: note whether what the player typed is an ordinary message or a command.
            var inputText = AccessTools.DeclaredMethod(typeof(Chat), "InputText");
            _terminalInputField = AccessTools.Field(typeof(Terminal), "m_input");
            if (inputText != null && _terminalInputField != null)
            {
                harmony.Patch(inputText,
                    prefix: new HarmonyMethod(typeof(ChatPatches), "InputTextPrefix") { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(ChatPatches), "InputTextFinalizer"));
                InputTextPatched = true;
            }
            else
            {
                Warn("Chat.InputText or Terminal.m_input not found - the ';' fix is inactive.");
            }

            // 2) Server Devcommands: "Multiple commands per line" splits every chat line at ';'.
            if (serverDevcommands != null)
            {
                var multi = serverDevcommands.GetType("ServerDevcommands.MultiCommands", false);
                var split = multi == null ? null : AccessTools.DeclaredMethod(multi, "Split", new[] { typeof(string) });
                if (split != null && split.ReturnType == typeof(string[]))
                {
                    harmony.Patch(split, prefix: new HarmonyMethod(typeof(ChatPatches), "SplitPrefix") { priority = Priority.First });
                    ServerDevcommandsSplitPatched = true;
                }
                else
                {
                    Warn("Server Devcommands is installed but MultiCommands.Split(string) was not found - ';' in chat may still be split.");
                }

                // 2b) Server Devcommands rewrites every word of the line with its "condition?a:b" syntax
                //     (TryRunCommand.CheckLogic -> Parse.Logic). A word with '?' followed by ':'-less text throws
                //     IndexOutOfRangeException ("test:cos?", "http://x?y") and the message is lost; "a?b:c" becomes "c".
                var trc = serverDevcommands.GetType("ServerDevcommands.TryRunCommand", false);
                var checkLogic = trc == null ? null : AccessTools.DeclaredMethod(trc, "CheckLogic", new[] { typeof(string) });
                if (checkLogic != null && checkLogic.ReturnType == typeof(string))
                {
                    harmony.Patch(checkLogic, prefix: new HarmonyMethod(typeof(ChatPatches), "CheckLogicPrefix") { priority = Priority.First });
                    ServerDevcommandsCheckLogicPatched = true;
                }
                else
                {
                    Warn("Server Devcommands is installed but TryRunCommand.CheckLogic(string) was not found - words like 'a:b?' may still break chat messages.");
                }

                // 2c) Server Devcommands treats "<input>" / "<input_x>" anywhere in the line as a prompt placeholder.
                var tu = serverDevcommands.GetType("ServerDevcommands.TerminalUtils", false);
                var placeholders = tu == null ? null : AccessTools.DeclaredMethod(tu, "TryResolveInputPlaceholders", new[] { typeof(Terminal), typeof(string) });
                if (placeholders != null && placeholders.ReturnType == typeof(bool))
                {
                    harmony.Patch(placeholders, prefix: new HarmonyMethod(typeof(ChatPatches), "InputPlaceholdersPrefix") { priority = Priority.First });
                    ServerDevcommandsPlaceholdersPatched = true;
                }
                else
                {
                    Warn("Server Devcommands is installed but TerminalUtils.TryResolveInputPlaceholders was not found - '<input>' in chat may still open a prompt.");
                }
            }
            else
            {
                Info("Server Devcommands is not installed - nothing splits chat at ';', no patch needed for it.");
            }

            // 3) Vanilla: Chat.OnNewChatMessage (its permission-check callback) does text.Replace('<',' ').Replace('>',' ').
            foreach (var method in FindVanillaAngleBracketReplacers())
                harmony.Patch(method, transpiler: new HarmonyMethod(typeof(ChatPatches), "VanillaReceiveTranspiler"));
            if (VanillaReplaceCallsPatched == 0)
                Warn("The vanilla '<'/'>' replacement in Chat.OnNewChatMessage was not found - nothing patched there.");

            // 4) Chatter up to 2.13: its OnNewChatMessage prefix does Regex.Replace(text, "(<|>)", " ") for its own chat panel.
            //    Chatter 2.14+ has no such prefix: it hooks the vanilla callback after the replacement patched in step 3.
            if (chatter != null)
            {
                var chatPatch = chatter.GetType("Chatter.ChatPatch", false);
                var prefix = chatPatch == null ? null : AccessTools.DeclaredMethod(chatPatch, "OnNewChatMessagePrefix");
                if (prefix != null)
                    harmony.Patch(prefix, transpiler: new HarmonyMethod(typeof(ChatPatches), "ChatterTranspiler"));
                else
                    ChatterUsesGameText = chatPatch != null && chatPatch.GetNestedType("OnNewChatMessageDelegatePatch", AccessTools.all) != null;
                if (ChatterRegexCallsPatched == 0 && !ChatterUsesGameText)
                    Warn("Chatter is installed but its '<'/'>' filter was not found - Chatter's chat panel may still show spaces.");
            }

            Info(string.Format(
                "Patched: Chat.InputText={0}, ServerDevcommands.Split={1}, vanilla '<>' replace calls={2}, Chatter '<>' filter calls={3}, ServerDevcommands.CheckLogic={4}, ServerDevcommands.InputPlaceholders={5}",
                InputTextPatched, ServerDevcommandsSplitPatched, VanillaReplaceCallsPatched,
                ChatterUsesGameText ? "not needed" : ChatterRegexCallsPatched.ToString(),
                ServerDevcommandsCheckLogicPatched, ServerDevcommandsPlaceholdersPatched));
        }

        // ------------------------------------------------------------------ ';' handling

        /// <summary>Returns false (skip vanilla InputText) only when the input was one of the mod's own commands.</summary>
        private static bool InputTextPrefix(Chat __instance, out bool __state)
        {
            __state = false;
            try
            {
                string raw = ReadInputText(__instance);

                // The mod's own commands (;shrug, ;kiss, /shrug, /kiss): handled here, before vanilla and
                // Server Devcommands see the line, so the rest of the line is taken literally (no ';' split).
                string command, rest;
                if (ChatCommands.TryMatch(raw, Settings.CommandStartChars, out command, out rest) && ChatCommands.Execute(command, rest))
                {
                    Debug("Mod command '" + command + "' handled: " + raw);
                    return false;
                }

                if (!Settings.CommandsOnlyAtStart && !Settings.LiteralPlainMessages)
                    return true;
                if (ChatText.IsPlainChatMessage(raw, Settings.CommandStartChars))
                {
                    _plainMessageDepth++;
                    __state = true;
                    if (Settings.DebugLogging && raw.IndexOf(';') >= 0)
                        Debug("Ordinary chat message, ';' is kept as text: " + raw);
                }
                else if (Settings.DebugLogging && !string.IsNullOrEmpty(raw))
                {
                    Debug("Command (first character '" + raw[0] + "'), handled by the game/mods as before: " + raw);
                }
            }
            catch (Exception e)
            {
                Warn("InputTextPrefix failed, message handled as without this mod: " + e.Message);
            }
            return true;
        }

        private static Exception InputTextFinalizer(Exception __exception, bool __state)
        {
            if (__state && _plainMessageDepth > 0)
                _plainMessageDepth--;
            return __exception;
        }

        /// <summary>Test hooks: what InputTextPrefix / InputTextFinalizer do for an ordinary message.</summary>
        public static void BeginPlainMessage() { _plainMessageDepth++; }
        public static void EndPlainMessage() { if (_plainMessageDepth > 0) _plainMessageDepth--; }

        private static string ReadInputText(Chat chat)
        {
            // Plain reference checks: Unity's overloaded == is not needed here (we only read a managed string).
            if (ReferenceEquals(chat, null) || _terminalInputField == null)
                return null;
            var field = _terminalInputField.GetValue(chat) as TMPro.TMP_InputField;
            return ReferenceEquals(field, null) ? null : field.text;
        }

        /// <summary>Prefix for ServerDevcommands.MultiCommands.Split(string text).</summary>
        private static bool SplitPrefix(string text, ref string[] __result)
        {
            if (!IsProcessingPlainMessage || !Settings.CommandsOnlyAtStart)
                return true; // commands, console (F5), key binds, aliases: unchanged
            __result = new[] { text ?? "" };
            if (Settings.DebugLogging && text != null && text.IndexOf(';') >= 0)
                Debug("Stopped Server Devcommands from splitting a chat message at ';': " + text);
            return false;
        }

        /// <summary>True while an ordinary chat message is processed and Server Devcommands' text syntax must not touch it.</summary>
        public static bool KeepPlainMessageLiteral
        {
            get { return IsProcessingPlainMessage && Settings.LiteralPlainMessages; }
        }

        /// <summary>Prefix for ServerDevcommands.TryRunCommand.CheckLogic(string text): ordinary messages stay as typed.</summary>
        private static bool CheckLogicPrefix(string text, ref string __result)
        {
            if (!KeepPlainMessageLiteral)
                return true;
            __result = text;
            if (Settings.DebugLogging && text != null && text.IndexOf('?') >= 0 && text.IndexOf(':') >= 0)
                Debug("Skipped Server Devcommands 'cond?a:b' rewriting for chat message: " + text);
            return false;
        }

        /// <summary>Prefix for ServerDevcommands.TerminalUtils.TryResolveInputPlaceholders(Terminal, string): no prompt for ordinary messages.</summary>
        private static bool InputPlaceholdersPrefix(string command, ref bool __result)
        {
            if (!KeepPlainMessageLiteral)
                return true;
            __result = false; // "nothing to resolve" -> SDC continues and sends the message
            if (Settings.DebugLogging && command != null && command.IndexOf("<input", StringComparison.OrdinalIgnoreCase) >= 0)
                Debug("Skipped Server Devcommands '<input>' prompt for chat message: " + command);
            return false;
        }

        // ------------------------------------------------------------------ '<' '>' handling

        private static readonly MethodInfo StringReplaceCharChar =
            AccessTools.Method(typeof(string), "Replace", new[] { typeof(char), typeof(char) });

        private static readonly MethodInfo RegexReplaceStatic =
            AccessTools.Method(typeof(Regex), "Replace", new[] { typeof(string), typeof(string), typeof(string) });

        /// <summary>Methods of Chat (and its compiler-generated nested types) named *OnNewChatMessage* that call string.Replace('&lt;' or '&gt;', ...).</summary>
        private static List<MethodBase> FindVanillaAngleBracketReplacers()
        {
            var types = new List<Type> { typeof(Chat) };
            types.AddRange(typeof(Chat).GetNestedTypes(AccessTools.all));
            var result = new List<MethodBase>();
            foreach (var type in types)
            {
                foreach (var method in type.GetMethods(AccessTools.all))
                {
                    if (method.DeclaringType != type || method.IsAbstract || method.ContainsGenericParameters)
                        continue;
                    if (method.Name.IndexOf("OnNewChatMessage", StringComparison.Ordinal) < 0)
                        continue;
                    try
                    {
                        var ins = PatchProcessor.GetOriginalInstructions(method);
                        if (FindAngleReplaceIndices(ins).Count > 0)
                            result.Add(method);
                    }
                    catch (Exception e)
                    {
                        Warn("Could not read IL of " + type.Name + "." + method.Name + ": " + e.Message);
                    }
                }
            }
            return result;
        }

        /// <summary>Indices of the pattern "ldc '&lt;' or '&gt;' ; ldc x ; call string.Replace(char,char)".</summary>
        private static List<int> FindAngleReplaceIndices(IList<CodeInstruction> ins)
        {
            var found = new List<int>();
            for (int i = 2; i < ins.Count; i++)
            {
                if (!ins[i].Calls(StringReplaceCharChar))
                    continue;
                int? oldChar = LoadedInt(ins[i - 2]);
                if (oldChar == '<' || oldChar == '>')
                    found.Add(i);
            }
            return found;
        }

        private static int? LoadedInt(CodeInstruction ci)
        {
            if (ci.opcode == OpCodes.Ldc_I4_S || ci.opcode == OpCodes.Ldc_I4)
                return Convert.ToInt32(ci.operand);
            return null;
        }

        private static IEnumerable<CodeInstruction> VanillaReceiveTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            var replacement = AccessTools.Method(typeof(ChatPatches), "ReplaceAngleBracket");
            foreach (int i in FindAngleReplaceIndices(list))
            {
                // instance string.Replace(char,char): stack [string, char, char] -> static ReplaceAngleBracket(string, char, char)
                list[i].opcode = OpCodes.Call;
                list[i].operand = replacement;
                VanillaReplaceCallsPatched++;
            }
            return list;
        }

        /// <summary>Stands in for vanilla's text.Replace('&lt;',' ') and text.Replace('&gt;',' ') on received chat messages.</summary>
        public static string ReplaceAngleBracket(string text, char oldChar, char newChar)
        {
            if (text == null)
                return null;
            if (Settings.KeepAngleBrackets && (oldChar == '<' || oldChar == '>'))
            {
                // Called once with '<' and once with '>': escape on the '<' call, leave the text alone on the '>' call.
                if (oldChar != '<')
                    return text;
                string result = ChatText.EscapeRichText(text);
                if (Settings.DebugLogging && !ReferenceEquals(result, text))
                    Debug("Kept '<' literally in a received chat message: " + text);
                return result;
            }
            return text.Replace(oldChar, newChar);
        }

        private static IEnumerable<CodeInstruction> ChatterTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var replacement = AccessTools.Method(typeof(ChatPatches), "ChatterRegexReplace");
            foreach (var ci in instructions)
            {
                if (ci.Calls(RegexReplaceStatic))
                {
                    ci.operand = replacement; // same signature: (string, string, string) -> string
                    ChatterRegexCallsPatched++;
                }
                yield return ci;
            }
        }

        /// <summary>Stands in for Chatter's Regex.Replace(text, "(&lt;|&gt;)", " ").</summary>
        public static string ChatterRegexReplace(string input, string pattern, string replacement)
        {
            if (Settings.KeepAngleBrackets && pattern == "(<|>)")
                return ChatText.EscapeRichText(input);
            return Regex.Replace(input, pattern, replacement);
        }

        // ------------------------------------------------------------------ logging

        internal static void Debug(string message)
        {
            if (!Settings.DebugLogging) return;
            if (Log != null) Log.LogInfo("[debug] " + message); else if (FallbackWriter != null) FallbackWriter("[debug] " + message);
        }

        internal static void Info(string message)
        {
            if (Log != null) Log.LogInfo(message); else if (FallbackWriter != null) FallbackWriter("[info] " + message);
        }

        internal static void Warn(string message)
        {
            if (Log != null) Log.LogWarning(message); else if (FallbackWriter != null) FallbackWriter("[warn] " + message);
        }
    }
}
