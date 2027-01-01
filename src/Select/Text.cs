namespace CS1Select
{
    /// <summary>Everything the player reads.</summary>
    public static class Text
    {
        public const string Name = "CS1_Select", Title = "Select";
        public const string Description = "Select, move, copy and delete things in the city, pick anything to build it again, and give props a color of their own.";

        public const string Move = "Move", MoveHelp = "Drag something to move it. The right button turns it. Drag on open land to select many.";
        public const string MoveMore = "Drag moves, the right button turns, Page Up and Down lift. Shift adds, Alt removes.";
        public const string Filters = "Can be selected", OnlyHelp = "Click to turn it on or off. Double-click to have only this one, and again to have all.";
        public const string Under = "Underground", UnderHelp = "Shows tunnels, metro and buried objects, and selects those. Hold {0} for a quick look.", UnderHelpNoKey = "Shows tunnels, metro and buried objects, and selects those.";
        public const string Everything = "All", EverythingHelp = "Everything can be selected again.";
        public static readonly string[] Kinds = { "Buildings", "Props", "Decals", "Trees", "Segments", "Nodes", "Surfaces", "Objects", "Roads", "Tracks", "Paths", "Fences", "Power", "Others" };
        public const string ObjectsHelp = "What is made with Procedural Objects. Click to turn it on or off, double-click for only this.";
        public const string Follow = "Follow land", FollowHelp = "Things keep their height over the land when they are moved. Off, they keep their own height.";
        public const string Snap = "Snap", SnapHelp = "Things catch hold of roads, lines and squares nearby. Ctrl or Alt does the opposite.";
        public const string Join = "Join nodes", JoinHelp = "Copied roads become one with the nodes they are put on. With Snap, dragged ones do too.";
        public const string Copy = "Copy", CopyHelp = "Ctrl+C. The copy hangs under the mouse. A click or Ctrl+V places it, and Ctrl+V brings it back.", NothingCopied = "Nothing has been copied yet. Select something and press Ctrl+C.";
        public const string Delete = "Delete", DeleteHelp = "Takes it out of the city, as the Delete key does. Undo brings it back, but not people and goods.";
        public const string Carrying = "Click to place it, with Shift several. The right button turns, and a right click stops.";
        public const string CannotCopy = "A node cannot be copied without a road.", NotDone = "{0} could not be made or removed. The log has the reason.";
        public const string Level = "Height", LevelHelp = "Gives them all the height of something you click afterwards.", AskHeight = "Click something that has the height they should get. A right click stops.", DidLevel = "Level {0}", NoLevel = "They have that height already.";
        public const string Ground = "Ground", GroundHelp = "Puts everything down, or up, on the land.", DidGround = "Ground {0}", NoGround = "Everything is on the land already.";
        public const string Slope = "Slope", SlopeHelp = "An even slope. One node comes between its neighbours. With Shift you click the two ends.", AskFirst = "Click where the slope begins. A right click stops.", AskSecond = "Click where the slope ends. A right click stops.", DidSlope = "Slope {0}", NoSlope = "There is nothing between two ends to lift or lower.";
        public const string Line = "Line", LineHelp = "In a straight line, with the same distance between them. With Shift they keep their distances.", DidLine = "Line up {0}", NoLine = "A line needs three things that are not in one already.";
        public const string Each = "Turn each", EachHelp = "Turns each of them the way of a house, prop or road you click afterwards.", AskAngle = "Click a house, a prop or a road that shows the way. A right click stops.", NoTurn = "There is nothing to turn.";
        public const string Together = "Turn all", TogetherHelp = "Turns all of them as one, the way of a house, prop or road you click afterwards.";
        public const string Chance = "Random", ChanceHelp = "Turns each house and prop by chance.";
        public const string Mirror = "Mirror", MirrorHelp = "Makes a mirrored copy on the other side of a road you click afterwards.", AskMirror = "Click the road to mirror in. Point at one to see it first. A right click stops.", DidMirror = "Mirror {0}";
        public const string Files = "Files", FilesHelp = "Selections in files, also the ones from Move It. The mouse wheel shows more of them.";
        public const string Save = "Save", SaveHelp = "Saves what is selected in a file, with colors and with what other mods know about it.", FileName = "Name of a new file", FileNameHelp = "The name of the file. Enter saves too.";
        public const string LoadHelp = "Click to get it under the mouse. With Shift it is put where it was saved.", RemoveHelp = "Deletes the file.", NoFiles = "Nothing has been saved yet";
        public const string BadName = "Write a name first. Signs such as / : * ? cannot be in it.", SureSave = "There is one with that name. Click Save again to replace it.", SureRemove = "Click again to delete {0} for good.";
        public const string DidSave = "{0} is saved.", DidSaveRest = "{0} is saved, but without what is made with Procedural Objects.", OnlyObjects = "What is made with Procedural Objects cannot be saved here.", DidRemove = "{0} is deleted.", CannotSave = "It could not be saved. The log has the reason.", CannotLoad = "It could not be read. The log has the reason.", CannotRemove = "It could not be deleted. The log has the reason.";
        public const string NothingLeft = "Nothing in it can be made here. Missing: {0}", Empty = "There is nothing in it that can be made here.", Missing = "{0} missing: {1}", OneAsset = "1 asset is", ManyAssets = "{0} assets are", DidLoad = "Load {0}";
        public const string Parts = "Parts", PartsHelp = "Selects what is inside a building or a group of objects by itself, and not the whole of it.";
        public const string History = "Last changes", HistoryHelp = "Click a line to go back to it. The dimmed ones are taken back, and can be done again.", NoHistory = "Nothing yet";
        public const string Redo = "Redo", RedoHelp = "Does again what was taken back. Ctrl+Y does it too.";
        public const string DidMove = "Move {0}", DidLift = "Lift {0}", DidTurn = "Turn {0}", DidSelect = "Select {0}", DidClear = "Select nothing", DidPaint = "Color {0}", DidCopy = "Copy {0}", DidDelete = "Delete {0}", DidJoin = "{0}, join {1}", OneNode = "1 node", ManyNodes = "{0} nodes";
        public const string OneThing = "1 thing", ManyThings = "{0} things", OneProp = "1 prop", ManyProps = "{0} props";
        public const string Failed = "{0} could not be moved. The rest were.", Gone = "Nothing is selected.";
        public static string Count(int n, string one, string many) { return n == 1 ? one : string.Format(many, n); }

        public const string Pick = "Pick", Tint = "Color", Paint = "Paint";
        public const string PickHelp = "Click a building, a road, a prop or a tree, and you can build it right away.";
        public const string TintHelp = "Click a prop, and it follows every color you choose. Shift adds more props.";
        public const string TintMore = "{0} selected. Choose a color, or click the next prop. Ctrl+C and Ctrl+V copy a color.";
        public const string CopyColor = "Copy color", CopyColorHelp = "Ctrl+C. Copies the color of the selected prop.", DidCopyColor = "{0} is copied. Click another prop and press Ctrl+V.";
        public const string PasteColor = "Paste", PasteColorHelp = "Ctrl+V. Gives the selected props the color you copied.", NoColorCopied = "No color has been copied yet. Click a prop and press Ctrl+C.";
        public const string PaintHelp = "Gives every prop you click the color in the window. Hold the mouse button to paint several.";
        public const string PaintedHelp = "Every color you choose now changes what you just painted. Click open land to let go of it.";
        public const string NoPart = "The color will not show. This asset has no part that takes one.";
        public const string Hue = "Hue", Much = "Saturation", Light = "Brightness";
        public const string Own = "Reset", OwnHelp = "Gives selected props the color they came with. With Paint it removes the color.";
        public const string Undo = "Undo", UndoHelp = "Takes the last change back. Ctrl+Z does it too while Move, Color or Paint is on.";
        public const string RecentHelp = "A color you have used before.";
        public const string CodeHelp = "The color as a code, such as B4552D. Write another one and press Enter.";
        public const string SliderHelp = "Changes the color. Props that are selected follow at once.";
        public const string CloseHelp = "Closes the window.";
        public const string Selected = "{0} selected. They get the color you choose.";
        public const string NoneSelected = "Turn on Color and click a prop to change its color.";
        public const string NotAProp = "Only props and decals can have a color.", CannotBuild = "This cannot be built by itself.";

        public const string OldIsOn = "Prop Painter does the colors. Turn it off, and this window takes over with the same ones.";
        public const string NoHarmony = "Colors are kept but not shown. Harmony is missing or off, or another mod is in the way.";
        public const string Restart = "Move It was turned on while the game was running. Start the game again before you use it.";
        public const string Damaged = "The saved colors could not be read. They stay in the city, and new ones are not saved.";
        public const string PropsElsewhere = "Another mod, such as Extended Managers Library, keeps the props, so they are left alone here.";

        public const string OpenTip = "Move, pick and paint ({0})", OpenTipNoKey = "Move, pick and paint";
        public const string OptionsKeys = "Shortcuts", OptionsWindow = "Open the window", OptionsPick = "Pick something to build", OptionsUnder = "Look underground while it is held", OptionsMove = "Select and move (Move It has M for itself while it is on)";
        public const string OptionsMore = "More", OptionsButton = "Show the button on the screen", OptionsKeep = "A painted prop that is picked keeps its color when more are placed";
    }
}
