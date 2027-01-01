using System;
using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>What the mod knows about buildings, networks, props and trees: where they are, what kind they are, and how they are drawn.</summary>
    public static class Things
    {
        // The lists of assets that only paint the ground are from Move It (MIT, Quboid and SamsamTS). They look like props, buildings and
        // decals to the game.
        private static readonly string[] GroundMeshes = { "ploppablegravel", "ploppablecliffgrass", "ploppableasphalt-prop" };
        private const string GroundDecal = "ploppableasphalt-decal", GroundPack = "999653286.Ploppable";
        private static readonly string[] GroundBuildings = { "1136492728.R69 Docks", GroundPack,
            "418194210.", "416836974.", "416837329.", "416837674.", "416916315.", "416924392.", "418187161.", "416103351.", "423541340.", "416107948.",
            "416109689.", "416916560.", "416924629.", "416106438.", "416108293.", "416110102.", "416917279.", "416924830.", "418188094.",
            "416107568.", "422323255.", "416109334.", "416111243.", "416917700.", "416925008.", "418188427.", "418188861.", "418415108.", "418187791.",
            "418188652.", "418414886.", "1471531686.", "1762784478.", "3170169000.", "3170170659.", "3170171205.", "3170171747.", "3170191244.", "3170169096.",
            "3170170739.", "3170171296.", "3170171842.", "3170189957.", "3170243270.", "3170169232.", "3170169993.", "3170170813.", "3170171408.", "3170171956.",
            "3170169383.", "3170170282.", "3170170983.", "3170171577.", "3170172108.", "3170170496.", "3170171150.", "3170171683.", "3170170182.", "3170170908.",
            "3170171502." };

        /// <summary>Asked for by the drawing and by the simulation, so it is locked.</summary>
        private static readonly Dictionary<PrefabInfo, Kind> Kinds = new Dictionary<PrefabInfo, Kind>();

        public static void Forget() { lock (Kinds) Kinds.Clear(); }

        /// <summary>False when another mod keeps the props in a list of its own. Then the game has none, and this mod leaves them alone.</summary>
        public static bool HasProps { get { return PropManager.instance.m_props != null; } }

        /// <summary>What it is, as it stands there, or null when it is not in the city.</summary>
        public static PrefabInfo What(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Building: { Building[] all = BuildingManager.instance.m_buildings.m_buffer; return (all[id.Building].m_flags & (Building.Flags.Created | Building.Flags.Deleted)) == Building.Flags.Created ? all[id.Building].Info : null; }
                case InstanceType.NetNode: { NetNode[] all = NetManager.instance.m_nodes.m_buffer; return (all[id.NetNode].m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted)) == NetNode.Flags.Created ? all[id.NetNode].Info : null; }
                case InstanceType.NetSegment: { NetSegment[] all = NetManager.instance.m_segments.m_buffer; return (all[id.NetSegment].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) == NetSegment.Flags.Created ? all[id.NetSegment].Info : null; }
                case InstanceType.Prop: { PropInstance[] all = PropManager.instance.m_props.m_buffer; return (all[id.Prop].m_flags & 3) == 1 ? all[id.Prop].Info : null; }
                case InstanceType.Tree: { TreeInstance[] all = TreeManager.instance.m_trees.m_buffer; return (all[id.Tree].m_flags & 3) == 1 ? all[id.Tree].Info : null; }
                default: return null;
            }
        }

        public static bool There(InstanceID id) { return Objects.Is(id) ? Objects.There(id) : (object)What(id) != null; }

        /// <summary>
        /// Something that tells one from another with the same number. Props and trees have none. For a road it is the number of its first lane. The
        /// number it was built with cannot be used: TM:PE counts it up in the middle of a drag, and the road was let go as if it was another one.
        /// </summary>
        public static uint Built(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Building: return BuildingManager.instance.m_buildings.m_buffer[id.Building].m_buildIndex;
                case InstanceType.NetNode: return NetManager.instance.m_nodes.m_buffer[id.NetNode].m_buildIndex;
                case InstanceType.NetSegment:
                    NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
                    return s.m_lanes != 0 ? s.m_lanes : s.m_buildIndex;
                default: return 0;
            }
        }

        public static Vector3 At(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Building: return BuildingManager.instance.m_buildings.m_buffer[id.Building].m_position;
                case InstanceType.NetNode: return NetManager.instance.m_nodes.m_buffer[id.NetNode].m_position;
                case InstanceType.NetSegment: return Bend(id.NetSegment);
                case InstanceType.Prop: return PropManager.instance.m_props.m_buffer[id.Prop].Position;
                case InstanceType.Tree: return TreeManager.instance.m_trees.m_buffer[id.Tree].Position;
                case InstanceType.NetLane: return Objects.At(id);
                default: return Vector3.zero;
            }
        }

        public static float Angle(InstanceID id)
        {
            if (Objects.Is(id)) return Objects.Angle(id);
            return id.Type == InstanceType.Building ? BuildingManager.instance.m_buildings.m_buffer[id.Building].m_angle : id.Type == InstanceType.Prop ? PropManager.instance.m_props.m_buffer[id.Prop].Angle : 0f;
        }

        /// <summary>The point a road bends around: where the lines out from its two ends meet, or close to it when they do not meet halfway.</summary>
        public static Vector3 Bend(ushort segment)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[segment];
            Vector3 a = NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position, b = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position, from = s.m_startDirection, to = s.m_endDirection;
            return Grab.Middle(a, from, b, to);
        }

        /// <summary>The middle of the road itself, for drawing and for rectangles.</summary>
        public static Vector3 Middle(InstanceID id)
        {
            if (id.Type != InstanceType.NetSegment) return At(id);
            return NetManager.instance.m_segments.m_buffer[id.NetSegment].m_bounds.center;
        }

        /// <summary>How far it reaches from its middle.</summary>
        public static float Reach(InstanceID id, PrefabInfo what)
        {
            if (Objects.Is(id)) return Objects.Wide(id) * 0.5f;
            BuildingInfo b = what as BuildingInfo;
            if ((object)b != null) return Mathf.Max(b.m_cellWidth, b.m_cellLength) * 4f * 1.42f;
            NetInfo n = what as NetInfo;
            if ((object)n != null) return id.Type == InstanceType.NetSegment ? NetManager.instance.m_segments.m_buffer[id.NetSegment].m_bounds.extents.magnitude + n.m_halfWidth : Mathf.Max(3f, n.m_halfWidth);
            PropInfo p = what as PropInfo;
            if ((object)p != null) return Mathf.Max(p.m_generatedInfo.m_size.x, p.m_generatedInfo.m_size.z) * p.m_maxScale * 0.5f;
            TreeInfo t = what as TreeInfo;
            return (object)t != null ? Mathf.Max(t.m_generatedInfo.m_size.x, t.m_generatedInfo.m_size.z) * t.m_maxScale * 0.5f : 4f;
        }

        // Kinds

        public static Kind Of(InstanceID id, PrefabInfo what)
        {
            NetInfo net = what as NetInfo;
            Kind kind;
            lock (Kinds) if (!Kinds.TryGetValue(what, out kind)) Kinds.Add(what, kind = (object)net != null ? Network(net) : Other(what));
            return (object)net == null ? kind : kind | (id.Type == InstanceType.NetNode ? Kind.Nodes : Kind.Segments);
        }

        /// <summary>The same division as in Move It.</summary>
        private static Kind Network(NetInfo net)
        {
            NetAI ai = net.m_netAI;
            string group = net.m_class.name;
            if (ai is RoadBaseAI && group != "Pedestrian Path" && group != "Beautification Item") return Kind.Roads;
            if (ai is TrainTrackBaseAI || ai is MetroTrackBaseAI) return Kind.Tracks;
            if (ai is PedestrianPathAI || ai is PedestrianTunnelAI || ai is PedestrianBridgeAI || ai is PedestrianWayAI) return Kind.Paths;
            return ai is DecorationWallAI ? Kind.Fences : ai is PowerLineAI ? Kind.Power : Kind.Others;
        }

        private static Kind Other(PrefabInfo what)
        {
            if (what is TreeInfo) return Kind.Trees;
            if (what is BuildingInfo) return Array.Exists(GroundBuildings, delegate(string s) { return what.name.StartsWith(s, StringComparison.Ordinal); }) ? Kind.Surfaces : Kind.Buildings;
            PropInfo prop = (PropInfo)what;
            string mesh = prop.m_mesh == null ? "" : prop.m_mesh.name;
            if (Array.IndexOf(GroundMeshes, mesh) >= 0 || (prop.m_isDecal ? mesh == GroundDecal : what.name.StartsWith(GroundPack, StringComparison.Ordinal))) return Kind.Surfaces;
            return prop.m_isDecal ? Kind.Decals : Kind.Props;
        }

        /// <summary>The building a part of it belongs to, or the building itself.</summary>
        public static ushort Whole(ushort building)
        {
            ushort whole = Building.FindParentBuilding(building);
            return whole != 0 ? whole : building;
        }

        // Drawing

        /// <summary>The game makes no two of them the same size, and counts it out from their number each time.</summary>
        public static float Scale(uint number, float min, float max)
        {
            Randomizer dice = new Randomizer(number);
            return min + dice.Int32(10000u) * (max - min) * 0.0001f;
        }

        /// <summary>Draws a frame around something. It can have left the city since it was selected.</summary>
        public static void Draw(RenderManager.CameraInfo camera, InstanceID id, Color color)
        {
            if (!There(id)) return;
            switch (id.Type)
            {
                case InstanceType.NetLane: Objects.Draw(camera, id, color); break;
                case InstanceType.Building: BuildingTool.RenderOverlay(camera, ref BuildingManager.instance.m_buildings.m_buffer[id.Building], color, color); break;
                case InstanceType.NetSegment: NetTool.RenderOverlay(camera, ref NetManager.instance.m_segments.m_buffer[id.NetSegment], color, color); break;
                case InstanceType.NetNode:
                    NetNode n = NetManager.instance.m_nodes.m_buffer[id.NetNode];
                    RenderManager.instance.OverlayEffect.DrawCircle(camera, color, n.m_position, Mathf.Max(6f, n.Info.m_halfWidth * 2f), -1f, 1280f, false, true);
                    break;
                case InstanceType.Prop:
                    PropInstance p = PropManager.instance.m_props.m_buffer[id.Prop];
                    PropTool.RenderOverlay(camera, p.Info, p.Position, Scale(id.Prop, p.Info.m_minScale, p.Info.m_maxScale), p.Angle, color);
                    break;
                case InstanceType.Tree:
                    TreeInstance t = TreeManager.instance.m_trees.m_buffer[id.Tree];
                    TreeTool.RenderOverlay(camera, t.Info, t.Position, Scale(id.Tree, t.Info.m_minScale, t.Info.m_maxScale), color);
                    break;
            }
        }
    }

    /// <summary>What the player has selected. The drawing and other mods get a finished list, which is never changed afterwards.</summary>
    public class Selection
    {
        private static readonly InstanceID[] None = new InstanceID[0];
        private readonly HashSet<InstanceID> _all = new HashSet<InstanceID>();

        public InstanceID[] All { get; private set; }
        public Action Changed;

        public Selection() { All = None; }

        public int Count { get { return All.Length; } }
        public bool Has(InstanceID id) { return _all.Contains(id); }

        /// <returns>False when it was the same already.</returns>
        public bool Set(ICollection<InstanceID> ids)
        {
            if (_all.SetEquals(ids)) return false;
            _all.Clear();
            _all.UnionWith(ids);
            Tell();
            return true;
        }

        /// <summary>Forgets what is no longer in the city.</summary>
        public void Clean() { if (_all.RemoveWhere(delegate(InstanceID id) { return !Things.There(id); }) > 0) Tell(); }

        private void Tell()
        {
            InstanceID[] now = new InstanceID[_all.Count];
            _all.CopyTo(now);
            All = now;
            if (Changed != null) Changed();
        }
    }

    /// <summary>A change of what is selected.</summary>
    public class SelectStep : IStep
    {
        private readonly Selection _selection;
        private InstanceID[] _before, _after;

        public bool Done { get; private set; }
        public string What { get { return _after.Length == 0 ? Text.DidClear : string.Format(Text.DidSelect, Text.Count(_after.Length, Text.OneThing, Text.ManyThings)); } }

        public SelectStep(Selection selection, InstanceID[] before) { _selection = selection; _before = before; _after = selection.All; Done = true; }

        public void Do() { _selection.Set(_after); Done = true; }
        public void Undo() { _selection.Set(_before); Done = false; }

        public void Swap(Dictionary<uint, uint> now)
        {
            Converter<InstanceID, InstanceID> to = delegate(InstanceID id) { uint n; return now.TryGetValue(id.RawData, out n) ? new InstanceID { RawData = n } : id; };
            _before = Array.ConvertAll(_before, to);
            _after = Array.ConvertAll(_after, to);
        }
    }
}
