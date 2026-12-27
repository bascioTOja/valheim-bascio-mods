// Offline tests for Zoom It. Runs on .NET Framework, outside the game (no Unity runtime): the zoom maths, and whether the
// patches fit the REAL assembly_valheim.dll / assembly_utils.dll of the user's install.
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ZoomIt;

static class OfflineTests
{
    static int _pass, _fail;

    static void Check(bool ok, string name, object detail = null)
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (ok || detail == null ? "" : "  -> " + detail));
    }

    static bool Near(double a, double b, double tolerance = 1e-6) { return Math.Abs(a - b) <= tolerance; }

    static void Run(ZoomState s, double seconds, int fps, double speed = 12)
    {
        for (int i = 0; i < seconds * fps; i++) s.Tick(1.0 / fps, speed);
    }

    static int Main(string[] args)
    {
        try { Maths(); Patches(args[0]); }
        catch (Exception e) { Check(false, "unexpected exception", e); }
        Console.WriteLine("\nRESULT: {0} passed, {1} failed", _pass, _fail);
        return _fail == 0 ? 0 : 1;
    }

    static void Maths()
    {
        Console.WriteLine("[1] Field of view");
        Check(Near(ZoomState.Fov(65, 1), 65), "x1 leaves the field of view unchanged");
        double half = Math.PI / 360;
        foreach (double p in new[] { 2.0, 4, 50, 100 })
            Check(Near(Math.Tan(65 * half) / Math.Tan(ZoomState.Fov(65, p) * half), p), "x" + p + " magnifies exactly " + p + " times");

        Console.WriteLine("[2] Press, wheel, release");
        var s = new ZoomState();
        Check(!s.Zoomed && !s.Held, "starts without zoom");
        s.Press(4, 1, 20); Run(s, 2, 60);
        Check(s.Power == 4, "a press eases to exactly the default power", s.Power);
        s.Scroll(1, 1.25, 1, 20); Run(s, 2, 60);
        Check(Near(s.Power, 5), "one notch up multiplies by the step", s.Power);
        s.Scroll(-1, 1.25, 1, 20); Run(s, 2, 60);
        Check(Near(s.Power, 4), "one notch down undoes it", s.Power);
        s.Scroll(100, 1.25, 1, 20); Run(s, 2, 60);
        Check(s.Power == 20, "clamped to the maximum", s.Power);
        s.Scroll(-1, 1.25, 1, 20); Run(s, 2, 60);
        Check(Near(s.Power, 16), "leaves the maximum with the first notch back", s.Power);
        s.Scroll(-100, 1.25, 2, 20); Run(s, 2, 60);
        Check(s.Power == 2, "clamped to the minimum", s.Power);
        s.Release(); s.Scroll(5, 1.25, 1, 20); Run(s, 2, 60);
        Check(s.Power == 1 && !s.Zoomed && !s.Held, "release eases back to exactly x1 and ignores the wheel", s.Power);
        s.Press(4, 1, 20); Run(s, 2, 60);
        Check(s.Power == 4, "a new press starts at the default again", s.Power);
        s.Scroll(3, 1.25, 1, 20); Run(s, 2, 60); s.Release(); Run(s, 0.05, 60); s.Press(4, 1, 20); Run(s, 2, 60);
        Check(s.Power == 4, "also when pressed again before the view has eased back", s.Power);
        s.Reset();
        Check(s.Power == 1 && !s.Held, "reset drops the zoom at once");
        s.Press(4, 6, 20); Run(s, 2, 60);
        Check(s.Power == 6, "default below the minimum is raised to it", s.Power);
        s.Press(0.02, 0.07, 50); Run(s, 2, 60);
        Check(s.Power == 0.07, "default may be below x1, but not below the minimum", s.Power);
        s.Press(100, 0.07, 50); Run(s, 2, 60);
        Check(s.Power == 50, "default above the maximum is lowered to it", s.Power);
        s.Press(4, 6, 2); Run(s, 2, 60);
        Check(s.Power == 6, "minimum above the maximum: the minimum wins", s.Power);

        s.Reset(); s.Press(4, 0.1, 50); s.Scroll(-100, 1.25, 0.1, 50); Run(s, 2, 60);
        Check(s.Power == 0.1 && s.Magnification == 1, "the wheel goes below x1 without widening the field of view", s.Power);
        s.Release(); Run(s, 2, 60);
        Check(s.Power == 1, "release also returns from a pulled back camera", s.Power);

        Console.WriteLine("[2b] Camera distance (own, closest 1, farthest 6)");
        double[] own = { 1, 3, 6 };
        Check(own.All(d => ZoomState.Distance(d, 1, 6, 1) == d), "x1 keeps the player's own distance");
        Check(own.All(d => new[] { 2.0, 4, 50 }.All(p => Near(ZoomState.Distance(d, 1, 6, p), 1))), "from x2 up always the closest distance");
        Check(own.All(d => Near(ZoomState.Distance(d, 1, 6, 0.5), 12) && Near(ZoomState.Distance(d, 1, 6, 0.1), 60)),
            "from x0.5 down the same distance wherever the camera was");
        Check(own.All(d => Enumerable.Range(0, 400).All(i => ZoomState.Distance(d, 1, 6, 0.1 * Math.Pow(1.02, i))
            >= ZoomState.Distance(d, 1, 6, 0.1 * Math.Pow(1.02, i + 1)) - 1e-9)), "zooming in never moves the camera away");

        Console.WriteLine("[3] Easing");
        double[] atFps = new[] { 20, 60, 240 }.Select(fps => { var z = new ZoomState(); z.Press(4, 1, 20); Run(z, 0.1, fps); return z.Power; }).ToArray();
        Check(Near(atFps[0], atFps[1]) && Near(atFps[1], atFps[2]), "same zoom after 0.1 s at 20, 60 and 240 fps", string.Join(" / ", atFps));
        s.Reset(); s.Press(4, 1, 20); s.Tick(0.25, 12);
        Check(Near(Math.Log(s.Power) / Math.Log(4), 0.95, 0.001), "95% of the way after 3 / speed seconds", s.Power);
        s.Reset(); s.Press(4, 1, 20);
        double last = 1; bool monotonic = true;
        for (int i = 0; i < 120; i++) { s.Tick(1 / 60.0, 12); monotonic &= s.Power >= last && s.Power <= 4; last = s.Power; }
        Check(monotonic, "never overshoots or goes back");
        s.Reset(); s.Press(4, 1, 20); s.Tick(0, 12);
        Check(s.Power == 1, "a frame of zero length changes nothing");
    }

    static void Patches(string game)
    {
        Console.WriteLine("[4] Patches against the installed game");
        // Applying the patches needs the game's own Mono runtime (.NET Framework cannot load Player or GameCamera), so this
        // reads the assemblies with Cecil and checks what Harmony would: target exists, injected parameters match it.
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.Combine(game, @"valheim_Data\Managed"));
        resolver.AddSearchDirectory(Path.Combine(game, @"BepInEx\core"));
        ModuleDefinition mod = ModuleDefinition.ReadModule(typeof(ZoomState).Assembly.Location,
            new ReaderParameters { AssemblyResolver = resolver });

        int patches = 0;
        foreach (TypeDefinition type in mod.Types)
        {
            CustomAttribute attribute = type.CustomAttributes.FirstOrDefault(c => c.AttributeType.Name == "HarmonyPatch");
            if (attribute == null) continue;
            patches++;
            var owner = (TypeReference)attribute.ConstructorArguments[0].Value;
            var name = (string)attribute.ConstructorArguments[1].Value;
            MethodDefinition[] targets = owner.Resolve().Methods.Where(m => m.Name == name).ToArray();
            Check(targets.Length == 1, type.Name + ": exactly one " + owner.Name + "." + name, targets.Length);
            if (targets.Length != 1) continue;
            foreach (MethodDefinition patch in type.Methods.Where(m => m.Name == "Prefix" || m.Name == "Postfix" || m.Name == "Finalizer"))
                foreach (ParameterDefinition p in patch.Parameters.Where(q => q.Name != "__state"))
                {
                    TypeReference expected = p.Name == "__instance" ? owner : p.Name == "__result" ? targets[0].ReturnType
                        : targets[0].Parameters.Where(q => q.Name == p.Name).Select(q => q.ParameterType).FirstOrDefault();
                    Check(expected != null && p.ParameterType.FullName.Replace("&", "") == expected.FullName,
                        type.Name + "." + patch.Name + " parameter " + p.Name, expected);
                }
        }
        Check(patches == 4, "4 patch classes checked", patches);

        // The mod is compiled against publicized copies; everything it uses must exist in the real assemblies too.
        string[] missing = mod.GetMemberReferences().Where(r => r is MethodReference
            ? ((MethodReference)r).Resolve() == null : ((FieldReference)r).Resolve() == null).Select(r => r.FullName).ToArray();
        Check(missing.Length == 0, "all game, Unity and BepInEx members used by the mod exist", string.Join("; ", missing));
    }
}
