using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using CS1Select;
using HarmonyLib;

/// <summary>Checks the finished mod against the game's own code, without running the game: are the places it changes still there?</summary>
static class CodeTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok      " : "FAILED  ") + what); if (!ok) failed++; }

    static int Main(string[] folders)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object o, ResolveEventArgs e)
        {
            foreach (string f in folders) { string p = Path.Combine(f, new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        try { Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        return failed == 0 ? 0 : 1;
    }

    static void Run()
    {
        int drawn = 0;
        MethodInfo draw = typeof(Colors).GetMethod("Draw");
        foreach (MethodBase m in CS1Select.Patches.Drawing)
        {
            drawn++;
            List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(m, null), after = new List<CodeInstruction>(CS1Select.Patches.Recolor(before, m));
            int at = after.FindIndex(delegate(CodeInstruction i) { return Equals(i.operand, draw); });
            ParameterInfo[] all = m.GetParameters();
            int number = at < 1 ? -1 : Convert.ToInt32(after[at - 1].operand);
            Check(at > 0 && after.Count == before.Count + 1 && after[at - 1].opcode == OpCodes.Ldarg_S && all[number - 1].Name == "propID", m.Name + " asks us for the color, with the number of the prop");
        }
        Check(drawn == 2, "both ways the game draws props: " + drawn);
        MethodInfo release = typeof(PropManager).GetMethod("ReleaseProp"), create = typeof(PropManager).GetMethod("CreateProp");
        Check(release.GetParameters()[0].Name == "prop" && create.GetParameters()[0].Name == "prop" && create.ReturnType == typeof(bool), "a prop is made and deleted in the known way");
        foreach (Type t in new Type[] { typeof(RoadAI), typeof(TrainTrackAI), typeof(PedestrianPathAI) })
            foreach (string f in new string[] { "m_elevatedInfo", "m_bridgeInfo", "m_slopeInfo", "m_tunnelInfo" }) if (t.GetField(f) == null) Check(false, t.Name + "." + f);

        // The game reads all the types of a mod, also when Move It is not there.
        Check(typeof(Mod).Assembly.GetExportedTypes().Length > 10, "every type of the mod can be read");
        foreach (AssemblyName n in typeof(Mod).Assembly.GetReferencedAssemblies()) if (n.Name.StartsWith("MoveIt")) Check(false, "the mod itself must not need " + n.Name);
        using (Stream s = typeof(Mod).Assembly.GetManifestResourceStream("MoveItLink.dll"))
        {
            byte[] file = new byte[s.Length];
            s.Read(file, 0, file.Length);
            Type link = Assembly.Load(file).GetType("CS1Select.Link.Link", true);
            Check(link.GetMethod("Connect") != null && link.Assembly.GetTypes().Length >= 3, "the part for Move It fits the Move It that is installed");
            Type copy = link.Assembly.GetType("CS1Select.Link.ColorCopy");
            object c = Activator.CreateInstance(copy);
            MethodInfo write = copy.GetMethod("Encode64"), read = copy.GetMethod("Decode64");
            Check(Equals(read.Invoke(c, new object[] { write.Invoke(c, new object[] { 0x00FF10 }), new Version(1, 0) }), 0x00FF10) && write.Invoke(c, new object[] { null }) == null, "a color can be saved in a file of Move It");
        }
    }
}
