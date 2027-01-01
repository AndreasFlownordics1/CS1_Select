# What other mods use in Move It, and how ours can take its place

24 December 2026, Move It 2.10.10.1965. Read from the files of the mods on this computer (`tests/names`), not from their names or pages. "Tried" means run in the Mono of the Unity 5.6.7 editor with the game's own libraries and the real files of the mods. Nothing here has been tried in the running game.

**The answer: yes, the other mods can stay as they are.** All they need from Move It is seven types in a small file. The one exception is the old Procedural Objects, which is being replaced anyway.

## Who uses what

Thirteen mods name Move It. They fall in four groups.

| Mod | How | What it needs |
|---|---|---|
| TM:PE, Intersection Marking Tool, Node Controller Renewal, Building Spawn Points, Advanced Building Level Control, Lane Controller | `MoveItIntegration.dll` only | To be asked when something is copied. Nothing in `MoveIt.dll` |
| Prop Control, Tree Control | `MoveItIntegration.dll`, and built against `MoveIt.dll` 2.10.8 | The names below |
| Find It! 2, ACME | By name, while running | The names below |
| Prop Painter, Picker | Replaced by CS1_Select | Nothing |
| Procedural Objects (the old one) | By name, deep into Move It | See "The exception" |

### The names in `MoveIt.dll`

| Name | Who | What for |
|---|---|---|
| A file called `MoveIt` in the list of an enabled mod | Find It, Prop Control, Tree Control | To see that Move It is there |
| `MoveItTool`, a `ToolBase` on the game object of the `ToolController` | Find It, ACME, Prop Control, Tree Control | To see that it is in use, and to turn it on. ACME compares the full name of the type |
| `MoveItTool.PasteFromExternal(PrefabInfo)`, public, static, returns bool | Find It | Ctrl+click on an item places it with Move It. Networks give false |
| `MoveItTool.SetToolState`, only one method with that name | Prop Control, Tree Control | They patch it with Harmony, and set the size back to normal when it runs. It has to be called on every change of state |
| `MoveItTool.ToolState`, static, 0 is the resting state | Prop Control, Tree Control | Size of a selection is only changed at rest |
| `MoveItTool.treeSnapping`, static bool | Prop Control, Tree Control | They set it to true. Then trees and props keep their height |
| `MoveItTool.m_lastInstance`, an `Instance`, not static | Prop Control, Tree Control | Whether the last thing was a prop or a tree |
| `Action.selection`, a static field of type `HashSet<Instance>` | Prop Control, Tree Control | They go through it when the size is changed |
| `Action.GetTotalBounds(bool, bool)` and `Action.GetAngle()`, public, static | ACME | The key that moves the camera to the selection |
| `Instance.id`, `MoveableProp`, `MoveableTree` | Prop Control, Tree Control | What is in the selection |

### `MoveItIntegration.dll`

- `Copy(id)` is asked when something is copied or deleted, `Paste(id, record, map)` when the new one is there, `Mirror` in its place when it is mirrored, `Encode64` and `Decode64` for files.
- The map leads from old ids to new. TM:PE looks up lanes in it too, not only nodes and segments, so all three have to be there before the first `Paste`.
- Every mod brings its own copy of the file. All have version 1.0.0.0, but they are five different builds. The game keeps one, the last one it finds, so we do not decide which. **TM:PE's build has a `Mirror` without the two angles.** If that one is kept, calling the new one fails. Ours has to try, and call `Paste` when it is missing. Move It does not do that: it writes a line in the log, and the mirrored copy loses the settings of all the mods.
- Lane Controller has no copy of the file and lives on the others. Ours has to bring one, for the player who has no other.
- Mods are asked for once, the first time the tool is used. A mod turned on later is not seen before a restart. Ours can ask again when a city opens.

### The exception

Here it is mostly Move It that digs into the other mod, 1,400 lines of it. The old mod has code the other way as well, for `PO_Logic`, `PO_Object`, `PO_Manager` and `MoveItTool.PO`, but the start of it, `SetupMoveIt`, is not called anywhere in the mod or in Move It. Ours will have none of this. The old mod keeps working, but its objects cannot be moved with our tool. CS1_ProceduralObjects has an interface for other mods, the class `Api`. From version 0.9 this mod uses it, see `src/Select/Objects.cs`. Nothing had to be changed in the other mod.

## Two files

The same way as in CS1_ProceduralObjects, where the reasons are in `research/findings.md`.

- `CS1_Select.dll` has everything: the tool, selection, moving, copying, undo, window.
- A small `MoveIt.dll`, version 3.0.0.0, has the names above and refers to the big one, never the other way. It lies **inside** the big one and is loaded when the mod starts, unless the real Move It is on.

Tried with `tests/names/names.ps1`, with all ten mods that stay:

| | What the other mods find |
|---|---|
| Move It is gone, ours is there | Ours, all of them. Every method that touches Move It can be made ready to run |
| Move It is still subscribed, ours is an ordinary file in our folder | Move It, because the game takes the one that was loaded last |
| Move It is still subscribed, ours is loaded after the others | Ours, all of them |
| Ours without the selection, or without the state of the tool | Prop Control and Tree Control fail, as they should. So the test does see it when a name is missing |

- Move It can therefore stay subscribed, turned off, while ours is tried. Turning it on again brings it back after a restart of the game: Prop Control and Tree Control hold on to the first one they find.
- `PluginInfo.AddAssembly` puts the small file in the list of our mod. It is public in the game's code. Read, not tried.

## What the player uses

Not known. There are no exported selections, no saved settings, and the log has no actions, since it only covers the last start. So all of the everyday functions count until the player says otherwise.

## What Move It is made of

21,400 lines after decompiling, comments left out.

| Part | Lines, about | Ours |
|---|---|---|
| The tool: mouse, keys, finding what is under the mouse, snapping, drawing | 3,800 | Written again, in parts that can be tested alone |
| Buildings, nodes, segments, props, trees | 4,000 | The rules are taken over with care. Here lie the years of fixes |
| Actions: move, copy, delete, align, mirror, slope, line, undo | 2,700 | The same rules, one common shape |
| Merging nodes, pillars, stepping through things on top of each other | 500 | Taken over |
| Procedural Objects | 1,400 | Written again in 0.9 with the interface of CS1_ProceduralObjects |
| Windows, lists, colors, options, keys, language, log | 9,000 | Our own window. Most of it falls away |

Move It is MIT, by Quboid and SamsamTS. What is taken over is marked in the code, and the license goes along.

## What can be better

Read in the code, not measured, unless it says so.

- **Some actions change the selection in the simulation while it is read for drawing, without a lock.** Drawing can then stop with an error for one frame. Ours gives the drawing a finished list.
- **Every step of a drag works out the area of the whole selection twice**, before and after, and with the usual settings the game updates terrain, zones, props, trees, power and water in both at once, and again when the mouse rests. The heavy part can wait until the mouse is let go.
- **A large selection draws a ring around every thing in every frame.** Ours can draw only what the camera sees.
- **Above 100 things the saving is turned off.** With "fast move" on, or Shift held, Move It shows a preview and puts the heavy updates off. From 100 things it does neither (`BaseTransformAction.Do` and `Virtual`), just where it is needed most. Ours does the opposite.
- **An error in one thing stops the whole move.** `SimulationStep` catches it and writes it in the log, the rest of the selection stays behind, and the player is not told. Ours skips that one thing and says so.
- **Undo holds the last 50 steps**, and nothing shows what the next undo will do. Ours holds 100 and shows them.

## Where it stands

Version 0.8 has 1, 2, 3 and 4 below. The finished small file has been tried with the ten mods in the same way as the stand-in, with the same result. Find It gets a no from `PasteFromExternal`, and then uses the game's own tool. That stays so until ours can place something that is not in the city yet.

### Files

`src/Select/Saved.cs` reads and writes Move It's format without Unity and without Move It's own types. What Move It does not have is in an element of its own, `cs1_select`, which Move It passes over: the height a node was built at, the squares for houses, the looks of nodes, and the roads inside a building.

`tests/bench/FileTest.cs` saves the same things with ours and with the real Move It: props, trees, houses, roads, bends, a road with zones, a station and a mixture. Ours reads both files, and Move It's own code reads ours. All give the same as a plain copy, in two places, turned, with and without following the land. The stand-in for another mod gets its settings back from both files, and Move It gets the colors of the props from ours. Damaged files and files with missing assets are refused or put in without what is missing, and the player is told.

What is done in another way than in Move It:

- Only plain values are taken from a file. The numbers of the lanes are packed by .NET, and such a package can hold anything, so only a list of numbers is let through. The other mods still unpack their own parts, and that is not in our hands.
- Without following the land, a file is lifted by the difference in land under the mouse all the time, and not only once when it is opened.
- A file is written beside the old one and changes places with it at the end.
- Move It's files do not tell which roads a building had inside. There the game's own are used.

5,000 props, in the test: saved in 75 ms and read in 180. Move It takes 135 and 245.

Trying this showed a mistake from version 0.3. The game ties the roads inside a new building to roads that lie in the same place, and undo then took the player's road away too. Now those roads are out of the game's reach while the building is made, and are joined afterwards in our own way, which can be taken back. The test puts stations on, across and at the end of a road, and the city is exactly as before after undo.

Not tried: files with settings from the real mods, looks from Network Skins, and a file that a player has made in a real city.

### Heights, slopes, lines, turning and mirroring

`tests/bench/ArrangeTest.cs` presses the buttons, and gives the same things to ours and to the real Move It: props, trees, houses, nodes and a mixture. They end in the same place, within 6 cm, for height, land, slope, line and turning. Mirrored copies are like Move It's too. 40 changes of all kinds, with moves in between, are taken back one by one, and the city is exactly as before after each of them.

What is done in another way than in Move It:

- A slope on one road follows the road. The test takes that away before it compares.
- In a line where things keep their distances, Move It counts the difference in height as a part of how far along they are, and it matters which end was selected first. In the test that moves a house up to 34 cm. Ours goes straight in to the line. The test adds Move It's way before it compares.
- Move It lays lifted trees on the land again unless another mod lifts them. The heights of trees are left out of the comparison.
- Move It makes a mirrored station on top of the first one and moves it afterwards. That cuts the roads of the first one, and undo does not mend them. Ours is made where it belongs. So stations are not compared. The test checks that the roads in the copy lie as in the first one.
- A mod that only has the older `Mirror`, such as TM:PE, is asked through that one. Read in the code: Move It finds no method there, and the copy does not get those settings. Not tried with the real mods.

5,000 props in a line, in the test: about 40 ms, and 2,300 with Move It, which compares each with all the others.

### Snapping, joining and pillars

`tests/bench/JoinTest.cs` puts three kinds of copies on three nodes with ours and with the real Move It. They are joined in the same way. The rest is ours alone, because Move It does not have it:

- A node that is dragged onto another with Snap becomes one with it. 30 random moves and copies that end on other nodes are taken back one by one, and the city is exactly as before after each of them. This was tried with eight different sets of moves. When they are done again, the game draws new names for streets that meet.
- The roads are moved over from one node to the other, and are not built again. Move It does the same for copies, but its undo only deletes the copy.
- Two nodes that the player has put within 3 m of each other before are left as two. So are the two ends of one road. Dragging with the arrows never joins.
- A node of a station cannot leave it, so the other node does.
- Another node comes before everything else in what can catch. In Move It the lines around a single node come first.
- Pillars: the game chooses the kind by a height that is only written down when the road is built. It is now kept up to date. The test has a bridge with low and high pillars that chooses like the monorail. A pillar that comes to stand in a road or a house is taken away, unless it stood in one before.

1,200 nodes, in the test: finding what can catch them takes about 1 ms in each picture.

Not compared: how the places that catch lie next to Move It's own, one by one. The rules are the same, the order is not.

### Copying and deleting

`tests/bench/CopyTest.cs` makes the same copies with ours and with the real Move It: props, trees, houses, roads, bends, a road with zones, and a building with a road of its own, in three places, turned and up a hill, with and without following the land. They end in the same place, within 11 cm. The same things are gone after a deletion. Ours then brings back exactly the city from before, numbers included, also after 40 moves, copies, deletions and colors in a mixture. Move It does not: it gives new numbers, and in the test a house lost its level and its name.

A stand-in for another mod checks that it is asked in the thread that draws and answered in the simulation, and that all nodes, roads and lanes of a junction are in the map before the first answer. The test runs the simulation in a thread of its own for that. In the names test the finished mod finds all eight of the real ones that want to be asked, with Move It and without: TM:PE, Intersection Marking Tool, Node Controller Renewal, Building Spawn Points, Advanced Building Level Control, Lane Controller, Prop Control and Tree Control. What they answer, and whether the copy gets it, has not been tried. That takes a running city.

What is done in another way than in Move It:

- The mods are found by the name of the interface. So it does not matter whose copy of `MoveItIntegration.dll` the game has kept, and none has to be brought along, except for Lane Controller.
- Roads and nodes that stay at a junction are in the map too, so TM:PE can find the lanes on the other side.
- The parts of a building are made as they are, and not as the building has them when it is new.
- A road keeps the directions it leaves its ends with. Move It works them out from a point, and an S-bend has none.
- Pillars get the height of the road, which Move It leaves out.

6,000 things, in the test and not in the game: deleting them takes about as long as with Move It (45 to 50 ms), and so does bringing them back (80 to 90 ms).

### The hand

The first try in the game, 26 December 2026, showed three mistakes that the tests had missed, because they always selected first and moved afterwards:

- Pulling something that was not selected drew a rectangle, and the press was lost. Now it is picked up and moved at once, as in Move It without its marquee. A rectangle begins on open land, or anywhere with Shift.
- The rectangle could take a node and its road together. Pulled then, the road bent 22 degrees at one end in the test. Move It counts in the same way, so the comparison did not show it. Now a selected road with one end that moves keeps its shape.
- With Ctrl or Alt held before the press, nothing could be picked up. Ctrl now turns Snap around like Alt while pulling, because the player expects that. Move It has the slow hand on Ctrl. Here it is Ctrl and Alt together.

Two more were found in the code: a press while something was on its way in or out was thrown away, and a quick press could take what the mouse was at before, when the simulation was behind. What is under the mouse is now looked up at the moment of the press.

A sixth lay in bringing back old numbers. When the number already was in the place the game draws from, it was written twice in the game's list of free ones, and another was lost. Then two roads could get the same number. It is rare, and gone when the city is loaded again, because the game makes the list anew. `ArrangeTest.cs` now goes through the lists.

Version 0.8 adds three things:

- A road that is bent stays under the mouse. The game bends it around a point outside it, and the road goes 0.45 times as far as that point. Move It moves the point with the mouse. In the test a straight road lies within 15 cm of the mouse, and an uneven bend within a quarter of the pull.
- Alt+click on a road selects its nearest node, as in Move It.
- A drag of 100 things or more leaves a line in `CS1_Select_Speed.txt` beside the settings, with how long it took. It is for the measurement in a real city.

Version 0.8.1 bends a road from each end by itself. Move It uses the place where the lines from the two ends meet. When a road is almost straight that can be right at one end, and a small pull turns that end all the way around. In the test a road 3 degrees from straight got an end of 90 degrees from a pull of 3 m. A road whose two ends both move is turned as it is, so an S stays an S.

A pull is not lost any more when it is let go in the same picture as it is seen in, when the mouse has left the road as the press is seen, or when something is on its way in or out at the press. A road by itself does not wait for the simulation.

Version 0.8.2 tells a road from another one with the same number by its first lane. Before it used the number the road was built with, but TM:PE counts that up each time it has looked at a road. In the middle of a drag the road was then let go, and when a node was pulled its road stayed behind and got the shape of an S. Undo left it out too.

Version 0.9 takes the objects of CS1_ProceduralObjects along. They are asked for and moved by the thread that draws, because the other mod only answers there, while everything from the game is moved in the simulation. `tests/bench/ObjectsTest.cs` has the finished mod next to ours, once with the quick way it has for Move It and once without. Objects are selected, dragged, turned, copied, deleted, arranged and mirrored together with houses and props, and taken back, done again and taken back. Each time both are as before. It also turns the other mod off in the middle. 1,500 objects take 3 to 4 ms for each move.

Not taken over from Move It: moving with the middle button, and the preview with Shift.

### Moving

`tests/bench/MoveTest.cs` gives 102 moves to ours and to the real Move It, on the same small city: props, trees, houses, a building with parts, nodes, roads and bends, moved, turned and lifted, with and without following the land. All end in the same place, within 5 cm. Ours is put back exactly each time. Three things are different on purpose:

- Ours turns around the middle of the places, and Move It around the middle of the bounds with the sizes in them. The test gives both the same middle.
- Lifted props and trees keep their height without another mod. So does a part of a building without a height of its own, which Move It leaves on the ground.
- A building that has its usual height over the land is left to the game, also on a slope.

6,000 things (5,000 props and 1,000 houses), in the test and not in the game: remembering them takes 5 ms against 10 to 17, and one move 43 ms against 55. What the game then does with the land is left out for both. There the difference should be larger, because ours does it once the mouse rests, but that is not measured.

Not tried in the running game: `AddAssembly`, zones and land with the game's own work behind them, and a large city.

## Order

1. The small file, and the tool with selection: click, marquee, filters. Compared with Move It on the same city.
2. Move, turn, height, undo. Then delete and copy, with the other mods asked along the way.
3. Snapping, merging nodes, pillars.
4. Align, slope, line, mirror, files. Files from Move It can be read.
5. The large selection, measured against Move It.

1 to 4 are done. Only selecting and moving have been tried in the game so far.
