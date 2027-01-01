using System;
using System.IO;
using System.Reflection;
using ColossalFramework.IO;
using ICities;
using UnityEngine;

[assembly: AssemblyTitle("CS1_Select")]
[assembly: AssemblyVersion("0.9.5." + CS1Select.Mod.Copy)]

namespace CS1Select
{
    public class Mod : IUserMod
    {
        /// <summary>
        /// The end of the version. The game takes two files with the same name and version for one, and then only the copy from the Workshop is
        /// there, also when that one is turned off. So the copy that install.ps1 puts in Addons\Mods has a version of its own.
        /// </summary>
#if WORKSHOP
        internal const string Copy = "0";
#else
        internal const string Copy = "1";
#endif

        public string Name { get { return Text.Name; } }
        public string Description { get { return Text.Description; } }

        /// <summary>Called when the game has found the files of all mods.</summary>
        public void OnEnabled() { MoveItName.Take(); }

        /// <summary>The game calls this when the mod is turned off or its file is replaced, also while a city is open.</summary>
        public void OnDisabled() { Controller.Stop(); }

        public void OnSettingsUI(UIHelperBase helper)
        {
            Settings now = Controller.Current != null ? Controller.Current.Settings : Load();
            UIHelperBase keys = helper.AddGroup(Text.OptionsKeys);
            keys.AddDropdown(Text.OptionsWindow, Settings.WindowKeys, Math.Max(0, Array.IndexOf(Settings.WindowKeys, now.WindowKey)), delegate(int i) { Edit(delegate(Settings s) { s.WindowKey = Settings.WindowKeys[i]; }); });
            keys.AddDropdown(Text.OptionsPick, Settings.PickKeys, Math.Max(0, Array.IndexOf(Settings.PickKeys, now.PickKey)), delegate(int i) { Edit(delegate(Settings s) { s.PickKey = Settings.PickKeys[i]; }); });
            keys.AddDropdown(Text.OptionsMove, Settings.MoveKeys, Math.Max(0, Array.IndexOf(Settings.MoveKeys, now.MoveKey)), delegate(int i) { Edit(delegate(Settings s) { s.MoveKey = Settings.MoveKeys[i]; }); });
            keys.AddDropdown(Text.OptionsUnder, Settings.UnderKeys, Math.Max(0, Array.IndexOf(Settings.UnderKeys, now.UnderKey)), delegate(int i) { Edit(delegate(Settings s) { s.UnderKey = Settings.UnderKeys[i]; }); });
            UIHelperBase more = helper.AddGroup(Text.OptionsMore);
            more.AddCheckbox(Text.OptionsButton, now.ShowButton, delegate(bool on) { Edit(delegate(Settings s) { s.ShowButton = on; }); });
            more.AddCheckbox(Text.OptionsKeep, now.KeepColor, delegate(bool on) { Edit(delegate(Settings s) { s.KeepColor = on; }); });
        }

        public static string FilePath { get { return Path.Combine(DataLocation.localApplicationData, "CS1_Select.txt"); } }

        /// <summary>Move It's own folder.</summary>
        public static string SavedPath { get { return Path.Combine(DataLocation.localApplicationData, "MoveItExports"); } }

        public static Settings Load()
        {
            try { return Settings.Load(FilePath); }
            catch (Exception e) { Log("The settings could not be read. " + e.Message); return new Settings(); }
        }

        public static void Save(Settings s)
        {
            try { s.Save(FilePath); }
            catch (Exception e) { Log("The settings could not be saved. " + e.Message); }
        }

        private static void Edit(Action<Settings> change)
        {
            Settings s = Controller.Current != null ? Controller.Current.Settings : Load();
            change(s);
            Save(s);
            if (Controller.Current != null) Controller.Current.Refresh();
        }

        public static void Log(string message) { Debug.Log("[CS1_Select] " + message); }
        public static void Fail(string what, Exception e) { Debug.LogError("[CS1_Select] " + what + " " + e); }
    }

    public class Loading : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);
            Controller.Stop();
            if (mode == LoadMode.NewGame || mode == LoadMode.LoadGame || mode == LoadMode.NewGameFromScenario || mode == LoadMode.LoadScenario) Controller.Begin();
        }

        public override void OnLevelUnloading() { Controller.Stop(); Colors.Close(); base.OnLevelUnloading(); }
        public override void OnReleased() { Controller.Stop(); base.OnReleased(); }
    }

    /// <summary>The colors are kept in the city's own file.</summary>
    public class CityData : SerializableDataExtensionBase
    {
        public override void OnCreated(ISerializableData data) { base.OnCreated(data); Colors.Connect(data); }
        public override void OnLoadData() { Colors.Load(); }
        public override void OnSaveData() { Colors.Save(); }

        /// <summary>The mod can be turned off while a city is open. Then this is the last chance to keep what was made.</summary>
        public override void OnReleased() { Colors.Save(); Colors.Connect(null); base.OnReleased(); }
    }
}
