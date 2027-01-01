using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework;
using ColossalFramework.IO;
using ColossalFramework.Plugins;
using ColossalFramework.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bench
{
    /// <summary>
    /// The game without its city: its real code, its interface and some of its roads, buildings, cars and people, read from its files.
    /// There is no money and nothing to unlock.
    /// </summary>
    public class Stage
    {
        private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        /// <summary>Parts of the screen that have nothing to do with the toolbar, or need a city to run.</summary>
        private static readonly string[] Closed = { "PoliciesPanel", "EconomyPanel", "UnlockingPanel", "ChirperPanel", "RadioPanel", "ThumbnailBar", "InfoPanel" };
        private static readonly string[] Parts = { "Basic Road Elevated", "Basic Road Bridge", "Basic Road Slope", "Basic Road Tunnel", "Pedestrian Elevated", "Bus Line" };
        private static readonly string[] Roads = { "Basic Road", "Oneway Road", "Highway", "Pedestrian Pavement", "Water Pipe", "Power Line" };
        private static readonly string[] Houses = { "L1 2x2 Detached01", "L1 3x3 Detached02", "H1 2x2 Sweatshop03", "Fire House", "Elementary School" };
        private static readonly string[] Cars = { "Lorry", "Sedan", "Bus" };
        /// <summary>The game's own scripts that run. All of the interface code around them does too.</summary>
        private static readonly string[] Running = { "GameMainToolbar", "TutorialUITag", "TutorialAdvisorPanel", "AssetSearchBar", "PoliciesPanel", "EconomyPanel", "UnlockingPanel", "SnapSettingsPanel" };

        public readonly UIView View;
        public readonly Camera Camera;
        public readonly GameFiles Files;
        public readonly List<NetInfo> Nets;

        public readonly List<BuildingInfo> Buildings;
        public readonly List<VehicleInfo> Vehicles;
        public readonly List<CitizenInfo> People;
        public readonly List<TransportInfo> Lines;
        /// <summary>The camera of the city, asleep. It only remembers where the mod wants to look.</summary>
        public readonly CameraController Flying;
        public readonly List<string> Notes = new List<string>();
        private readonly GameObject _root, _shelf;
        private ToolController _tools;
        private readonly Dictionary<Type, ToolBase> _toolList = new Dictionary<Type, ToolBase>();

        public Stage(string game, Func<string, Font> fonts, Func<Camera, Camera> aim)
        {
            // Before anything else: the game saves next to this project, and never where the player's own cities and settings are.
            string here = Path.GetFullPath(".");
            DataLocation.companyName = Path.Combine(here, "Data");
            DataLocation.productName = "Game";
            DataLocation.isEditor = true;
            if (!DataLocation.localApplicationData.StartsWith(here, StringComparison.OrdinalIgnoreCase)) throw new Exception("The game would use " + DataLocation.localApplicationData);


            // Nothing in here wakes up, so the managers only answer what they are asked.
            GameObject shelf = _shelf = new GameObject("Shelf");
            shelf.SetActive(false);
            Single<GameSettings>(shelf);
            foreach (string file in new string[] { Settings.gameSettingsFile, Settings.userGameState, Settings.sharedSettings, Settings.devGameSettingsFile, "colossal" }) GameSettings.AddSettingsFile(new SettingsFile { fileName = file });
            UIMarkupTokenizer.settingsLocaleID = "KEYNAME";
            // The game sets it together with its language, and its fields for numbers need it.
            ColossalFramework.Globalization.LocaleManager.cultureInfo = new System.Globalization.CultureInfo("en-US");
            UIMarkupTokenizer.settingsFile = Settings.inputSettingsFile;
            UIMarkupTokenizer.settingsClass = typeof(DefaultSettings);
            UIMarkupTokenizer.settingsColor = new Color32(10, 33, 64, 255);
            Single<PluginManager>(shelf);
            Single<LoadingManager>(shelf);
            Single<SimulationManager>(shelf).m_metaData = new SimulationMetaData();
            Single<InfoManager>(shelf);
            Single<TerrainManager>(shelf).m_properties = shelf.AddComponent<TerrainProperties>();
            Set(Single<EconomyManager>(shelf), "m_EconomyWrapper", System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(EconomyWrapper)));
            _tools = shelf.AddComponent<ToolController>();
            foreach (Type t in typeof(ToolBase).Assembly.GetTypes()) if (typeof(ToolBase).IsAssignableFrom(t) && !t.IsAbstract) _toolList[t] = (ToolBase)shelf.AddComponent(t);
            Set(_tools, "m_tools", new List<ToolBase>(_toolList.Values).ToArray());
            Single<ToolManager>(shelf).m_properties = _tools;
            Flying = shelf.AddComponent<CameraController>();
            Hold();

            Files = new GameFiles(Path.Combine(game, "Cities_Data"), fonts, typeof(ToolBase).Assembly, typeof(UIView).Assembly);
            Files.Wants = delegate(Type t) { return t.Assembly == typeof(UIView).Assembly || typeof(OptionPanelBase).IsAssignableFrom(t) || Array.IndexOf(Running, t.Name) >= 0; };
            Files.Hollow = delegate(string name) { return Array.IndexOf(Closed, name) >= 0; };

            // The parts of a road are roads of their own, and it can only point to them when they are there.
            Nets = Prefabs<NetInfo>(shelf.transform, "m_lanes", delegate(NetInfo n) { n.InitializePrefab(); }, Parts);
            Nets.AddRange(Prefabs<NetInfo>(shelf.transform, "m_lanes", delegate(NetInfo n) { n.InitializePrefab(); }, Roads));
            Buildings = Prefabs<BuildingInfo>(shelf.transform, "m_autoRemove", delegate(BuildingInfo b)
            {
                b.m_cachedName = b.name;
                b.m_buildingAI = b.GetComponent<BuildingAI>();
                b.m_buildingAI.m_info = b;
                b.m_size = b.m_generatedInfo.m_size;
                b.m_pavementAreas = new Vector2[0];
                b.m_props = new BuildingInfo.Prop[0];
                b.m_subMeshes = new BuildingInfo.MeshInfo[0];
                b.m_subBuildings = new BuildingInfo.SubInfo[0];
                b.m_paths = new BuildingInfo.PathInfo[0];
            }, Houses);
            Vehicles = Prefabs<VehicleInfo>(shelf.transform, null, delegate(VehicleInfo v)
            {
                v.m_cachedName = v.name;
                v.m_vehicleAI = v.GetComponent<VehicleAI>();
                v.m_vehicleAI.m_info = v;
                v.m_trailers = new VehicleInfo.VehicleTrailer[0];
                v.m_effects = new VehicleInfo.Effect[0];
            }, Cars);
            People = Prefabs<CitizenInfo>(shelf.transform, null, delegate(CitizenInfo c)
            {
                c.m_cachedName = c.name;
                c.m_citizenAI = c.GetComponent<CitizenAI>();
                c.m_citizenAI.m_info = c;
            }, "Young Adult Male");
            Lines = Prefabs<TransportInfo>(shelf.transform, null, delegate(TransportInfo t) { t.InitializePrefab(); }, "Bus");

            _root = Files.Make("level9", typeof(UIView), shelf.transform);
            _root.SetActive(false);
            _root.transform.SetParent(null, false);
            foreach (string name in Closed) { UIComponent c = Named(name); if (c != null) c.isVisible = false; }
            Camera = _root.AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.orthographicSize = 1f;
            Camera.nearClipPlane = -10f;
            aim(Camera);
            View = _root.GetComponent<UIView>();
            Set(View, "m_UICamera", Camera);
            Set(View, "m_MeshRenderer", _root.GetComponent<MeshRenderer>());
            Set(View, "m_MeshFilter", _root.GetComponent<MeshFilter>());
            Set(_root.GetComponent<UIInput>(), "m_UICamera", Camera);
            Set(View, "m_PanelsLibrary", Windows(shelf.transform));
            _root.AddComponent<TestMouse>();
        }

        /// <summary>A map to build on. It has to be made before the interface wakes up.</summary>
        public City MakeCity(Shader lines) { return new City(this, _shelf, lines); }

        /// <summary>Puts tools that are awake in the place of the ones that are not.</summary>
        public void Use(ToolController tools)
        {
            _tools = tools;
            foreach (ToolBase t in tools.GetComponents<ToolBase>()) _toolList[t.GetType()] = t;
            ToolManager.instance.m_properties = tools;
            Hold();
        }

        /// <summary>The interface wakes up as when a city is loaded.</summary>
        public void Open() { _root.SetActive(true); }

        /// <summary>The game tells everybody that the city is there. Its toolbar stays empty, because filling it takes longer than a whole test.</summary>
        public void LevelLoaded()
        {
            Tell("m_simulationDataReady");
            Tell("m_levelLoaded", SimulationManager.UpdateMode.LoadGame);
            // The toolbar would do this when it is full.
            UIView.Show(true);
        }

        private static void Tell(string what, params object[] about)
        {
            Delegate d = (Delegate)typeof(LoadingManager).GetField(what, Hidden).GetValue(Singleton<LoadingManager>.instance);
            if (d == null) return;
            foreach (Delegate one in d.GetInvocationList()) if (!(one.Target is MainToolbar)) one.DynamicInvoke(about);
        }

        /// <summary>The game lets go of its tools whenever a part of the toolbar is destroyed, and finds them again in the city.</summary>
        public void Hold()
        {
            typeof(ToolsModifierControl).GetField("m_ToolController", Hidden).SetValue(null, _tools);
            typeof(ToolsModifierControl).GetField("m_Tools", Hidden).SetValue(null, _toolList);
            typeof(ToolsModifierControl).GetField("m_CameraController", Hidden).SetValue(null, Flying);
        }

        /// <summary>The windows the game opens by name. The toolbar needs one of them, and the mod asks the other to save the city.</summary>
        private UIDynamicPanels Windows(Transform shelf)
        {
            GameObject save = new GameObject("SavePanel");
            save.transform.SetParent(shelf, false);
            UIComponent saving = save.AddComponent<UIPanel>();
            save.AddComponent<SavePanel>();
            UIDynamicPanels all = ScriptableObject.CreateInstance<UIDynamicPanels>();
            all.m_DynamicPanels = new UIDynamicPanels.DynamicPanelInfo[] { Window("SnapSettingsPanel", Files.Make("sharedassets9.assets", typeof(SnapSettingsPanel), shelf).GetComponent<UIComponent>()), Window("SavePanel", saving) };
            return all;
        }

        private static UIDynamicPanels.DynamicPanelInfo Window(string name, UIComponent root)
        {
            UIDynamicPanels.DynamicPanelInfo info = new UIDynamicPanels.DynamicPanelInfo();
            Set(info, "m_Name", name);
            Set(info, "m_PanelRoot", root);
            return info;
        }

        private UIComponent Named(string name)
        {
            foreach (UIComponent c in _root.GetComponentsInChildren<UIComponent>(true)) if (c.gameObject.name == name) return c;
            Notes.Add(name + " was not found.");
            return null;
        }

        private List<T> Prefabs<T>(Transform shelf, string last, Action<T> start, params string[] wanted) where T : PrefabInfo
        {
            List<T> ready = new List<T>();
            FastList<PrefabCollection<T>.PrefabData> all = (FastList<PrefabCollection<T>.PrefabData>)typeof(PrefabCollection<T>).GetField("m_scenePrefabs", Hidden).GetValue(null);
            Dictionary<string, PrefabCollection<T>.PrefabData> names = (Dictionary<string, PrefabCollection<T>.PrefabData>)typeof(PrefabCollection<T>).GetField("m_prefabDict", Hidden).GetValue(null);
            List<T> found = wanted.Length == 0 ? ready : Files.Prefabs<T>(shelf, last, wanted);
            foreach (string name in wanted) if (!found.Exists(delegate(T p) { return p.name == name; })) throw new Exception(typeof(T).Name + " " + name + " is not in the game's files.");
            foreach (T p in found)
            {
                start(p);
                p.m_prefabInitialized = true;
                PrefabCollection<T>.PrefabData d = new PrefabCollection<T>.PrefabData { m_name = p.name, m_refcount = 1, m_prefab = p };
                p.m_prefabDataIndex = all.m_size;
                all.Add(d);
                names[p.name] = d;
                ready.Add(p);
            }
            return ready;
        }

        public static T Single<T>(GameObject shelf) where T : Component
        {
            T one = shelf.AddComponent<T>();
            typeof(Singleton<T>).GetField("sInstance", Hidden).SetValue(null, one);
            return one;
        }

        public static void Set(object target, string field, object value)
        {
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(field, Hidden | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f == null) continue;
                f.SetValue(target, value);
                return;
            }
            throw new MissingFieldException(target.GetType().Name, field);
        }
    }
}
