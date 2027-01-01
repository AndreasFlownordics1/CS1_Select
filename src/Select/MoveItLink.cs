using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework.Plugins;

namespace CS1Select
{
    /// <summary>
    /// What this mod wants from Move It. The part that knows Move It is a file inside this one and is only taken out when Move It is there, so the
    /// mod also works without it.
    /// </summary>
    public static class MoveItLink
    {
        /// <summary>The props that are selected in Move It.</summary>
        public static Func<List<uint>> Selected;
        /// <summary>True while the player has Move It in the hand.</summary>
        public static Func<bool> InUse;
        /// <summary>Tells Move It about a change, so that its own undo takes it back.</summary>
        public static Action<Step> Did;

        public static bool There { get { return Selected != null; } }

        public static void Connect()
        {
            // It can have been turned off since the last city. Then its keys are free again.
            if (!IsOn) { Selected = null; InUse = null; Did = null; return; }
            if (There) return;
            Inside("MoveItLink.dll").GetType("CS1Select.Link.Link", true).GetMethod("Connect").Invoke(null, null);
        }

        /// <summary>True when Move It was turned on after this mod had taken its name. Then there are two of that name until the game starts again.</summary>
        public static bool NeedsRestart { get { return MoveItName.Ours != null && IsOn; } }

        /// <summary>Loads a file that lies inside this one.</summary>
        public static Assembly Inside(string name)
        {
            using (Stream s = typeof(MoveItLink).Assembly.GetManifestResourceStream(name))
            {
                byte[] file = new byte[s.Length];
                int got = 0;
                while (got < file.Length) got += s.Read(file, got, file.Length - got);
                return Assembly.Load(file);
            }
        }

        /// <summary>True while the player has the real Move It turned on.</summary>
        public static bool IsOn
        {
            get
            {
                foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
                    if (p.isEnabled) foreach (Assembly a in p.GetAssemblies()) if (a.GetName().Name == "MoveIt" && a != MoveItName.Ours) return true;
                return false;
            }
        }
    }

    /// <summary>
    /// Other mods look for Move It by name. When it is not on, a small file inside this one takes the name, and sends them to the tool here.
    /// MOVEIT.md says who asks for what, and why it has to be loaded after all other mods.
    /// </summary>
    public static class MoveItName
    {
        public static Assembly Ours { get; private set; }

        public static void Take()
        {
            try
            {
                if (Ours != null || MoveItLink.IsOn) return;
                Assembly small = MoveItLink.Inside("MoveIt.dll");
                // Mods look in the lists of the other mods to see whether Move It is there.
                foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
                    if (p.GetAssemblies().Contains(typeof(MoveItName).Assembly)) p.AddAssembly(small);
                Ours = small;
                small.GetType("MoveIt.MoveItTool", true).GetMethod("Connect").Invoke(null, null);
            }
            catch (Exception e) { MoveTool.Sort = typeof(MoveTool); Mod.Fail("Other mods will not find Move It here.", e); }
        }
    }
}
