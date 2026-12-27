// Offline tests for ValheimChatFixer. Runs on .NET Framework, outside the game, against the REAL
// assembly_valheim.dll, ServerDevcommands.dll and Chatter.dll from the user's install (no Unity runtime).
// What cannot be checked here: TextMeshPro rendering, networking, the real UI. See TESTS.md for in-game tests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using ValheimChatFixer;

static class OfflineTests
{
    static int _pass, _fail, _skip;
    static string _valheim;

    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) { _pass++; System.Console.WriteLine("  PASS " + name); }
        else { _fail++; System.Console.WriteLine("  FAIL " + name + (detail.Length > 0 ? "  -> " + detail : "")); }
    }

    static int Main(string[] args)
    {
        _valheim = args.Length > 0 ? args[0] : @"D:\Steam\steamapps\common\Valheim";
        var dirs = new List<string> {
            Path.Combine(_valheim, @"valheim_Data\Managed"), Path.Combine(_valheim, @"BepInEx\core"),
            Path.Combine(_valheim, @"BepInEx\plugins") };
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string file = new AssemblyName(e.Name).Name + ".dll";
            foreach (var d in dirs)
            {
                var hit = Directory.GetFiles(d, file, SearchOption.AllDirectories).FirstOrDefault();
                if (hit != null) return Assembly.LoadFrom(hit);
            }
            return null;
        };
        ChatPatches.FallbackWriter = System.Console.WriteLine;
        try { Run(); }
        catch (Exception e) { _fail++; System.Console.WriteLine("  FAIL unexpected exception: " + e); }
        System.Console.WriteLine(string.Format("\nRESULT: {0} passed, {1} failed, {2} skipped", _pass, _fail, _skip));
        return _fail == 0 ? 0 : 1;
    }

    static string Show(string s) { return s == null ? "null" : "\"" + s.Replace("\u200B", "{ZWSP}") + "\""; }

    static void Run()
    {
        System.Console.WriteLine("[1] Command detection (first character only)");
        const string cc = "/;";
        var table = new[] {
            new { Text = ";komenda arg",   Plain = false },
            new { Text = ";_; smutno mi",  Plain = false },
            new { Text = "smutno mi ;_;",  Plain = true  },
            new { Text = ">w< hej",        Plain = true  },
            new { Text = "hej >.<",        Plain = true  },
            new { Text = "a ; b",          Plain = true  },
            new { Text = "/help",          Plain = false },
            new { Text = " ;_; spacja",    Plain = true  },
            new { Text = ";;;",            Plain = false },
            new { Text = "<<>>;;",         Plain = true  },
            new { Text = "zwykly tekst",   Plain = true  },
        };
        foreach (var row in table)
            Check(ChatText.IsPlainChatMessage(row.Text, cc) == row.Plain, "IsPlainChatMessage(" + Show(row.Text) + ") == " + row.Plain);
        Check(!ChatText.IsPlainChatMessage("", cc), "empty message is not a chat message");
        Check(!ChatText.IsPlainChatMessage(null, cc), "null message is not a chat message");

        System.Console.WriteLine("[2] Rich-text escaping");
        Check(ChatText.EscapeRichText("hej >.<") == "hej >.<\u200B", "hej >.< -> '<' followed by ZWSP", Show(ChatText.EscapeRichText("hej >.<")));
        Check(ChatText.EscapeRichText("<#ff00ff>") == "<\u200B#ff00ff>", "<#ff00ff> cannot become a colour tag");
        Check(ChatText.EscapeRichText("smutno mi ;_;") == "smutno mi ;_;", "text without '<' is unchanged");
        Check(ChatText.EscapeRichText("") == "" && ChatText.EscapeRichText(null) == null, "empty/null unchanged");
        Check(ChatText.EscapeRichText("<</noparse>").Replace("\u200B", "") == "<</noparse>", "removing ZWSP gives back the exact text");
        string big = string.Concat(Enumerable.Repeat("<a>;", 5000));
        Check(ChatText.EscapeRichText(big).Length == big.Length + 5000, "20000-char message with 5000 '<' escaped");
        foreach (var t in new[] { ">w< hej", "hej >.<", "<color=red>x</color>", "a ; b" })
        {
            ValheimChatFixer.Settings.KeepAngleBrackets = true;
            string ours = ChatPatches.ReplaceAngleBracket(ChatPatches.ReplaceAngleBracket(t, '<', ' '), '>', ' ');
            Check(ours.Replace("\u200B", "") == t, "vanilla call sequence keeps " + Show(t), Show(ours));
            Check(ChatPatches.ChatterRegexReplace(t, "(<|>)", " ").Replace("\u200B", "") == t, "Chatter filter keeps " + Show(t));
            ValheimChatFixer.Settings.KeepAngleBrackets = false;
            string off = ChatPatches.ReplaceAngleBracket(ChatPatches.ReplaceAngleBracket(t, '<', ' '), '>', ' ');
            Check(off == t.Replace('<', ' ').Replace('>', ' '), "KeepAngleBrackets=false behaves like vanilla for " + Show(t));
            ValheimChatFixer.Settings.KeepAngleBrackets = true;
        }
        Check(ChatPatches.ReplaceAngleBracket("a.b", '.', '!') == "a!b", "other Replace(char,char) calls still work");

        System.Console.WriteLine("[3] Applying the Harmony patches to the real game and mod assemblies");
        string plugins = Path.Combine(_valheim, @"BepInEx\plugins");
        Assembly sdc = LoadPlugin(plugins, "ServerDevcommands.dll");
        Assembly chatter = LoadPlugin(plugins, "Chatter.dll");
        var harmony = new Harmony("valheim.chatfixer.tests");
        var log = new System.Collections.Generic.List<string>();
        var writer = ChatPatches.FallbackWriter;
        ChatPatches.FallbackWriter = line => { log.Add(line); if (writer != null) writer(line); };
        ChatPatches.Apply(harmony, sdc, chatter);
        ChatPatches.FallbackWriter = writer;
        Check(ChatPatches.InputTextPatched, "Chat.InputText patched");
        var closure = typeof(Chat).GetNestedTypes(AccessTools.all).SelectMany(t => t.GetMethods(AccessTools.all))
            .FirstOrDefault(m => m.Name.Contains("OnNewChatMessage") && m.Name.Contains("OnCheckPermission"));
        Check(closure != null, "vanilla callback Chat/" + (closure == null ? "?" : closure.DeclaringType.Name + "." + closure.Name) + " exists");
        bool closureReadable = true;
        try { PatchProcessor.GetOriginalInstructions(closure); }
        catch (TypeLoadException e)
        {
            closureReadable = false;
            _skip++;
            System.Console.WriteLine("  SKIP vanilla callback IL cannot be loaded by .NET Framework (" + e.Message +
                "); Valheim's Mono runtime can. Covered by the synthetic-IL test below and by the in-game log line.");
        }
        if (closureReadable)
            Check(ChatPatches.VanillaReplaceCallsPatched == 2, "vanilla OnNewChatMessage: both Replace('<'/'>') calls redirected", "count=" + ChatPatches.VanillaReplaceCallsPatched);

        // Same IL pattern as the vanilla callback (ldc '<'; ldc ' '; callvirt string.Replace(char,char)), patched with the real transpiler.
        harmony.Patch(AccessTools.Method(typeof(OfflineTests), "VanillaLikeSanitizer"),
            transpiler: new HarmonyMethod(typeof(ChatPatches), "VanillaReceiveTranspiler"));
        foreach (var t in new[] { ">w< hej", "hej >.<", "<#ff00ff>", "smutno mi ;_;" })
            Check(VanillaLikeSanitizer(t) == ChatText.EscapeRichText(t), "transpiled vanilla-like sanitizer keeps " + Show(t), Show(VanillaLikeSanitizer(t)));

        if (sdc != null) Check(ChatPatches.ServerDevcommandsSplitPatched, "Server Devcommands MultiCommands.Split patched");
        else { _skip++; System.Console.WriteLine("  SKIP Server Devcommands not installed"); }
        if (chatter != null)
        {
            // Up to 2.13 Chatter has its own filter to redirect; 2.14+ reads the text the vanilla callback already processed.
            string found = "Chatter " + chatter.GetName().Version + ", count=" + ChatPatches.ChatterRegexCallsPatched + ", usesGameText=" + ChatPatches.ChatterUsesGameText;
            if (ChatPatches.ChatterUsesGameText)
                Check(ChatPatches.ChatterRegexCallsPatched == 0, "Chatter 2.14+ detected, no filter of its own to redirect", found);
            else
                Check(ChatPatches.ChatterRegexCallsPatched == 1, "Chatter '(<|>)' filter redirected", found);
            Check(log.Count > 0 && !log.Any(l => l.Contains("may still show spaces")), "no warning about Chatter's filter", found);
        }
        else { _skip++; System.Console.WriteLine("  SKIP Chatter not installed"); }

        // Same call as in Chatter up to 2.13, patched with the real transpiler (keeps older versions covered whichever is installed).
        harmony.Patch(AccessTools.Method(typeof(OfflineTests), "OldChatterLikeSanitizer"),
            transpiler: new HarmonyMethod(typeof(ChatPatches), "ChatterTranspiler"));
        foreach (var t in new[] { ">w< hej", "hej >.<", "<#ff00ff>", "smutno mi ;_;" })
            Check(OldChatterLikeSanitizer(t) == ChatText.EscapeRichText(t), "transpiled old-Chatter-like filter keeps " + Show(t), Show(OldChatterLikeSanitizer(t)));

        // The patched IL of the vanilla callback must call our method and no longer the '<' Replace.
        if (closure != null && closureReadable)
        {
            var patched = PatchProcessor.GetCurrentInstructions(closure);
            var ours = AccessTools.Method(typeof(ChatPatches), "ReplaceAngleBracket");
            var stringReplace = AccessTools.Method(typeof(string), "Replace", new[] { typeof(char), typeof(char) });
            Check(patched.Count(i => i.Calls(ours)) == 2 && !patched.Any(i => i.Calls(stringReplace)),
                "patched IL of " + closure.DeclaringType.Name + "." + closure.Name + " calls ReplaceAngleBracket twice, string.Replace never");
        }

        if (sdc == null) return;

        System.Console.WriteLine("[4] Real Server Devcommands MultiCommands.Split with and without the fix");
        var settingsType = sdc.GetType("ServerDevcommands.Settings");
        var cfgFile = new BepInEx.Configuration.ConfigFile(Path.Combine(Path.GetTempPath(), "chatfixer_test_sdc.cfg"), false);
        settingsType.GetField("configMultiCommand", AccessTools.all).SetValue(null, cfgFile.Bind("t", "multi", true));
        var split = sdc.GetType("ServerDevcommands.MultiCommands").GetMethod("Split", AccessTools.all);
        Func<string, string[]> Split = s => (string[])split.Invoke(null, new object[] { s });

        string[] unfixed = Split("say smutno mi ;_;");
        Check(unfixed.Length == 3, "without the flag (command path) SDC still splits: " + string.Join(" | ", unfixed));
        ChatPatches.BeginPlainMessage();
        try
        {
            string[] fixedParts = Split("say smutno mi ;_;");
            Check(fixedParts.Length == 1 && fixedParts[0] == "say smutno mi ;_;", "during an ordinary chat message SDC does not split", string.Join(" | ", fixedParts));
            string longMsg = "say " + string.Concat(Enumerable.Repeat("a;b<c>", 2000));
            Check(Split(longMsg).Length == 1, "12000-char message with 2000 ';' stays one message");
        }
        finally { ChatPatches.EndPlainMessage(); }
        Check(!ChatPatches.IsProcessingPlainMessage, "flag cleared afterwards");

        System.Console.WriteLine("[5] Chat input -> real InputTextPrefix (real TMP_InputField.text) -> vanilla InputText logic -> real SDC Split -> finalizer");
        RunInputTextEndToEnd(Split);

        System.Console.WriteLine("[6] ;shrug / ;kiss commands");
        RunCommandTests(Split);

        System.Console.WriteLine("[7] Server Devcommands 'cond?a:b' syntax and '<input>' prompts vs ordinary chat messages");
        RunLiteralMessageTests(sdc, Split);
    }

    // Mirrors the vanilla code in Chat.OnNewChatMessage's permission callback.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static string OldChatterLikeSanitizer(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, "(<|>)", " ");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static string VanillaLikeSanitizer(string text)
    {
        text = text.Replace('<', ' ');
        text = text.Replace('>', ' ');
        return text;
    }

    static Assembly LoadPlugin(string plugins, string file)
    {
        var path = Directory.GetFiles(plugins, file, SearchOption.AllDirectories).FirstOrDefault();
        return path == null ? null : Assembly.LoadFrom(path);
    }

    // Vanilla Chat.InputText (from its IL): empty -> nothing; "/x" -> TryRunCommand("x"); else TryRunCommand("say " + text).
    // Chatter may swap "say " for "shout "/"whisper " - irrelevant to the split.
    static string VanillaInputTextToCommand(string text)
    {
        if (text.Length == 0) return null;
        return text[0] == '/' ? text.Substring(1) : "say " + text;
    }

    static void RunLiteralMessageTests(Assembly sdc, Func<string, string[]> split)
    {
        Check(ChatPatches.ServerDevcommandsCheckLogicPatched, "Server Devcommands TryRunCommand.CheckLogic patched");
        Check(ChatPatches.ServerDevcommandsPlaceholdersPatched, "Server Devcommands TerminalUtils.TryResolveInputPlaceholders patched");

        var checkLogic = sdc.GetType("ServerDevcommands.TryRunCommand").GetMethod("CheckLogic", AccessTools.all);
        // Returns the rewritten line, or "EXC:<type>" when SDC throws.
        Func<string, string> CheckLogic = s =>
        {
            try { return (string)checkLogic.Invoke(null, new object[] { s }); }
            catch (TargetInvocationException e) { return "EXC:" + e.InnerException.GetType().Name; }
        };

        // What the real SDC code does to a "say ..." line WITHOUT the fix (= command path, or LiteralPlainMessages=false).
        var cases = new[] {
            new { Line = "say test:cos?",          Sdc = "EXC:IndexOutOfRangeException" }, // the reported bug: message lost
            new { Line = "say http://x.pl?y",      Sdc = "EXC:IndexOutOfRangeException" },
            new { Line = "say x=a:b?",             Sdc = "EXC:IndexOutOfRangeException" },
            new { Line = "say a?b:c",              Sdc = "say c|EXC:SecurityException" },  // silently rewritten; "a" is checked as a held KEY (Helper.IsDown -> Unity Input, unavailable offline)
            new { Line = "say true?tak:nie",       Sdc = "say tak" },
            new { Line = "say ?:",                 Sdc = "say " },                         // word disappears
            new { Line = "say co?:)",              Sdc = "say )" },
            new { Line = "say a:b",                Sdc = "say a:b" },                      // only ':' -> untouched
            new { Line = "say a?",                 Sdc = "say a?" },                       // only '?' -> untouched
            new { Line = "say pytanie? odp: tak",  Sdc = "say pytanie? odp: tak" },        // '?' and ':' in different words -> untouched
        };
        foreach (var c in cases)
        {
            string r = CheckLogic(c.Line);
            Check(c.Sdc.Split(new[] { '|' }).Contains(r), "SDC without the fix: " + Show(c.Line) + " -> " + Show(r), "expected " + Show(c.Sdc));
        }
        ChatPatches.BeginPlainMessage();
        try
        {
            foreach (var c in cases)
            {
                string r = CheckLogic(c.Line);
                Check(r == c.Line, "ordinary chat message kept literally: " + Show(c.Line) + " -> " + Show(r));
            }
            var ph = sdc.GetType("ServerDevcommands.TerminalUtils").GetMethod("TryResolveInputPlaceholders", AccessTools.all);
            bool prompted = (bool)ph.Invoke(null, new object[] { null, "say kup <input> i <input_ilosc>" });
            Check(!prompted, "ordinary chat message with '<input>' does not open an SDC prompt");

            ValheimChatFixer.Settings.LiteralPlainMessages = false;
            Check(CheckLogic("say test:cos?") == "EXC:IndexOutOfRangeException", "LiteralPlainMessages=false restores SDC behaviour (bug back)");
            ValheimChatFixer.Settings.LiteralPlainMessages = true;
        }
        finally { ChatPatches.EndPlainMessage(); }

        // Commands keep SDC's syntax (flag off = command path).
        Check(CheckLogic("pos true?1:2") == "pos 1", "commands still get SDC 'cond?a:b' syntax: pos true?1:2 -> pos 1");

        // End to end through the real InputTextPrefix: flag set for the message, cleared afterwards.
        Chat chat; TMPro.TMP_InputField input; FieldInfo textField; MethodInfo prefix, finalizer;
        try
        {
            chat = (Chat)FormatterServices.GetUninitializedObject(typeof(Chat));
            input = (TMPro.TMP_InputField)FormatterServices.GetUninitializedObject(AccessTools.Field(typeof(Terminal), "m_input").FieldType);
            AccessTools.Field(typeof(Terminal), "m_input").SetValue(chat, input);
            textField = AccessTools.Field(typeof(TMPro.TMP_InputField), "m_Text");
            prefix = AccessTools.Method(typeof(ChatPatches), "InputTextPrefix");
            finalizer = AccessTools.Method(typeof(ChatPatches), "InputTextFinalizer");
        }
        catch (Exception e) { _skip++; System.Console.WriteLine("  SKIP: " + e.Message); return; }

        var e2e = new[] {
            new { Text = "test:cos?",          Expect = "say test:cos?" },
            new { Text = "a?b:c ;_; >.<",      Expect = "say a?b:c ;_; >.<" },
            new { Text = "link http://x.pl?y", Expect = "say link http://x.pl?y" },
            new { Text = ":?",                 Expect = "say :?" },
            new { Text = "?:",                 Expect = "say ?:" },
        };
        foreach (var c in e2e)
        {
            textField.SetValue(input, c.Text);
            var args = new object[] { chat, false };
            prefix.Invoke(null, args);
            var parts = split(VanillaInputTextToCommand(c.Text));
            string line = parts.Length == 1 ? CheckLogic(parts[0]) : "split:" + parts.Length;
            finalizer.Invoke(null, new object[] { null, args[1] });
            Check(line == c.Expect && !ChatPatches.IsProcessingPlainMessage, "chat input " + Show(c.Text) + " -> " + Show(line), "expected " + Show(c.Expect));
        }
        // CommandsOnlyAtStart=false alone must not disable the literal-message fix.
        ValheimChatFixer.Settings.CommandsOnlyAtStart = false;
        textField.SetValue(input, "test:cos?");
        var a3 = new object[] { chat, false };
        prefix.Invoke(null, a3);
        string l3 = CheckLogic("say test:cos?");
        finalizer.Invoke(null, new object[] { null, a3[1] });
        Check(l3 == "say test:cos?", "CommandsOnlyAtStart=false + LiteralPlainMessages=true: still sent literally");
        ValheimChatFixer.Settings.CommandsOnlyAtStart = true;
    }

    static void RunCommandTests(Func<string, string[]> split)
    {
        const string cc = "/;";
        var match = new[] {
            new { Text = ";shrug",            Cmd = "shrug", Rest = "" },
            new { Text = ";shrug no cóż",     Cmd = "shrug", Rest = "no cóż" },
            new { Text = ";SHRUG  no cóż  ",  Cmd = "shrug", Rest = "no cóż" },
            new { Text = ";shrug a;b <x>",    Cmd = "shrug", Rest = "a;b <x>" },
            new { Text = "/shrug hm",         Cmd = "shrug", Rest = "hm" },
            new { Text = ";kiss",             Cmd = "kiss",  Rest = "" },
            new { Text = ";kiss dla ciebie",  Cmd = "kiss",  Rest = "dla ciebie" },
            new { Text = "/kiss",             Cmd = "kiss",  Rest = "" },
            new { Text = ";shrugx",           Cmd = (string)null, Rest = "" },
            new { Text = " ;shrug",           Cmd = (string)null, Rest = "" },
            new { Text = "hej ;shrug",        Cmd = (string)null, Rest = "" },
            new { Text = "smutno mi ;kiss",   Cmd = (string)null, Rest = "" },
            new { Text = ";",                 Cmd = (string)null, Rest = "" },
            new { Text = ";_; smutno mi",     Cmd = (string)null, Rest = "" },
            new { Text = ";komenda arg",      Cmd = (string)null, Rest = "" },
            new { Text = "",                  Cmd = (string)null, Rest = "" },
        };
        foreach (var m in match)
        {
            string cmd, rest;
            bool ok = ChatCommands.TryMatch(m.Text, cc, out cmd, out rest);
            Check(ok == (m.Cmd != null) && cmd == m.Cmd && (!ok || rest == m.Rest),
                "TryMatch(" + Show(m.Text) + ") -> " + (ok ? cmd + " rest=" + Show(rest) : "no match"));
        }
        ValheimChatFixer.Settings.EnableShrug = false;
        string c2, r2;
        Check(!ChatCommands.TryMatch(";shrug", cc, out c2, out r2), "EnableShrug=false: ;shrug is not taken by the mod");
        Check(ChatCommands.TryMatch(";kiss", cc, out c2, out r2), "EnableShrug=false does not disable ;kiss");
        ValheimChatFixer.Settings.EnableShrug = true;
        ValheimChatFixer.Settings.EnableKiss = false;
        Check(!ChatCommands.TryMatch(";kiss", cc, out c2, out r2), "EnableKiss=false: ;kiss is not taken by the mod");
        ValheimChatFixer.Settings.EnableKiss = true;

        Check(ChatCommands.ShrugText == "¯\\_(ツ)_/¯", "shrug text is ¯\\_(ツ)_/¯");
        Check(ChatCommands.BuildShrugMessage("") == "¯\\_(ツ)_/¯", "shrug without text");
        Check(ChatCommands.BuildShrugMessage("   ") == "¯\\_(ツ)_/¯", "shrug with only spaces");
        Check(ChatCommands.BuildShrugMessage("no cóż") == "no cóż ¯\\_(ツ)_/¯", "shrug with text: text first, then the shrug");
        Check(ChatCommands.BuildShrugMessage("a;b <x>") == "a;b <x> ¯\\_(ツ)_/¯", "shrug text kept literally");
        Check(ChatText.EscapeRichText(ChatCommands.ShrugText) == ChatCommands.ShrugText, "shrug has no '<' -> receivers' escaping does not touch it");

        // Kiss network package
        try
        {
            var ids = new List<ZDOID> { new ZDOID(111L, 1u), new ZDOID(222L, 7u), new ZDOID(333L, 99u) };
            var wire = new ZPackage(KissHearts.BuildPackage(ids).GetArray()); // as received from the network
            var back = KissHearts.ReadPackage(wire);
            Check(back != null && back.SequenceEqual(ids), "kiss package round trip (3 players)");
            var many = Enumerable.Range(1, 50).Select(i => new ZDOID(i, (uint)i)).ToList();
            var capped = KissHearts.ReadPackage(new ZPackage(KissHearts.BuildPackage(many).GetArray()));
            Check(capped != null && capped.Count == KissHearts.MaxTargets, "kiss package capped at " + KissHearts.MaxTargets + " players");
            var wrongVer = new ZPackage(); wrongVer.Write(99); wrongVer.Write(0);
            Check(KissHearts.ReadPackage(new ZPackage(wrongVer.GetArray())) == null, "unknown protocol version ignored");
            var trunc = new ZPackage(); trunc.Write(KissHearts.ProtocolVersion); trunc.Write(5); trunc.Write(new ZDOID(1L, 1u));
            Check(KissHearts.ReadPackage(new ZPackage(trunc.GetArray())) == null, "truncated package ignored (no exception)");
            var neg = new ZPackage(); neg.Write(KissHearts.ProtocolVersion); neg.Write(-1);
            Check(KissHearts.ReadPackage(new ZPackage(neg.GetArray())) == null, "negative count ignored");
        }
        catch (Exception e)
        {
            _skip++; System.Console.WriteLine("  SKIP ZPackage cannot run outside Unity: " + e.GetType().Name + ": " + e.Message);
        }

        // Real InputTextPrefix with a capturing command sink
        Chat chat;
        TMPro.TMP_InputField input;
        FieldInfo textField;
        MethodInfo prefix, finalizer;
        try
        {
            chat = (Chat)FormatterServices.GetUninitializedObject(typeof(Chat));
            input = (TMPro.TMP_InputField)FormatterServices.GetUninitializedObject(AccessTools.Field(typeof(Terminal), "m_input").FieldType);
            AccessTools.Field(typeof(Terminal), "m_input").SetValue(chat, input);
            textField = AccessTools.Field(typeof(TMPro.TMP_InputField), "m_Text");
            prefix = AccessTools.Method(typeof(ChatPatches), "InputTextPrefix");
            finalizer = AccessTools.Method(typeof(ChatPatches), "InputTextFinalizer");
        }
        catch (Exception e)
        {
            _skip++; System.Console.WriteLine("  SKIP prefix test setup: " + e.Message);
            return;
        }
        var captured = new List<string>();
        ChatCommands.Sink = (c, r) => captured.Add(c + "|" + r);
        var cases = new[] {
            new { Text = ";shrug",          Handled = true,  Capture = "shrug|",           Parts = new string[0] },
            new { Text = ";shrug no cóż",   Handled = true,  Capture = "shrug|no cóż",     Parts = new string[0] },
            new { Text = ";shrug a;b",      Handled = true,  Capture = "shrug|a;b",        Parts = new string[0] },
            new { Text = "/kiss",           Handled = true,  Capture = "kiss|",            Parts = new string[0] },
            new { Text = ";kiss",           Handled = true,  Capture = "kiss|",            Parts = new string[0] },
            new { Text = "hej ;kiss",       Handled = false, Capture = (string)null,       Parts = new[] { "say hej ;kiss" } },
            new { Text = "smutno mi ;_;",   Handled = false, Capture = (string)null,       Parts = new[] { "say smutno mi ;_;" } },
            new { Text = ";komenda arg",    Handled = false, Capture = (string)null,       Parts = new[] { "say", "komenda arg" } },
            new { Text = "/help",           Handled = false, Capture = (string)null,       Parts = new[] { "help" } },
        };
        foreach (var c in cases)
        {
            captured.Clear();
            textField.SetValue(input, c.Text);
            var args = new object[] { chat, false };
            bool runOriginal = (bool)prefix.Invoke(null, args);
            string[] parts = new string[0];
            if (runOriginal)
            {
                string cmd = VanillaInputTextToCommand(c.Text);
                parts = cmd == null ? new string[0] : split(cmd);
            }
            finalizer.Invoke(null, new object[] { null, args[1] });
            bool ok = runOriginal == !c.Handled
                      && (c.Capture == null ? captured.Count == 0 : captured.Count == 1 && captured[0] == c.Capture)
                      && parts.SequenceEqual(c.Parts) && !ChatPatches.IsProcessingPlainMessage;
            Check(ok, "chat input " + Show(c.Text) + (c.Handled ? " -> mod command " + c.Capture : " -> game as before [" + string.Join(" | ", parts) + "]"),
                "runOriginal=" + runOriginal + " captured=[" + string.Join(",", captured) + "] parts=[" + string.Join(" | ", parts) + "]");
        }
        ChatCommands.Sink = null;
    }

    static void RunInputTextEndToEnd(Func<string, string[]> split)
    {
        Chat chat;
        TMPro.TMP_InputField input;
        FieldInfo textField;
        MethodInfo prefix, finalizer;
        try
        {
            chat = (Chat)FormatterServices.GetUninitializedObject(typeof(Chat));
            input = (TMPro.TMP_InputField)FormatterServices.GetUninitializedObject(AccessTools.Field(typeof(Terminal), "m_input").FieldType);
            AccessTools.Field(typeof(Terminal), "m_input").SetValue(chat, input);
            textField = AccessTools.Field(typeof(TMPro.TMP_InputField), "m_Text");
            prefix = AccessTools.Method(typeof(ChatPatches), "InputTextPrefix");
            finalizer = AccessTools.Method(typeof(ChatPatches), "InputTextFinalizer");
            textField.SetValue(input, "probe");
            if (input.text != "probe") throw new Exception("TMP_InputField.text getter does not read m_Text");
        }
        catch (Exception e)
        {
            _skip++; System.Console.WriteLine("  SKIP end-to-end setup not possible outside Unity: " + e.GetType().Name + ": " + e.Message);
            return;
        }

        var cases = new[] {
            new { Text = ";komenda arg",  Expect = new[] { "say", "komenda arg" } },   // ';' first -> command, as before
            new { Text = ";_; smutno mi", Expect = new[] { "say", "_", "smutno mi" } }, // ';' first -> command, as requested
            new { Text = "smutno mi ;_;", Expect = new[] { "say smutno mi ;_;" } },
            new { Text = ">w< hej",       Expect = new[] { "say >w< hej" } },
            new { Text = "hej >.<",       Expect = new[] { "say hej >.<" } },
            new { Text = "a ; b",         Expect = new[] { "say a ; b" } },
            new { Text = " ;_; spacja",   Expect = new[] { "say  ;_; spacja" } },      // leading space -> plain message
            new { Text = "/help",         Expect = new[] { "help" } },
            new { Text = "/s a;b",        Expect = new[] { "s a", "b" } },              // '/' commands keep SDC multi-commands
            new { Text = ";;;",           Expect = new[] { "say", "", "", "" } },
            new { Text = "zwykly tekst",  Expect = new[] { "say zwykly tekst" } },
            new { Text = "",              Expect = new string[0] },
        };
        foreach (var c in cases)
        {
            textField.SetValue(input, c.Text);
            var args = new object[] { chat, false };
            prefix.Invoke(null, args);                        // real InputTextPrefix: reads the real TMP_InputField.text
            string cmd = VanillaInputTextToCommand(c.Text);
            var parts = cmd == null ? new string[0] : split(cmd); // real SDC MultiCommands.Split (with our prefix)
            finalizer.Invoke(null, new object[] { null, args[1] });
            Check(parts.SequenceEqual(c.Expect), "chat input " + Show(c.Text) + " -> [" + string.Join(" | ", parts) + "]",
                "expected [" + string.Join(" | ", c.Expect) + "]");
            Check(!ChatPatches.IsProcessingPlainMessage, "    flag cleared after " + Show(c.Text));
        }

        ValheimChatFixer.Settings.CommandsOnlyAtStart = false;
        textField.SetValue(input, "smutno mi ;_;");
        var a2 = new object[] { chat, false };
        prefix.Invoke(null, a2);
        var old = split("say smutno mi ;_;");
        finalizer.Invoke(null, new object[] { null, a2[1] });
        Check(old.Length == 3, "CommandsOnlyAtStart=false restores the old splitting: [" + string.Join(" | ", old) + "]");
        ValheimChatFixer.Settings.CommandsOnlyAtStart = true;
    }
}
