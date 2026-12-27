// Offline tests for Grapple It. Runs on .NET Framework, outside the game (no Unity runtime): the cooldown maths, whether the
// patches fit the REAL assembly_valheim.dll of the user's install, and whether the game code still works the way they rely on.
using System;
using System.IO;
using System.Linq;
using GrappleIt;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class OfflineTests
{
    static int _pass, _fail;

    static void Check(bool ok, string name, object detail = null)
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (ok || detail == null ? "" : "  -> " + detail));
    }

    static bool Near(double a, double b, double tolerance = 1e-5) { return Math.Abs(a - b) <= tolerance; }

    static int Main(string[] args)
    {
        try { Cooldown(); Flight(); Patches(args[0]); }
        catch (Exception e) { Check(false, "unexpected exception", e); }
        Console.WriteLine("\nRESULT: {0} passed, {1} failed", _pass, _fail);
        return _fail == 0 ? 0 : 1;
    }

    static void Cooldown()
    {
        Console.WriteLine("[1] Cooldown");
        Check(GrappleRules.Cooldown(2f, 100) == 2f, "100% is exactly the vanilla time");
        Check(Near(GrappleRules.Cooldown(2f, 33), 0.66), "33% of 2 s is 0.66 s", GrappleRules.Cooldown(2f, 33));
        Check(GrappleRules.Cooldown(2f, 0) == 0f, "0% is exactly 0");
        Check(GrappleRules.Cooldown(2f, -5) == 0f && GrappleRules.Cooldown(2f, 250) == 2f, "values outside 0-100 are limited");
        Check(Enumerable.Range(0, 100).All(p => GrappleRules.Cooldown(2f, p) < GrappleRules.Cooldown(2f, p + 1)), "every step of the slider is slower than the one below");
        Check(GrappleRules.IsInstant(GrappleRules.Cooldown(2f, 0)) && !GrappleRules.IsInstant(GrappleRules.Cooldown(2f, 5)), "0% is instant, 5% is a real reload");
    }

    static void Flight()
    {
        Console.WriteLine("[2] Range: the game's flight steps with speed and gravity multiplied");
        foreach (double k in new[] { 1.0, 1.5, 2, 3 })
            foreach (double angle in new[] { -60.0, 0, 45, 90 })
            {
                double a = angle * Math.PI / 180, x = 0, y = 0, vx = 40 * k * Math.Cos(a), vy = 40 * k * Math.Sin(a), x1 = 0, y1 = 0, wx = 40 * Math.Cos(a), wy = 40 * Math.Sin(a);
                for (int i = 0; i < 50; i++) { vy -= 10 * k * 0.02; x += vx * 0.02; y += vy * 0.02; wy -= 10 * 0.02; x1 += wx * 0.02; y1 += wy * 0.02; }
                Check(Near(x, k * x1, 1e-6) && Near(y, k * y1, 1e-6), "x" + k + " at " + angle + " degrees ends exactly " + k + " times farther");
            }
    }

    static bool Uses(TypeDefinition type, string method, string member)
    {
        return type.Methods.Where(m => m.Name == method && m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MemberReference && ((MemberReference)i.Operand).Name == member);
    }

    static void Patches(string game)
    {
        Console.WriteLine("[3] Patches against the installed game");
        // Applying the patches needs the game's own Mono runtime (.NET Framework cannot load Player), so this reads the
        // assemblies with Cecil and checks what Harmony would: target exists, injected parameters match it.
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.Combine(game, @"valheim_Data\Managed"));
        resolver.AddSearchDirectory(Path.Combine(game, @"BepInEx\core"));
        ModuleDefinition mod = ModuleDefinition.ReadModule(typeof(GrappleRules).Assembly.Location,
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
                foreach (ParameterDefinition p in patch.Parameters)
                {
                    TypeReference expected = p.Name == "__instance" ? owner : p.Name == "__result" ? targets[0].ReturnType
                        : targets[0].Parameters.Where(q => q.Name == p.Name).Select(q => q.ParameterType).FirstOrDefault();
                    Check(expected != null && p.ParameterType.FullName.Replace("&", "") == expected.FullName,
                        type.Name + "." + patch.Name + " parameter " + p.Name, expected);
                }
        }
        Check(patches == 13, "13 patch classes checked", patches);

        // The mod is compiled against publicized copies; everything it uses must exist in the real assemblies too.
        string[] missing = mod.GetMemberReferences().Where(r => r is MethodReference
            ? ((MethodReference)r).Resolve() == null : ((FieldReference)r).Resolve() == null).Select(r => r.FullName).ToArray();
        Check(missing.Length == 0, "all game, Unity and BepInEx members used by the mod exist", string.Join("; ", missing));

        Console.WriteLine("[4] Game behaviour the patches rely on");
        ModuleDefinition valheim = ModuleDefinition.ReadModule(Path.Combine(game, @"valheim_Data\Managed\assembly_valheim.dll"));
        Func<string, TypeDefinition> t = n => valheim.GetTypes().Single(x => x.FullName == n);
        Check(Uses(t("Player"), "CheckRun", "ClearActionQueue"), "sprinting empties the action queue in Player.CheckRun");
        Check(Uses(t("Player"), "QueueReloadAction", "GetWeaponLoadingTime"), "a reload takes GetWeaponLoadingTime");
        Check(Uses(t("Player"), "QueueReloadAction", "m_blockReload") && Uses(t("Player"), "QueueReloadAction", "m_grappling"), "a reload waits for m_blockReload and m_grappling");
        Check(Uses(t("Attack"), "ProjectileAttackTriggered", "m_blockReload"), "a shot sets m_blockReload in ProjectileAttackTriggered");
        Check(Uses(t("Character"), "UpdateWalking", "InMinorActionSlowdown"), "the reload animation slows walking down");
        Check(Uses(t("GrapplingPoint"), "Update", "m_maxLength"), "the rope breaks beyond m_maxLength");
        Check(Uses(t("GrapplingPoint"), "Update", "m_breakingTime"), "time without progress is summed in m_breakingTime");
        Check(Uses(t("Humanoid"), "StartAttack", "InMinorAction") && Uses(t("Attack"), "Start", "InMinorAction"), "the end of the reload animation blocks the next shot");
        Check(Uses(t("Projectile"), "SpawnOnHit", "Activate"), "the projectile activates the grapple point");
    }
}
