// Offline tests for Couples Emotes. Runs on .NET Framework, outside the game (no Unity runtime): the translations, the names
// the code asks for, the game's language names, the move of old settings and the chat commands (input, network packages, choice of the target). They do not run the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using CouplesEmotes;
using UnityEngine;

static class OfflineTests
{
    static int _pass, _fail;

    static void Check(bool ok, string name, object detail = null)
    {
        if (ok) _pass++; else _fail++;
        System.Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (ok || detail == null ? "" : "  -> " + detail));
    }

    static int Main(string[] args)
    {
        System.Console.OutputEncoding = Encoding.UTF8;
        // The game's own assemblies, for the network packages and vectors.
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string dll = new AssemblyName(e.Name).Name + ".dll";
            return new[] { @"valheim_Data\Managed", @"BepInEx\core" }.Select(d => Path.Combine(args[0], d, dll))
                .Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
        };
        try { Translations(); Keys(args[1]); Animations(args[1]); GameLanguages(args[0]); Migration(); ChatInput(); KissPackage(); EffectPackage(); Target(); FlightEnd(); }
        catch (Exception e) { Check(false, "unexpected exception", e); }
        System.Console.WriteLine("\nRESULT: {0} passed, {1} failed", _pass, _fail);
        return _fail == 0 ? 0 : 1;
    }

    static string Placeholders(string s)
    {
        return string.Join(" ", Regex.Matches(s, @"\{[^}]*\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToArray());
    }

    static void Translations()
    {
        System.Console.WriteLine("[1] Translations");
        var english = LangTable.All["English"];
        Check(LangTable.All.Count == 14, "14 languages", LangTable.All.Count);
        foreach (var lang in LangTable.All)
        {
            var diff = english.Keys.Except(lang.Value.Keys).Concat(lang.Value.Keys.Except(english.Keys)).ToArray();
            Check(diff.Length == 0, lang.Key + ": same keys as English", string.Join(", ", diff));
            var bad = lang.Value.Where(t => t.Value.Trim().Length == 0 || !english.ContainsKey(t.Key)
                || Placeholders(t.Value) != Placeholders(english[t.Key])).Select(t => t.Key).ToArray();
            Check(bad.Length == 0, lang.Key + ": no empty text, same {0} {1} as English", string.Join(", ", bad));
            // The label is 170 wide and wraps between words.
            var longOnes = lang.Value.Where(t => t.Key.EndsWith(".short") && (t.Value.Length > 18 || t.Value.Split(new[] { ' ' }).Any(w => w.Length > 12)))
                .Select(t => t.Value).ToArray();
            Check(longOnes.Length == 0, lang.Key + ": wheel labels are short", string.Join(", ", longOnes));
        }
        Check(LangTable.Get("Swedish", "emote.hug") == "Hug" && LangTable.Get(null, "emote.hug") == "Hug", "other languages get English");
        Check(LangTable.Get("Polish", "emote.kiss.short") == "Buziak", "Polish letters and names survive the build");
        Check(LangTable.Get("Polish", "msg.invited").Contains("\n"), "\\n becomes a line break");
    }

    static void Keys(string src)
    {
        System.Console.WriteLine("[2] Texts used by the code");
        string code = string.Join("\n", Directory.GetFiles(src, "*.cs").Where(f => Path.GetFileName(f) != "LangTable.cs").Select(File.ReadAllText).ToArray());
        var used = Regex.Matches(code, "\"((?:msg|why|wheel)\\.\\w+)\"").Cast<Match>().Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(code, "\\bId = \"(\\w+)\"").Cast<Match>().SelectMany(m => new[] { "emote." + m.Groups[1].Value, "emote." + m.Groups[1].Value + ".short" }))
            .Distinct().ToArray();
        var known = LangTable.All["English"].Keys.ToArray();
        Check(used.Length > 0 && !used.Except(known).Any(), "every text used exists", string.Join(", ", used.Except(known).ToArray()));
        Check(!known.Except(used).Any(), "every text is used", string.Join(", ", known.Except(used).ToArray()));
    }

    static void Animations(string src)
    {
        byte[] file = File.ReadAllBytes(Path.Combine(src, @"..\assets\couplesemotes"));
        using (var stream = typeof(LangTable).Assembly.GetManifestResourceStream("couplesemotes"))
        using (var memory = new MemoryStream())
        {
            if (stream != null) stream.CopyTo(memory);
            Check(file.Length > 0 && file.SequenceEqual(memory.ToArray()), "the animations are in the DLL", memory.Length);
        }
    }

    static void GameLanguages(string gameDir)
    {
        System.Console.WriteLine("[3] Installed game");
        string data = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(gameDir, @"valheim_Data\resources.assets")));
        var m = Regex.Match(data, "English\"?,\"?Swedish[\\w\",]+");
        var names = m.Value.Replace("\"", "").Split(new[] { ',' });
        var missing = LangTable.All.Keys.Except(names).ToArray();
        Check(m.Success && missing.Length == 0, "the game uses the same language names", string.Join(", ", missing));
    }

    static void Migration()
    {
        System.Console.WriteLine("[4] Settings from 1.0.1");
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "[1. Sterowanie]\nFreeCamFastMultiplier = 2\n[2. Wybór partnera]\nMaxDistance = 2.5\n[4. Wygląd]\nWheelFontSize = 30\n[4. Appearance]\nWheelFontSize = 18\n");
            var config = new ConfigFile(file, false);
            ConfigMigration.Apply(config);
            Check(config.Bind(ConfigMigration.Controls, "FreeCamFastMultiplier", 3f, "").Value == 2f, "a changed value is kept");
            Check(config.Bind(ConfigMigration.Partner, "MaxDistance", 1.5f, "").Value == 2.5f, "also from a section with Polish letters");
            Check(config.Bind(ConfigMigration.Appearance, "WheelFontSize", 24f, "").Value == 18f, "a value under the new name wins");
            Check(config.Bind(ConfigMigration.Duration, "HugDuration", 6f, "").Value == 6f, "a missing value gets the default");
            config.Save();
            string saved = File.ReadAllText(file);
            Check(!saved.Contains("Sterowanie") && !saved.Contains("Wygl"), "the old sections are gone from the file");
        }
        finally { File.Delete(file); }
    }

    static void ChatInput()
    {
        System.Console.WriteLine("[5] Chat commands");
        var names = new[] { "kiss", "blowkiss", "cupid", "petals", "fireflies" };
        Check(ChatCommands.All.Select(c => c.Name).SequenceEqual(names), "the 5 commands", string.Join(", ", ChatCommands.All.Select(c => c.Name).ToArray()));
        foreach (var name in names)
        {
            var variants = new[] { ";" + name, ";" + name.ToUpperInvariant(), ";" + name + " for you", ";" + name + "  " }.ToList();
            if (name != "blowkiss") variants.AddRange(new[] { "/" + name, "/" + name + "  " });
            var wrong = variants
                .Where(t => { var c = ChatCommands.Find(t); return c == null || c.Name != name; }).ToArray();
            Check(wrong.Length == 0, ";" + name + " and its variants are the command", string.Join(" | ", wrong));
            wrong = new[] { name, " ;" + name, "hey ;" + name, ";" + name + "x", ";" + name.Substring(0, name.Length - 1), "; " + name, ";;" + name }
                .Where(t => ChatCommands.Find(t) != null).ToArray();
            Check(wrong.Length == 0, "text that only resembles ;" + name + " is not", string.Join(" | ", wrong));
        }
        Check(new[] { "/blowkiss", "/BlowKiss", "/blowkiss x" }.All(t => ChatCommands.Find(t) == null), "/blowkiss stays the game's emote");
        Check(new[] { null, "", ";", "/", ";shrug", ";blow kiss", ";flower", "/flower" }.All(t => ChatCommands.Find(t) == null), "other lines are not commands");
    }

    static void KissPackage()
    {
        System.Console.WriteLine("[6] The ;kiss network package");
        var ids = new List<ZDOID> { new ZDOID(111L, 1u), new ZDOID(222L, 7u), new ZDOID(333L, 99u) };
        var back = KissCommand.ReadPackage(Received(KissCommand.BuildPackage(ids)));
        Check(back != null && back.SequenceEqual(ids), "round trip with 3 players");
        var many = Enumerable.Range(1, 50).Select(i => new ZDOID(i, (uint)i)).ToList();
        back = KissCommand.ReadPackage(Received(KissCommand.BuildPackage(many)));
        Check(back != null && back.Count == KissCommand.MaxTargets, "at most " + KissCommand.MaxTargets + " players");
        var pkg = new ZPackage(); pkg.Write(99); pkg.Write(0);
        Check(KissCommand.ReadPackage(Received(pkg)) == null, "unknown version ignored");
        pkg = new ZPackage(); pkg.Write(KissCommand.ProtocolVersion); pkg.Write(5); pkg.Write(new ZDOID(1L, 1u));
        Check(KissCommand.ReadPackage(Received(pkg)) == null, "truncated package ignored");
        pkg = new ZPackage(); pkg.Write(KissCommand.ProtocolVersion); pkg.Write(-1);
        Check(KissCommand.ReadPackage(Received(pkg)) == null, "negative count ignored");
    }

    static ChatEffects.Message NewMessage(int effect, int players)
    {
        return new ChatEffects.Message
        {
            Effect = effect, Sender = new ZDOID(5L, 6u), End = new Vector3(1.5f, -2f, 300f),
            Players = Enumerable.Range(1, players).Select(i => new ZDOID(i, (uint)i)).ToList(),
        };
    }

    static void EffectPackage()
    {
        System.Console.WriteLine("[7] The network package of the other commands");
        var sent = NewMessage((int)ChatEffect.Cupid, 3);
        var back = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(sent)));
        Check(back != null && back.Effect == sent.Effect && back.Sender == sent.Sender && back.Players.SequenceEqual(sent.Players)
            && back.End.x == 1.5f && back.End.y == -2f && back.End.z == 300f, "round trip");
        back = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(NewMessage(1, 0))));
        Check(back != null && back.Players.Count == 0, "round trip without a target");
        back = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(NewMessage(4, 50))));
        Check(back != null && back.Players.Count == KissCommand.MaxTargets, "at most " + KissCommand.MaxTargets + " players");

        back = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(NewMessage(99, 1))));
        Check(back != null && !ChatEffects.IsKnown(back.Effect), "an effect from a newer version is recognised as unknown");
        Check(!ChatEffects.IsKnown(0) && !ChatEffects.IsKnown(-1) && !ChatEffects.IsKnown(6), "numbers next to the known ones are unknown");
        Check(!ChatEffects.IsKnown(3), "the flower of older versions is unknown");
        Check(Enum.GetValues(typeof(ChatEffect)).Cast<ChatEffect>().All(e => ChatEffects.IsKnown((int)e)), "every effect is known");
        Check((int)ChatEffect.BlowKiss == 1 && (int)ChatEffect.Cupid == 2 && (int)ChatEffect.Petals == 4
            && (int)ChatEffect.Fireflies == 5, "the numbers sent over the network have not changed");

        byte[] whole = ChatEffects.BuildPackage(sent).GetArray();
        sent.Animated = true;
        back = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(sent)));
        Check(back != null && back.Animated, "round trip with an animation");
        back = ChatEffects.ReadPackage(new ZPackage(whole.Take(whole.Length - 1).ToArray()));
        Check(back != null && !back.Animated && back.End.z == 300f, "a package from before 1.5.0 is read, without an animation");
        Check(Enumerable.Range(0, whole.Length - 1).All(n => ChatEffects.ReadPackage(new ZPackage(whole.Take(n).ToArray())) == null),
            "ignored when cut at any of " + (whole.Length - 1) + " places");
        foreach (int count in new[] { -1, KissCommand.MaxTargets + 1, int.MaxValue })
        {
            var pkg = new ZPackage();
            pkg.Write(ChatEffects.ProtocolVersion); pkg.Write(1); pkg.Write(new ZDOID(1L, 1u)); pkg.Write(count);
            Check(ChatEffects.ReadPackage(Received(pkg)) == null, "player count " + count + " ignored");
        }
        var other = new ZPackage();
        other.Write(ChatEffects.ProtocolVersion + 1); other.Write(1); other.Write(new ZDOID(1L, 1u)); other.Write(0); other.Write(0); other.Write(0); other.Write(0);
        Check(ChatEffects.ReadPackage(Received(other)) == null, "unknown version ignored");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue })
        {
            var ends = new[] { new Vector3(bad, 0f, 0f), new Vector3(0f, bad, 0f), new Vector3(0f, 0f, bad) };
            Check(ends.All(end =>
            {
                var m = NewMessage(1, 0);
                m.End = end;
                Vector3 got = ChatEffects.ReadPackage(Received(ChatEffects.BuildPackage(m))).End;
                return !ChatEffects.LimitEnd(new Vector3(0f, 0f, 0f), ref got, 15f);
            }), "end point with " + bad + " refused");
        }
    }

    // The camera is 4 m behind the player, who stands at the origin and looks along +Z. All heights are 0.
    static int Choose(Func<int, bool> visible, bool mustBeAhead, params Vector3[] bodies)
    {
        return ChatEffects.ChooseTarget(new Vector3(0f, 0f, -4f), new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 0f), bodies, 15f, mustBeAhead, visible);
    }

    static void Target()
    {
        System.Console.WriteLine("[8] Choice of the target");
        Func<int, bool> all = i => true;
        Check(Choose(all, true) == -1, "nobody there");
        Check(Choose(all, true, new Vector3(0f, 0f, 8f)) == 0, "a player straight ahead");
        Check(Choose(all, true, new Vector3(0f, 0f, 14.9f)) == 0 && Choose(all, true, new Vector3(0f, 0f, 15.1f)) == -1,
            "the range is measured from the player, not from the camera");
        Check(Choose(all, true, new Vector3(6f, 0f, 8f)) == -1, "a player outside the cone");
        Check(Choose(all, true, new Vector3(1f, 0f, 8f), new Vector3(0.2f, 0f, 12f)) == 1, "the one nearest to the middle wins, not the closest");
        Check(Choose(i => i != 1, true, new Vector3(1f, 0f, 8f), new Vector3(0.2f, 0f, 12f)) == 0, "a player behind a wall is skipped");
        Check(Choose(i => false, true, new Vector3(0f, 0f, 8f)) == -1, "everyone behind a wall");
        Check(Choose(all, true, new Vector3(0f, 0f, -2f)) == -1, "a player between the camera and the player's back is skipped");
        Check(Choose(all, false, new Vector3(0f, 0f, -2f)) == 0, "but not with the free camera");
        Check(Choose(all, false, new Vector3(0f, 0f, -8f)) == -1, "a player behind the camera");
        Check(Choose(all, true, new Vector3(0.6f, 0f, 1f)) == 0, "a player right in front, a little to the side");
        Check(Choose(all, true, new Vector3(float.NaN, 0f, 8f)) == -1, "a broken position is skipped");
    }

    static void FlightEnd()
    {
        System.Console.WriteLine("[9] End of a flight without a target");
        var start = new Vector3(10f, 0f, 0f);
        var end = new Vector3(10f, 0f, 12f);
        Check(ChatEffects.LimitEnd(start, ref end, 15f) && end.z == 12f, "within the range: unchanged");
        end = new Vector3(10f, 0f, 40f);
        Check(ChatEffects.LimitEnd(start, ref end, 15f) && Math.Abs(end.z - 15f) < 0.001f && end.x == 10f, "beyond the own range: shortened");
        end = new Vector3(10f, 0f, 1000f);
        Check(!ChatEffects.LimitEnd(start, ref end, 15f), "absurdly far: ignored");
        end = new Vector3(float.MaxValue, float.MaxValue, 0f);
        Check(!ChatEffects.LimitEnd(start, ref end, 15f), "overflowing distance: ignored");
        end = start;
        Check(ChatEffects.LimitEnd(start, ref end, 15f) && end.x == 10f && end.z == 0f, "zero length does not divide by zero");
    }

    static ZPackage Received(ZPackage sent) { return new ZPackage(sent.GetArray()); }
}
