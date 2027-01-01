// Loads the player's own mods in the same steps as the game's PluginManager, with the game's own rule for finding a file by name, and lets
// each one make its code that touches Move It ready to run. A name that is missing or has another type fails here.
//   Names.exe <Managed> <mod folder>...      the folders in the order the game takes them, local ones first
//   A = before the last one: the finished CS1_Select.dll, which has to find the mods that want to be asked when something is copied.
//   A + before a folder: its files are loaded after all the others, the way our big file can bring the small one in.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

class Names
{
    static readonly Dictionary<Assembly, string> file = new Dictionary<Assembly, string>();
    static readonly List<Assembly> loaded = new List<Assembly>();
    static readonly Dictionary<Assembly, string> from = new Dictionary<Assembly, string>();
    static int bad;
    const string NoUnity = "MissingMethodException: Cannot find the requested method.";

    static string Whose(Assembly a) { string s; return a == null ? "nothing" : from.TryGetValue(a, out s) ? s + " " + a.GetName().Version : a.FullName; }

    static void Load(Assembly k, List<Assembly> seen)
    {
        if (seen.Contains(k)) return;
        seen.Add(k);
        foreach (AssemblyName needed in k.GetReferencedAssemblies())
            foreach (Assembly other in new List<Assembly>(file.Keys))
                if (other.GetName().FullName == needed.FullName) Load(other, seen);
        Assembly a = Assembly.Load(File.ReadAllBytes(file[k]));
        if (!from.ContainsKey(a)) { from[a] = Path.GetFileName(Path.GetDirectoryName(file[k])) + "\\" + Path.GetFileName(file[k]); loaded.Add(a); }
    }

    static string Short(Exception e) { while (e.InnerException != null) e = e.InnerException; return e.GetType().Name + ": " + e.Message.Split('\n')[0]; }

    static void Ready(Assembly a)
    {
        string name = a.GetName().Name;
        try { a.GetExportedTypes(); }
        catch (Exception e) { bad++; Console.WriteLine("  FAIL " + name + " cannot list its public classes. " + Short(e)); return; }
        Type[] all;
        try { all = a.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types; }
        int ok = 0, failed = 0, unity = 0; List<string> uses = new List<string>();
        foreach (Type t in all)
        {
            if (t == null || t.FullName.IndexOf("MoveIt", StringComparison.OrdinalIgnoreCase) < 0 || t.ContainsGenericParameters) continue;
            foreach (MethodBase m in Methods(t))
            {
                if (m.IsAbstract || m.ContainsGenericParameters) continue;
                try { m.MethodHandle.GetFunctionPointer(); ok++; }
                // Move It's own code asks Unity for the city as soon as it is touched. There is no Unity here. A name that is really missing
                // says which one it is.
                catch (Exception e)
                {
                    if (Short(e) == NoUnity) { Uses(a, m, uses); unity++; continue; }
                    failed++; bad++; Console.WriteLine("  FAIL " + t.FullName + "." + m.Name + ". " + Short(e));
                    continue;
                }
                Uses(a, m, uses);
            }
        }
        if (ok + failed > 0) Console.WriteLine("  " + (failed == 0 ? "ok   " : "FAIL ") + name + ", " + ok + " methods ready" + (unity > 0 ? ", " + unity + " need Unity" : "") + (uses.Count > 0 ? ", uses " + string.Join(" and ", uses.ToArray()) : ""));
    }

    static IEnumerable<MethodBase> Methods(Type t)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (MethodBase m in t.GetMethods(All)) yield return m;
        foreach (MethodBase m in t.GetConstructors(All)) yield return m;
    }

    /// <summary>Which file the names in the code of this method lead to.</summary>
    static void Uses(Assembly a, MethodBase m, List<string> uses)
    {
        MethodBody b = m.GetMethodBody();
        byte[] il = b == null ? null : b.GetILAsByteArray();
        for (int i = 0; il != null && i + 3 < il.Length; i++)
        {
            int token = BitConverter.ToInt32(il, i);
            if (token >> 24 != 1) continue;
            Type t;
            try { t = a.ManifestModule.ResolveType(token); } catch { continue; }
            if (t == null || !t.Assembly.GetName().Name.StartsWith("MoveIt")) continue;
            string s = Whose(t.Assembly);
            if (!uses.Contains(s)) uses.Add(s);
        }
    }

    /// <summary>Our mod looks for the ones that want to be asked when something is copied, and gets ready to ask each of them.</summary>
    static void Ask(string mod)
    {
        Type others = Assembly.LoadFrom(mod).GetType("CS1Select.Others", true);
        MethodInfo add = others.GetMethod("Add");
        PropertyInfo count = others.GetProperty("Count");
        foreach (Assembly a in loaded)
        {
            Type[] all;
            try { all = a.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types; }
            foreach (Type t in all)
            {
                if (t == null) continue;
                int before = (int)count.GetValue(null, null);
                try { add.Invoke(null, new object[] { t }); }
                catch (Exception e) { bad++; Console.WriteLine("  FAIL " + t.FullName + " cannot be asked. " + Short(e)); continue; }
                if ((int)count.GetValue(null, null) > before) Console.WriteLine("  " + a.GetName().Name + " can be asked");
            }
        }
        Console.WriteLine("  " + count.GetValue(null, null) + " mods can be asked");
        if ((int)count.GetValue(null, null) == 0) bad++;
    }

    static int Main(string[] p)
    {
        string mod = null;
        if (p[p.Length - 1].StartsWith("=")) { mod = p[p.Length - 1].Substring(1); Array.Resize(ref p, p.Length - 1); }
        Assembly game = Assembly.LoadFrom(Path.Combine(p[0], "Assembly-CSharp.dll"));
        // The same steps as BuildConfig.CurrentDomain_AssemblyResolve. That one also writes to the log of the game, which needs Unity.
        MethodInfo compare = game.GetType("BuildConfig").GetMethod("Compare", BindingFlags.Static | BindingFlags.NonPublic);
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object o, ResolveEventArgs e)
        {
            AssemblyName want = new AssemblyName(e.Name); Assembly best = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == want.Name) best = (Assembly)compare.Invoke(null, new object[] { want, best, a });
            if (want.Name.StartsWith("MoveIt")) Console.WriteLine("  asked for " + want.Name + " " + want.Version + ", got " + Whose(best));
            return best;
        };
        for (int i = 1; i < p.Length; i++)
            if (!p[i].StartsWith("+")) foreach (string dll in Directory.GetFiles(p[i], "*.dll")) { Assembly k = Assembly.ReflectionOnlyLoad(File.ReadAllBytes(dll)); file[k] = dll; }
        List<Assembly> seen = new List<Assembly>();
        foreach (Assembly k in new List<Assembly>(file.Keys)) Load(k, seen);
        foreach (string late in p)
            if (late.StartsWith("+"))
                foreach (string dll in Directory.GetFiles(late.Substring(1), "*.dll"))
                {
                    Assembly a = Assembly.Load(File.ReadAllBytes(dll));
                    from[a] = "late " + Path.GetFileName(dll); loaded.Add(a);
                }
        foreach (Assembly a in loaded) if (a.GetName().Name.StartsWith("MoveIt")) Console.WriteLine("  there is " + Whose(a));
        foreach (Assembly a in loaded) if (!a.GetName().Name.StartsWith("MoveIt")) Ready(a);
        foreach (string s in new string[] { "MoveIt.MoveItTool, MoveIt", "MoveIt.Action,MoveIt" })
        {
            Type t = Type.GetType(s, false);
            if (t == null) bad++;
            Console.WriteLine("  Find It and ACME ask for " + s + ", and get " + Whose(t == null ? null : t.Assembly));
        }
        if (mod != null) Ask(mod);
        return bad == 0 ? 0 : 1;
    }
}
