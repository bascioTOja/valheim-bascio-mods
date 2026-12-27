// Makes every type/member of a game assembly public so the mod can compile against private members.
// Output goes to a gitignored folder; it is derived from the user's own install and must never be committed.
// Usage: Publicizer.exe <input.dll> <output.dll>
using System;
using System.Linq;
using Mono.Cecil;

static class Publicizer
{
    static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("usage: Publicizer <in.dll> <out.dll>"); return 1; }
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(args[0])));
        var asm = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { AssemblyResolver = resolver });
        foreach (var t in asm.MainModule.GetTypes())
        {
            if (t.IsNested) t.IsNestedPublic = true; else t.IsPublic = true;
            foreach (var m in t.Methods) { if (!m.IsPublic) m.IsPublic = true; }
            foreach (var f in t.Fields)
            {
                // Skip fields that clash with an event of the same name (C# compiler would complain).
                if (t.Events.Any(e => e.Name == f.Name)) continue;
                if (!f.IsPublic) f.IsPublic = true;
            }
        }
        asm.Write(args[1]);
        Console.WriteLine("publicized " + args[0] + " -> " + args[1]);
        return 0;
    }
}
