# CS1_Select

A mod for Cities: Skylines 1 that selects, moves, copies and paints what stands in a city. Drag a house to another street, copy a whole junction, pick any prop to build more of it, or give it a color of its own.

![Select](workshop/PreviewImage.png)

## What is here

This is the source code of version 0.9.5.

| Folder | What it holds |
| --- | --- |
| `src/Select` | The mod, in C# 3 |
| `src/MoveItLink` | The part that talks with Move It. It lies inside the mod, and is only loaded when Move It is on |
| `src/MoveIt` | A small file with the names that other mods look for in Move It. It also lies inside the mod, and is only loaded when Move It is off |
| `tests` | What checks the mod, run by `test.ps1`. `tests/bench` plays it in Unity and needs more than the game |
| `workshop` | The picture and the text about what is new for the Workshop page. `WORKSHOP.txt` has the text of the page |

[MOVEIT.md](MOVEIT.md) tells what other mods use in Move It, and how this one answers them.

Good places to start: `Controller.cs` ties the parts together, `MoveTool.cs` is the mouse and the keys, `Steps.cs` is undo, `Blueprint.cs` is what is copied, and `Text.cs` has the words the player reads.

## Build it

You need the game and the C# compiler from .NET Framework 3.5, and subscriptions to Harmony and Move It on the Workshop. Move It is only needed to build. The mod works without it.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

If the game is not in `C:\Program Files (x86)\Steam`, add `-Game` with the path to the folder `Cities_Skylines` and `-Workshop` with the path to `workshop\content\255710`. If you have Move It in another folder, add `-MoveIt` with the path to it.

To use your own build, close the game and copy `bin\CS1_Select\CS1_Select.dll` to `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\CS1_Select`. If you also have the mod from the Workshop, turn that copy off in Content Manager.

## How it was made

Most of the code was written with AI (Claude).

The ideas come from [Move It](https://github.com/Quboid/CS-MoveIt) by Quboid and SamsamTS, Prop Painter: Revisited by Quistar and Picker by Quboid. Parts that follow the rules of Move It are used under its MIT license. See [THIRD-PARTY.txt](THIRD-PARTY.txt).

If something here needs credit and does not have it, please open an issue.
