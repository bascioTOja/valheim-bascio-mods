// Offline tests for Couples Emotes. Runs on .NET Framework, outside the game (no Unity runtime): the translations, the names
// the code asks for, the game's language names and the move of old settings. They do not run the game.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using CouplesEmotes;

static class OfflineTests
{
    static int _pass, _fail;

    static void Check(bool ok, string name, object detail = null)
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (ok || detail == null ? "" : "  -> " + detail));
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try { Translations(); Keys(args[1]); GameLanguages(args[0]); Migration(); }
        catch (Exception e) { Check(false, "unexpected exception", e); }
        Console.WriteLine("\nRESULT: {0} passed, {1} failed", _pass, _fail);
        return _fail == 0 ? 0 : 1;
    }

    static string Placeholders(string s)
    {
        return string.Join(" ", Regex.Matches(s, @"\{[^}]*\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToArray());
    }

    static void Translations()
    {
        Console.WriteLine("[1] Translations");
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
        Console.WriteLine("[2] Texts used by the code");
        string code = string.Join("\n", Directory.GetFiles(src, "*.cs").Where(f => Path.GetFileName(f) != "LangTable.cs").Select(File.ReadAllText).ToArray());
        var used = Regex.Matches(code, "\"((?:msg|why|wheel)\\.\\w+)\"").Cast<Match>().Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(code, "\\bId = \"(\\w+)\"").Cast<Match>().SelectMany(m => new[] { "emote." + m.Groups[1].Value, "emote." + m.Groups[1].Value + ".short" }))
            .Distinct().ToArray();
        var known = LangTable.All["English"].Keys.ToArray();
        Check(used.Length > 0 && !used.Except(known).Any(), "every text used exists", string.Join(", ", used.Except(known).ToArray()));
        Check(!known.Except(used).Any(), "every text is used", string.Join(", ", known.Except(used).ToArray()));
    }

    static void GameLanguages(string gameDir)
    {
        Console.WriteLine("[3] Installed game");
        string data = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(gameDir, @"valheim_Data\resources.assets")));
        var m = Regex.Match(data, "English\"?,\"?Swedish[\\w\",]+");
        var names = m.Value.Replace("\"", "").Split(new[] { ',' });
        var missing = LangTable.All.Keys.Except(names).ToArray();
        Check(m.Success && missing.Length == 0, "the game uses the same language names", string.Join(", ", missing));
    }

    static void Migration()
    {
        Console.WriteLine("[4] Settings from 1.0.1");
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
}
