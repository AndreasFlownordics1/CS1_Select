// Copies the game's code under other names, so the Unity editor can use it next to its own: Patch.exe <Managed folder> <target folder>
// A mod is told about the other names in the same way: Patch.exe <Managed folder> <target folder> <mod>
// Only the copy in bin is changed. The parts that need Steam, a city or money are replaced by empty ones.
using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Patch
{
    // Unity calls the scripts of every project Assembly-CSharp, and the test's own scripts need that name.
    static readonly Dictionary<string, string> Names = new Dictionary<string, string> { { "Assembly-CSharp", "CitiesGame" }, { "Assembly-CSharp-firstpass", "CitiesGame-firstpass" } };
    /// <summary>Parts of the game that are only opened and closed. Nothing in them runs.</summary>
    static readonly string[] Empty = { "PoliciesPanel", "EconomyPanel", "UnlockingPanel", "EconomyWrapper", "DefaultTool" };
    /// <summary>What a new road changes around it: the land, the squares for houses, the picture of it and so on. There is none of it in the test.</summary>
    static readonly string[] Around = { "NetSegment.UpdateZones", "ZoneManager.UpdateBlocks", "PropManager.UpdateProps", "TreeManager.UpdateTrees", "ElectricityManager.UpdateGrid", "WaterManager.UpdateGrid",
        "TerrainModify.UpdateArea", "RenderManager.UpdateInstance", "RenderManager.UpdateGroup", "RenderManager.UpdateGroups", "CoverageManager.CoverageUpdated", "NetTool.DispatchPlacementEffect" };
    /// <summary>The tools that are used on the map. They run before other scripts, and the test has a mouse of its own.</summary>
    static readonly string[] Tools = { "ToolBase", "ToolController", "NetTool" };

    static int Main(string[] a)
    {
        DefaultAssemblyResolver found = new DefaultAssemblyResolver();
        found.AddSearchDirectory(a[0]);
        if (a.Length > 2) { found.AddSearchDirectory(a[1]); found.AddSearchDirectory(Path.GetDirectoryName(a[2])); }
        if (a.Length > 2)
        {
            AssemblyDefinition mod = AssemblyDefinition.ReadAssembly(a[2], new ReaderParameters { AssemblyResolver = found });
            foreach (AssemblyNameReference r in mod.MainModule.AssemblyReferences) if (Names.ContainsKey(r.Name)) r.Name = Names[r.Name];
            // Move It asks Unity whether Shift is held while it moves something. Unity only answers while it draws, and here it is never held.
            foreach (TypeDefinition t in mod.MainModule.GetTypes()) foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody || t.Name != "BaseTransformAction") continue;
                foreach (Instruction i in m.Body.Instructions)
                {
                    MethodReference asked = i.Operand as MethodReference;
                    if (asked == null || asked.DeclaringType.FullName != "UnityEngine.Event") continue;
                    if (asked.Name == "get_current") { i.OpCode = OpCodes.Ldc_I4_0; i.Operand = null; }
                    else if (asked.Name == "get_shift") { i.OpCode = OpCodes.Nop; i.Operand = null; }
                }
            }
            mod.Write(Path.Combine(a[1], Path.GetFileName(a[2])));
            return 0;
        }
        // Only the game's own program can answer these. Nothing here talks to Steam.
        AssemblyDefinition shared = AssemblyDefinition.ReadAssembly(Path.Combine(a[0], "ColossalManaged.dll"), new ReaderParameters { AssemblyResolver = found });
        foreach (TypeDefinition t in shared.MainModule.GetTypes())
            if (t.Namespace == "ColossalFramework.PlatformServices") foreach (MethodDefinition m in t.Methods) if (m.IsInternalCall) { m.IsInternalCall = false; m.IsIL = m.IsManaged = true; Body(m, null); }
        shared.Write(Path.Combine(a[1], "ColossalManaged.dll"));
        foreach (KeyValuePair<string, string> name in Names)
        {
            AssemblyDefinition d = AssemblyDefinition.ReadAssembly(Path.Combine(a[0], name.Key + ".dll"), new ReaderParameters { AssemblyResolver = found });
            d.Name.Name = name.Value;
            d.MainModule.Name = name.Value + ".dll";
            foreach (AssemblyNameReference r in d.MainModule.AssemblyReferences) if (Names.ContainsKey(r.Name)) r.Name = Names[r.Name];
            if (name.Key == "Assembly-CSharp") Change(d.MainModule);
            d.Write(Path.Combine(a[1], name.Value + ".dll"));
        }
        return 0;
    }

    static void Change(ModuleDefinition game)
    {
        foreach (string type in Empty) foreach (MethodDefinition m in game.GetType(type).Methods) if (m.HasBody && !m.IsConstructor) Body(m, null);
        // Every expansion is there, and there is always enough money.
        Body(Method(game, "SteamHelper", "IsDLCOwned"), delegate(ILProcessor il) { il.Emit(OpCodes.Ldc_I4_1); });
        foreach (string name in new string[] { "PeekResource", "FetchResource" }) foreach (MethodDefinition m in game.GetType("EconomyManager").Methods) if (m.Name == name) Body(m, delegate(ILProcessor il) { il.Emit(OpCodes.Ldarg_2); });
        // No university gives a bonus.
        Body(Method(game, "UniqueFacultyAI", "IncreaseByBonus"), delegate(ILProcessor il) { il.Emit(OpCodes.Ldarg_1); });
        foreach (string name in Around)
        {
            string[] n = name.Split('.');
            foreach (MethodDefinition m in game.GetType(n[0]).Methods) if (m.Name == n[1]) Body(m, null);
        }
        Land(game);
        Save(game);
        Mouse(game);
    }

    /// <summary>The land keeps its shape, but the class BenchLand remembers where the game has changed it. The test tells the roads there afterwards.</summary>
    static void Land(ModuleDefinition game)
    {
        TypeDefinition land = Class(game, "BenchLand");
        FieldDefinition changed = Field(land, "Changed", game.TypeSystem.Boolean);
        foreach (MethodDefinition m in game.GetType("TerrainModify").Methods)
        {
            if (m.Name != "UpdateArea" || m.Parameters.Count != 7 || m.Parameters[0].ParameterType.FullName != "System.Single") continue;
            Body(m, null);
            Instruction end = m.Body.Instructions[0];
            ILProcessor il = m.Body.GetILProcessor();
            Action<Instruction> add = delegate(Instruction i) { il.InsertBefore(end, i); };
            // Squares for houses do not move a road.
            add(il.Create(OpCodes.Ldarg, m.Parameters[4]));
            add(il.Create(OpCodes.Ldarg, m.Parameters[5]));
            add(il.Create(OpCodes.Or));
            add(il.Create(OpCodes.Brfalse, end));
            string[] names = { "MinX", "MinZ", "MaxX", "MaxZ" };
            for (int i = 0; i < 4; i++)
            {
                FieldDefinition f = Field(land, names[i], game.TypeSystem.Single);
                add(il.Create(OpCodes.Ldsfld, f));
                add(il.Create(OpCodes.Ldarg, m.Parameters[i]));
                add(il.Create(OpCodes.Call, game.ImportReference(typeof(Math).GetMethod(i < 2 ? "Min" : "Max", new Type[] { typeof(float), typeof(float) }))));
                add(il.Create(OpCodes.Stsfld, f));
            }
            add(il.Create(OpCodes.Ldc_I4_1));
            add(il.Create(OpCodes.Stsfld, changed));
            return;
        }
        throw new Exception("TerrainModify.UpdateArea was not found.");
    }

    /// <summary>The game only remembers, in the class BenchSave, that it was asked to save. The test says when it is done.</summary>
    static void Save(ModuleDefinition game)
    {
        FieldDefinition name = Field(Class(game, "BenchSave"), "Name", game.TypeSystem.String), saving = null;
        TypeDefinition panel = game.GetType("SavePanel");
        foreach (FieldDefinition f in panel.Fields) if (f.Name == "m_IsSaving") saving = f;
        Body(Method(game, "SavePanel", "Awake"), null);
        foreach (MethodDefinition m in panel.Methods)
        {
            if (m.Name != "SaveGame" || m.Parameters.Count != 1) continue;
            Body(m, delegate(ILProcessor il)
            {
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Stsfld, name);
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Volatile);
                il.Emit(OpCodes.Stsfld, saving);
                il.Emit(OpCodes.Ldc_I4_1);
            });
            return;
        }
        throw new Exception("SavePanel.SaveGame was not found.");
    }

    static TypeDefinition Class(ModuleDefinition game, string name)
    {
        TypeDefinition t = new TypeDefinition("", name, TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, game.TypeSystem.Object);
        game.Types.Add(t);
        return t;
    }

    static FieldDefinition Field(TypeDefinition owner, string name, TypeReference type)
    {
        FieldDefinition f = new FieldDefinition(name, FieldAttributes.Public | FieldAttributes.Static, type);
        owner.Fields.Add(f);
        return f;
    }

    /// <summary>The tools ask Unity for the mouse and the size of the screen. In the copy they ask the class BenchMouse, which the test fills in.</summary>
    static void Mouse(ModuleDefinition game)
    {
        TypeDefinition mouse = Class(game, "BenchMouse");
        Dictionary<string, FieldDefinition> fields = new Dictionary<string, FieldDefinition>();
        AssemblyNameReference unity = null;
        foreach (AssemblyNameReference r in game.AssemblyReferences) if (r.Name == "UnityEngine") unity = r;
        MethodReference order = new MethodReference(".ctor", game.TypeSystem.Void, new TypeReference("UnityEngine", "DefaultExecutionOrder", game, unity)) { HasThis = true };
        order.Parameters.Add(new ParameterDefinition(game.TypeSystem.Int32));
        foreach (string name in Tools)
        {
            TypeDefinition type = game.GetType(name);
            if (name != "ToolBase")
            {
                CustomAttribute first = new CustomAttribute(order);
                first.ConstructorArguments.Add(new CustomAttributeArgument(game.TypeSystem.Int32, -200));
                type.CustomAttributes.Add(first);
            }
            foreach (MethodDefinition m in type.Methods)
            {
                if (!m.HasBody) continue;
                foreach (Instruction i in m.Body.Instructions)
                {
                    MethodReference called = i.Operand as MethodReference;
                    if (called == null) continue;
                    string field = null;
                    switch (called.DeclaringType.FullName + "." + called.Name)
                    {
                        // Unity hides a click from everybody while there is no window.
                        case "UnityEngine.Event.get_type": i.Operand = new MethodReference("get_rawType", called.ReturnType, called.DeclaringType) { HasThis = true }; continue;
                        case "UnityEngine.Input.get_mousePosition": field = "Position"; break;
                        case "UnityEngine.Screen.get_width": field = "Wide"; break;
                        case "UnityEngine.Screen.get_height": field = "Tall"; break;
                        case "UnityEngine.Cursor.get_visible": field = "Visible"; break;
                        default: continue;
                    }
                    if (!fields.ContainsKey(field)) fields[field] = Field(mouse, field, called.ReturnType);
                    i.OpCode = OpCodes.Ldsfld;
                    i.Operand = fields[field];
                }
            }
        }
    }

    static MethodDefinition Method(ModuleDefinition game, string type, string name)
    {
        foreach (MethodDefinition m in game.GetType(type).Methods) if (m.Name == name) return m;
        throw new Exception(type + "." + name + " was not found.");
    }

    /// <summary>A new body that returns what is put on the stack, or nothing.</summary>
    static void Body(MethodDefinition m, Action<ILProcessor> value)
    {
        m.Body = new MethodBody(m);
        ILProcessor il = m.Body.GetILProcessor();
        if (value != null) value(il);
        else if (m.ReturnType.FullName != "System.Void")
        {
            m.Body.InitLocals = true;
            m.Body.Variables.Add(new VariableDefinition(m.ReturnType));
            il.Emit(OpCodes.Ldloc_0);
        }
        il.Emit(OpCodes.Ret);
    }
}
