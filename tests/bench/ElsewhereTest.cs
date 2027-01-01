using System;
using System.Collections;
using System.Collections.Generic;
using ColossalFramework.Math;
using CS1Select;
using HarmonyLib;
using UnityEngine;
using Input = CS1Select.Input;
using Things = CS1Select.Things;

namespace Bench
{
    /// <summary>
    /// Another mod keeps the props in a list of its own, as Extended Managers Library does. Then the game has none. The mod has to leave props alone,
    /// and do everything else as before.
    /// </summary>
    public class ElsewhereTest : CopyTest
    {
        private const string Theirs = "bench.elsewhere";
        /// <summary>What the other mod does in place of the game. Here it does nothing.</summary>
        private static readonly string[] Taken = { "UpdateProps", "OverlapQuad", "SampleSmoothHeight", "TerrainUpdated", "AfterTerrainUpdate" };
        private readonly SelectTest.CityFile _file = new SelectTest.CityFile();
        private readonly CityData _data = new CityData();
        private Array16<PropInstance> _props;
        private ushort[] _grid;

        public static bool Skip() { return false; }
        /// <summary>It has a prop in front of everything else, with a number that means something only to that mod.</summary>
        public static bool Hit(Segment3 ray, ref Vector3 hit, ref ushort propIndex, ref bool __result) { hit = ray.a; propIndex = 5; __result = true; return false; }

        private void TakeAway()
        {
            PropManager game = PropManager.instance;
            _props = game.m_props;
            _grid = game.m_propGrid;
            game.m_props = null;
            game.m_propGrid = null;
            Harmony h = new Harmony(Theirs);
            foreach (string name in Taken) h.Patch(typeof(PropManager).GetMethod(name), new HarmonyMethod(typeof(ElsewhereTest).GetMethod("Skip")), null, null, null);
            h.Patch(typeof(PropManager).GetMethod("RayCast"), new HarmonyMethod(typeof(ElsewhereTest).GetMethod("Hit")), null, null, null);
        }

        private void GiveBack()
        {
            new Harmony(Theirs).UnpatchAll(Theirs);
            PropManager.instance.m_props = _props;
            PropManager.instance.m_propGrid = _grid;
        }

        protected override IEnumerator Play()
        {
            Build();
            More();
            _data.OnCreated(_file);
            _data.OnLoadData();
            yield return StartMod();
            City.Look(new Vector3(110f, City.Ground, 0f), 520f, 50f, 0f);
            // A painted prop and two files, from before the other mod.
            Colors.Store[_all[2].Prop] = 0x123456;
            Mod.Use(Mode.Move);
            Mod.Selection.Set(new InstanceID[] { _all[2], _plain, _straight });
            Mod.Save("With a prop"); yield return Done();
            Mod.Selection.Set(new InstanceID[] { _all[2], _all[3] });
            Mod.Save("Only props"); yield return Done();
            _data.OnSaveData();
            byte[] colors = _file.All[SavedColors.Key];
            Vector3 prop = Over(_all[2]);
            City_ before = All_();
            yield return StopMod();

            TakeAway();
            _data.OnLoadData();
            yield return Open(ICities.LoadMode.LoadGame);
            Check(Mod != null && !Colors.On && Colors.Problem == Text.PropsElsewhere, "the mod starts, and leaves the colors alone: " + Colors.Problem);
            yield return Window_();
            yield return Pointing(prop);
            yield return Changing();
            yield return Files();
            yield return FromMoveIt();
            _data.OnSaveData();
            Check(_file.All[SavedColors.Key] == colors, "the saved colors are left as they are");
            yield return StopMod();

            GiveBack();
            _data.OnLoadData();
            yield return StartMod();
            Check(Colors.Store.Count == 1 && Colors.Store[_all[2].Prop] == 0x123456, "without the other mod the prop has its color again");
            Same(before, "and the city is as it was");
            Mod.Use(Mode.Move);
            Check(Button("Props").isEnabled && Button("Decals").isEnabled, "and props can be chosen again");
            yield return Take(_all[2]);
            Check(Only(_all[2]), "and selected: " + Chosen);
            yield return StopMod();
        }

        private IEnumerator Window_()
        {
            Mod.ToggleWindow(); yield return Frames(2);
            Check(Help == Text.PropsElsewhere, "the window tells why: " + Help);
            Check(!Button(Text.Paint).isEnabled && !Button(Text.Tint).isEnabled && Button(Text.Pick).isEnabled, "nothing can be painted");
            yield return PointAway();
            yield return Shoot("1 elsewhere");
            yield return Shortcut(KeyCode.M);
            Check(Mod.Mode == Mode.Move && Help == Text.MoveHelp, "M takes the tool, and the window tells how to use it: " + Help);
            Check(!Button("Props").isEnabled && !Button("Decals").isEnabled && Button("Surfaces").isEnabled && Button("Trees").isEnabled, "only props and decals are turned off");
            Kind wanted = Now.Filter.Wanted;
            yield return Click(Button("Props"));
            Check(Help == Text.PropsElsewhere && Now.Filter.Wanted == wanted, "the button tells why, and does nothing: " + Help);
            yield return Shoot("2 the button for props");
        }

        private IEnumerator Pointing(Vector3 prop)
        {
            string wrong = "";
            foreach (InstanceID id in new InstanceID[] { _all[7], _plain, _whole, _straight, _bent, Node(City.NodeAt(_road, City.Land(-160f, 0f))) })
            {
                yield return Take(id);
                if (!Only(id)) wrong += " | " + id.Type + " " + id.Index + " gave " + Chosen;
            }
            Check(wrong == "", "a click selects every other kind of thing" + wrong);
            InstanceID[] chosen = Mod.Selection.All;
            yield return Point(prop);
            yield return Press(true); yield return Press(false);
            Check(Only(chosen), "a click where a prop stands does nothing: " + Chosen);
            // Six props and four trees stand in it.
            yield return Drag(City.Land(-70f, -30f), City.Land(170f, -75f));
            yield return Press(false); yield return Frames(3);
            Check(Only(_all.GetRange(6, 4).ToArray()), "a rectangle selects the trees in it: " + Chosen);

            Mod.Use(Mode.Pick);
            yield return Click(prop);
            Check(Mod.Mode == Mode.Pick && City.Tools.CurrentTool is SelectTool, "a prop is not picked");
            yield return Click(Over(_straight));
            NetTool roads = City.Tools.CurrentTool as NetTool;
            Check(roads != null && roads.m_prefab == _road, "and a road is");
            Mod.Use(Mode.Move); yield return Frames(2);
        }

        private IEnumerator Changing()
        {
            InstanceID[] some = { _plain, _all[7], _straight };
            City_ start = All_();
            Mod.Select(some);
            yield return Drag(Over(_plain), Over(_plain) + new Vector3(20f, 0f, 30f));
            yield return Press(false);
            yield return Rest();
            Check(Differ(start.Places, Look(), 0.5f, false) != "", "things can be moved");
            Mod.Undo(); yield return Done();
            Same(start, "and taken back");
            Mod.Copy(); yield return Done();
            yield return Point(City.Land(-40f, -110f));
            yield return Press(true); yield return Press(false); yield return Done();
            Check(Copies(start, true).Count >= 3 && Mod.Message == null, "they are copied: " + Copies(start, true).Count + ", " + Mod.Message);
            Mod.Undo(); yield return Done();
            Same(start, "the copy is taken back");
            Mod.Selection.Set(some);
            Mod.Delete(); yield return Done();
            Check(!Things.There(_plain) && !Things.There(_straight), "they are deleted");
            Mod.Undo(); yield return Done();
            Same(start, "and brought back");
        }

        private IEnumerator Files()
        {
            City_ start = All_();
            Mod.Load("With a prop", false); yield return Done();
            Check(Mod.Carrying, "a file with a prop in it can still be used: " + Mod.Message);
            yield return Point(City.Land(-40f, -110f));
            yield return Press(true); yield return Press(false); yield return Done();
            Check(Mod.Selection.Count >= 2 && !Array.Exists(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Prop; }), "the rest of it is made: " + Chosen);
            Mod.Undo(); yield return Done();
            Same(start, "and taken back");
            Mod.Load("Only props", false); yield return Done();
            Check(!Mod.Carrying && Help == Text.Empty, "a file with nothing but props gives nothing: " + Help);
        }

        /// <summary>The real Move It can have the other mod's props in the hand. Their numbers mean nothing to the game.</summary>
        private IEnumerator FromMoveIt()
        {
            MoveItLink.Selected = delegate { return new List<uint> { 5, 6 }; };
            MoveItLink.InUse = delegate { return true; };
            Mod.Use(Mode.None); yield return Frames(3);
            Check(Help == Text.PropsElsewhere, "props in Move It's hand are left alone too: " + Help);
            MoveItLink.Selected = null;
            yield return Frames(2);
        }
    }
}
