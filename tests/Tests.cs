using System;
using System.Collections.Generic;
using System.IO;
using CS1Select;

/// <summary>Checks the parts that need no game. The first argument can be a list of colors that Prop Painter has saved in a real city.</summary>
static class Tests
{
    static int checks, failed;
    static void Check(bool ok, string what) { checks++; if (ok) return; failed++; Console.WriteLine("FAILED  " + what); }
    static void Same(object a, object b, string what) { Check(Equals(a, b), what + ": " + a + " instead of " + b); }
    static bool Throws(byte[] data) { try { SavedColors.Parse(data); return false; } catch (FormatException) { return true; } }

    static int Main(string[] args)
    {
        Shades(); Saving(); Old(); Undoing(); Choices(); Moving(); Arranging(); Boxes(); Land(); Kinds(); Files();
        if (args.Length > 0 && File.Exists(args[0])) RealCity(File.ReadAllBytes(args[0])); else Console.WriteLine("No list from a real city was given.");
        Console.WriteLine(failed == 0 ? checks + " checks passed" : failed + " of " + checks + " checks failed");
        return failed == 0 ? 0 : 1;
    }

    static void Shades()
    {
        Same(Shade.Read("#8a5C2e"), 0x8A5C2E, "a color with #"); Same(Shade.Read(" 85B "), 0x8855BB, "a short one"); Same(Shade.Read("000000"), 0, "black");
        foreach (string bad in new string[] { null, "", "12345", "GGGGGG", "-12345", "1234567", "+1F" }) Same(Shade.Read(bad), Shade.None, "not a color: " + bad);
        for (int c = 0; c <= 0xFFFFFF; c += 4099)
        {
            float h = 0.3f, s = 0.6f, v;
            Shade.ToHue(c, ref h, ref s, out v);
            if (Shade.FromHue(h, s, v) != c) { Check(false, "there and back: " + Shade.Write(c)); return; }
        }
        float hue = 0.3f, much = 0.6f, light;
        Shade.ToHue(0, ref hue, ref much, out light);
        Check(hue == 0.3f && much == 0.6f && light == 0f, "black keeps the hue of the sliders");
    }

    static void Saving()
    {
        Store s = new Store(65536);
        s[1] = 0; s[7] = 0x00FF00; s[65535] = 0xFFFFFF; s[0] = 5; s[70000] = 5;
        Same(s.Count, 3, "number 0 is no prop, and there is no room for 70000");
        SavedColors.Read back = SavedColors.Parse(SavedColors.Write(s, delegate(uint id) { return id * 3; }, 99));
        Same(back.Entries.Length, 3, "all come back"); Same(back.OldSum, 99u, "the sum");
        Check(back.Entries[0].Color == 0 && back.Entries[1].Color == 0x00FF00 && back.Entries[2].Id == 65535 && back.Entries[2].Asset == 196605, "black and pure green are kept");
        byte[] good = SavedColors.Write(s, delegate { return 1; }, 0);
        Same(SavedColors.Parse(SavedColors.Write(new Store(10), delegate { return 1; }, 0)).Entries.Length, 0, "an empty list");
        for (int cut = 0; cut < good.Length; cut++) { byte[] b = new byte[cut]; Array.Copy(good, b, cut); if (!Throws(b)) Check(false, "cut off after " + cut); }
        byte[] later = (byte[])good.Clone(); later[4] = 2; Check(Throws(later), "from a later version");
        Check(Throws(null) && Throws(new byte[40]), "something else");
        s[7] = Shade.None; Same(s.Count, 2, "taken away");
    }

    static Saved Back(string xml) { return Saved.Read(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml))); }
    static bool Bad(string xml) { try { Back(xml); return false; } catch (FormatException) { return true; } }

    [Flags] enum Some { None = 0, One = 1, Two = 2, Both = 3, Last = int.MinValue }

    static void Files()
    {
        Same(MarkNames.Write(typeof(Some), 3 | 8 | int.MinValue), "One Two Last", "marks as names, without the ones that have none");
        Same(MarkNames.Read(typeof(Some), " Both  Gone Last"), 3 | int.MinValue, "names as marks"); Same(MarkNames.Write(typeof(Some), 0), "None", "no marks");
        Saved s = new Saved { Middle = new Spot3(1.1f, 60f, -3f), Land = 59.5f };
        SavedThing road = new SavedThing { Sort = Sort.Segment, Id = 6u << 24 | 9, What = "Road <\u00e6> & 1", From = 3, To = 65535, Start = new Spot3(0.1f, 0f, 1f), Invert = true, Lanes = new uint[] { 7, 262143, 1 }, Look = "AAEC", Zones = "ZoneLeft" };
        SavedThing node = new SavedThing { Sort = Sort.Node, Id = 5u << 24 | 3, What = "Road", Marks = "Created End", Elevation = 12, Pillar = new SavedThing { Sort = Sort.Building, What = "Pillar" } };
        node.Roads.Add(road);
        node.Notes.Add(new SavedNote { Mod = "Rules", Version = "1.2", Data = "AbC=" });
        SavedThing house = new SavedThing { Sort = Sort.Building, What = "House", Length = 4, Angle = 1f / 3f, Own = new List<SavedThing>() };
        house.Inside.Add(node); house.Own.Add(road);
        s.Things.Add(house); s.Things.Add(new SavedThing { Sort = Sort.Prop, What = "Prop", Single = true, Fixed = true }); s.Things.Add(new SavedThing { Sort = Sort.Tree, What = "Tree" });
        string folder = Path.Combine(Path.GetTempPath(), "CS1_Select_" + Guid.NewGuid().ToString("N"));
        try
        {
            SavedFiles files = new SavedFiles(folder);
            Same(files.List().Count, 0, "no folder, no files");
            files.Save("First", s); files.Save("First", s);
            Same(Directory.GetFiles(folder).Length, 1, "nothing is left beside a file that is replaced");
            Saved b = files.Load("First");
            Check(b.Things.Count == 3 && b.Middle.X == 1.1f && b.Land == 59.5f, "all come back from the file");
            SavedThing h = b.Things[0], n = h.Inside[0], r = h.Own[0];
            Check(h.Length == 4 && h.Angle == 1f / 3f && h.What == "House", "the house");
            Check(n.Elevation == 12 && n.Pillar.What == "Pillar" && n.Marks == "Created End" && n.Notes[0].Data == "AbC=" && n.Notes[0].Version == "1.2", "the node");
            Check(r.What == road.What && r.Id == road.Id && r.To == 65535 && r.Invert && r.Zones == "ZoneLeft" && r.Look == "AAEC" && r.Start.X == 0.1f && r.Lanes.Length == 3 && r.Lanes[1] == 262143, "the road");
            Check(b.Things[1].Single && b.Things[1].Fixed && !b.Things[2].Single, "the small ones");
            // A file that cannot be written must not harm the one that is there.
            s.Things.Add(new SavedThing { What = "\u0001" });
            try { files.Save("First", s); Check(false, "a sign that no file can have"); } catch (ArgumentException) { }
            Check(files.Load("First").Things.Count == 3 && Directory.GetFiles(folder).Length == 1, "the old file is still there");
            Directory.CreateDirectory(Path.Combine(folder, "More")); File.Copy(Path.Combine(folder, "First.xml"), Path.Combine(folder, "More\\Second.xml")); File.SetLastWriteTime(Path.Combine(folder, "More\\Second.xml"), DateTime.Now.AddDays(-1));
            File.WriteAllText(Path.Combine(folder, "x.xmlx"), "");
            List<SavedFiles.One> all = files.List();
            Check(all.Count == 2 && all[0].Name == "First" && all[1].Name == "More\\Second" && files.Load(all[1].Name).Things.Count == 3, "the list, also from a folder inside it");
            files.Remove("First"); Check(!files.Has("First"), "a file is deleted");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        foreach (string no in new string[] { null, "", "  ", "...", "a/b", "a\\b", "..\\x", "a:b", "a*", "CON", "nul.old", new string('x', 61) }) Same(SavedFiles.Proper(no), null, "no name for a file: " + no);
        Same(SavedFiles.Proper(" Station v.2. "), "Station v.2", "a name for a file");

        Check(Bad("") && Bad("hello") && Bad("<Selection>") && Bad("<Other/>") && Bad("<!DOCTYPE a [<!ENTITY b \"c\">]><Selection/>"), "something else");
        const string open = "<Selection xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\"><version>2.9.8</version><terrainHeight>1</terrainHeight>", prop = "<state i:type=\"PropState\"><id>4</id><angle>@</angle><terrainHeight>70</terrainHeight></state></Selection>";
        Check(Bad(open + prop.Replace("@", "NaN")) && Bad(open + prop.Replace("@", "1e99")) && Bad(open + prop.Replace("@", "x")), "a number that is none");
        Same(Back(open + prop.Replace("@", "2")).Land, 70f, "an old file has the land with the first thing");
        Same(Back(open.Replace("2.9.8", "2.10.0") + prop.Replace("@", "2")).Land, 1f, "a new one has it for itself");
        Same(Back(open + "<state i:type=\"ProcState\"/></Selection>").Unknown, 1, "a thing from Procedural Objects is counted");
        string deep = open; for (int i = 0; i < 5000; i++) deep += "<a>";
        Check(Bad(deep), "too many inside each other");
        MemoryStream m = new MemoryStream();
        new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter().Serialize(m, new List<Version>(new Version[] { new Version(1, 0) }));
        Same(Saved.Unpack(Convert.ToBase64String(m.ToArray())), null, "only numbers are taken from the lanes"); Same(Saved.Unpack("???"), null, "lanes that cannot be read");
    }

    static byte[] Empty()
    {
        byte[] b = new byte[123 + 262144];
        b[120] = 1;
        for (int i = 123; i < b.Length; i += 4) b[i] = 1;
        return b;
    }

    static void Old()
    {
        byte[] b = Empty();
        Check(SavedColors.IsOld(b) && !SavedColors.IsOld(null) && !SavedColors.IsOld(new byte[262144]) && !SavedColors.IsOld(new byte[300000]), "knows the old list");
        Store s = new Store(65536);
        s[5] = 0x102030; s[65535] = 0xFF0000;
        byte[] w = SavedColors.WriteOld(b, s);
        Same(SavedColors.OldColor(w, 5), 0x102030, "written the old way"); Same(SavedColors.OldColor(w, 65535), 0xFF0101, "red is saved as the nearest one that Prop Painter keeps"); Same(SavedColors.OldColor(w, 6), Shade.None, "no color");
        Check(SavedColors.Sum(w) != SavedColors.Sum(b), "the sum tells them apart");
    }

    static void RealCity(byte[] b)
    {
        Check(SavedColors.IsOld(b), "the list from the city is known");
        Store s = new Store(65536);
        int n = 0;
        for (uint i = 0; i < 65536; i++) { int c = SavedColors.OldColor(b, i); if (c >= 0) { s[i] = c; n++; } }
        Check(n > 0, "it has colors");
        byte[] again = SavedColors.WriteOld(b, s);
        bool same = again.Length == b.Length;
        for (uint i = 0; same && i < 65536; i++) same = SavedColors.OldColor(b, i) == SavedColors.OldColor(again, i);
        for (int i = 0; same && i < b.Length - 262144; i++) same = b[i] == again[i];
        Check(same, "every color is the same after it is written the old way");
        SavedColors.Read r = SavedColors.Parse(SavedColors.Write(s, delegate { return 1; }, 1));
        foreach (SavedColors.Entry e in r.Entries) if (SavedColors.OldColor(b, e.Id) != e.Color) { Check(false, "prop " + e.Id); return; }
        Same(r.Entries.Length, n, "every color is the same after it is written our way");
        Console.WriteLine("The real city has " + n + " colors.");
    }

    static void Undoing()
    {
        Store s = new Store(100);
        Steps all = new Steps();
        s[1] = 0x111111;
        Step a = new Step(s, new List<uint>(new uint[] { 1, 2, 3 }));
        Check(!a.Changes, "nothing yet");
        a.Paint(0x222222); a.Paint(0x333333); all.Add(a);
        Check(a.Changes && s[1] == 0x333333 && s[3] == 0x333333, "painted");
        // Prop 2 is deleted, and a new one gets its number.
        s[2] = Shade.None; all.Forget(2); s[2] = 0x444444;
        all.Last.Undo();
        Check(s[1] == 0x111111 && s[3] == Shade.None && s[2] == 0x444444, "taken back, but not on the new prop");
        Check(all.Last == null, "nothing more to take back");
        a.Do(); Check(all.Last == a && s[2] == 0x444444, "done again");
        a.Replace(2, 50); a.Undo(); a.Do();
        Same(s[50], 0x333333, "the deleted one came back with another number");
        a.Replace(1, 60); a.Undo(); Same(s[1], 0x111111, "one that was never deleted keeps its number");
        // Prop 3 leaves the city, another one gets its number, and it comes back as 70.
        const uint away = 0xFF000001;
        Steps swaps = new Steps(); swaps.Add(a); a.Do();
        swaps.Swap(new Dictionary<uint, uint> { { Step.Prop | 3, away } }); s[3] = 0x555555;
        a.Undo(); Same(s[3], 0x555555, "one that is away is left alone, and so is its number");
        swaps.Swap(new Dictionary<uint, uint> { { away, Step.Prop | 70 } });
        a.Do(); Check(s[70] == 0x333333 && s[3] == 0x555555, "it is back with another number");
        for (int i = 0; i < Steps.Most + 10; i++) { Step x = new Step(s, new uint[] { 9 }); x.Paint(i); all.Add(x); }
        int undone = 0;
        while (all.Last != null) { all.Last.Undo(); undone++; }
        Same(undone, Steps.Most, "remembers only the last ones");
        Check(all.Next != null && !all.Next.Done, "all of them can be done again");
        Step late = new Step(s, new uint[] { 9 }); late.Paint(5); all.Add(late);
        Check(all.Next == null && all.Last == late, "something new, and the ones taken back are gone");
    }

    static void Choices()
    {
        string file = Path.GetTempFileName();
        Settings s = new Settings { WindowKey = "F7", ShowButton = false, Color = 0, HasPosition = true, WindowX = 12.5f, WindowY = -3 };
        for (int i = 0; i < 12; i++) s.Remember(i % 10);
        s.Save(file);
        Settings b = Settings.Load(file);
        Check(b.WindowKey == "F7" && !b.ShowButton && b.KeepColor && b.Color == 0 && b.HasPosition && b.WindowX == 12.5f && b.WindowY == -3 && !b.HasButtonPosition, "the choices come back");
        Same(b.Recent.Count, 8, "eight colors"); Same(b.Recent[0], 1, "the newest first");
        File.WriteAllLines(file, new string[] { "WindowKey=Q", "=", "Color=red", "Recent=x 112233 112233", "Window=NaN 1", "hello" });
        b = Settings.Load(file);
        Check(b.WindowKey == Settings.WindowKeys[0] && b.Color == new Settings().Color && b.Recent.Count == 1 && !b.HasPosition, "a damaged file does no harm");
        File.Delete(file);
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.01f; }

    static void Moving()
    {
        float x = 110, z = 50;
        new Motion(5, 0, -5, (float)Math.PI / 2f).Take(100, 50, ref x, ref z);
        Check(Near(x, 105) && Near(z, 55), "turned a quarter around the middle, then moved: " + x + " " + z);
        x = 123.456f; z = -7.8f; new Motion().Take(1, 2, ref x, ref z);
        Check(x == 123.456f && z == -7.8f, "no motion leaves the place exactly");
        Motion sum = new Motion(1, 2, 3, 0.5f).And(new Motion(-1, -2, -3, -0.5f));
        Check(sum.IsNone, "there and back is nothing");
        x = 1; z = 0; Motion.Follow(10, 0, 0, 25, ref x, ref z);
        Check(Near(x, 0) && Near(z, 1), "a direction turns with its line");
        x = 1; z = 0; Motion.Follow(10, 0, 0, 0, ref x, ref z);
        Check(x == 1 && z == 0, "a line without length turns nothing");
    }

    static Placed At(uint id, float x, float y, float z) { return new Placed { Id = id, X = x, Y = y, Z = z, Lifted = true }; }
    static bool Moved(Placed p, float x, float y, float z) { return Near(p.X + p.By.X, x) && Near(p.Y + p.By.Y, y) && Near(p.Z + p.By.Z, z); }

    /// <summary>Nodes with a road from each to the next.</summary>
    static List<Placed> Along(params float[] xyz)
    {
        List<Placed> all = new List<Placed>();
        for (int i = 0; i < xyz.Length; i += 3) { Placed p = At((uint)i + 1, xyz[i], xyz[i + 1], xyz[i + 2]); p.Roads = new List<Placed.Way>(); all.Add(p); }
        for (int i = 0; i < all.Count; i++) foreach (int j in new int[] { i - 1, i + 1 })
        {
            if (j < 0 || j >= all.Count) continue;
            float x = all[i].X - all[j].X, z = all[i].Z - all[j].Z;
            all[i].Roads.Add(new Placed.Way { To = all[j].Id, X = all[j].X, Y = all[j].Y, Z = all[j].Z, Long = (float)Math.Sqrt(x * x + z * z) });
        }
        return all;
    }

    static void Arranging()
    {
        Random r = new Random(3);
        Placed a, b;
        for (int round = 0; round < 300; round++)
        {
            List<Placed> many = new List<Placed>();
            int n = r.Next(2, 40);
            for (int i = 0; i < n; i++) many.Add(At((uint)i + 1, r.Next(-9, 9), 0, r.Next(round % 2 == 0 ? 1 : 9)));
            double most = 0;
            foreach (Placed p in many) foreach (Placed q in many) most = Math.Max(most, (p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z));
            bool any = Arrange.Farthest(many, out a, out b);
            if (any != most > 0 || (any && (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z) != most)) { Check(false, "the two farthest from each other, round " + round); return; }
        }
        Check(!Arrange.Farthest(new List<Placed>(), out a, out b) && !Arrange.Farthest(Along(1, 1, 1), out a, out b), "one has nothing far from it");
        List<Placed> big = new List<Placed>();
        for (int i = 0; i < 200000; i++) big.Add(At((uint)i + 1, (float)r.NextDouble() * 17000, 0, (float)r.NextDouble() * 17000));
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        Arrange.Line(big, true, true);
        Check(clock.ElapsedMilliseconds < 3000, "200,000 things in a line: " + clock.ElapsedMilliseconds + " ms");

        List<Placed> all = new List<Placed> { At(1, 100, 30, 0), At(2, 20, 5, 7), At(3, 0, 10, 0), At(4, 30, 5, -9) };
        Arrange.Line(all, true, false);
        Check(all[0].By.IsNone && all[2].By.IsNone && Moved(all[1], 33.333f, 16.667f, 0) && Moved(all[3], 66.667f, 23.333f, 0), "a line with the same distances");
        foreach (Placed p in all) p.By = new Motion();
        Arrange.Line(all, false, true);
        Check(Moved(all[1], 20, 5, 0) && Moved(all[3], 30, 5, 0), "a line that follows the land and keeps the distances");
        all = new List<Placed> { At(1, 0, 0, 0), At(2, 5, 0, 5) };
        Arrange.Line(all, true, false); Check(all[0].By.IsNone && all[1].By.IsNone, "two are always in a line");
        all = new List<Placed> { At(1, 5, 0, 5), At(2, 5, 9, 5), At(3, 5, 4, 5) };
        Arrange.Line(all, true, false); Arrange.Slope(all); Check(all[0].By.IsNone && all[1].By.IsNone && all[2].By.IsNone, "things on top of each other stay");

        all = new List<Placed> { At(1, 0, 10, 0), At(2, 25, 99, 40), At(3, 100, 30, 0) };
        Arrange.Slope(all); Check(Moved(all[1], 25, 15, 40) && all[0].By.IsNone && all[2].By.IsNone, "a slope");
        Arrange.Slope(all, 0, 0, 0, 50, 10, 0); Check(Moved(all[2], 100, 20, 0) && Moved(all[0], 0, 0, 0), "a slope that goes on past its two places");
        Arrange.Slope(all, 0, 900, 0, 1, 990, 0); Check(Moved(all[2], 100, 1000, 0), "no higher than the sky");
        // Out, across and back again. In a straight line the ends are close to each other.
        List<Placed> u = Along(0, 0, 0, 100, 50, 0, 100, 50, 20, 0, 22, 20);
        Arrange.Slope(u); Check(Moved(u[1], 100, 10, 0) && Moved(u[2], 100, 12, 20) && u[0].By.IsNone && u[3].By.IsNone, "a slope follows its road around the corners");
        u.Add(At(99, 50, 3, 3)); foreach (Placed p in u) p.By = new Motion();
        Arrange.Slope(u); Check(!u[4].By.IsNone, "with something else among them it is a straight line");
        u = Along(0, 10, 0, 30, 0, 0, 100, 20, 0); u.RemoveAt(2); u.RemoveAt(0);
        Arrange.Slope(u); Check(Moved(u[0], 30, 13, 0), "one node comes between its neighbours");

        all = new List<Placed> { At(1, 0, 10, 0), At(2, 5, 20, 5) }; all[0].Land = 60; all[1].Land = 60; all[1].Lifted = false;
        Arrange.Ground(all); Check(all[0].ToLand && Near(all[0].By.Y, 50) && !all[1].ToLand && all[1].By.IsNone, "to the land");
        Arrange.Level(all, 40); Check(Near(all[0].By.Y, 30) && Near(all[1].By.Y, 20), "the same height");

        float pi = (float)Math.PI;
        Check(Near(Arrange.Between(0.1f, 2 * pi - 0.1f, false), -0.2f) && Near(Arrange.Between(0.1f, pi + 0.2f, true), 0.1f) && Arrange.Between(1f, 1f + 0f, false) == 0f, "the shortest way");
        all = new List<Placed>(); foreach (float angle in new float[] { 1f, 2f, 2f + 2 * pi, 3f }) all.Add(new Placed { Id = 1, Angle = angle, Turns = true });
        Check(Near(Arrange.Whole(all, 2.5f, false).Value, 0.5f), "the angle most of them have");
        Check(Near(Arrange.Whole(Along(0, 0, 0, 10, 0, 0), pi / 4, false).Value, pi / 4) && !Arrange.Whole(Along(0, 0, 0), 1, false).HasValue, "a road has the way it goes");

        // A mirror and once more is where it was, and a house keeps its distance to the line.
        Mirror m = new Mirror(10, 20, 40, 60);
        float x = 3, z = -8; m.Take(ref x, ref z); bool far = !Near(x, 3); m.Take(ref x, ref z);
        Check(far && Near(x, 3) && Near(z, -8), "mirrored twice");
        x = 10; z = 20; m.Take(ref x, ref z); Check(Near(x, 10) && Near(z, 20), "the line stays");
        Mirror east = new Mirror(0, 0, 5, 0); x = 2; z = 3; east.Take(ref x, ref z); Check(Near(x, 2) && Near(z, -3), "mirrored in a line to the east");
        // The front of a house with no turn looks to the south, and in this mirror to the north.
        Check(Near(east.Turned(0), pi) && Near(new Mirror(0, 0, 0, 5).Turned(0), 0) && Near(m.Turned(m.Turned(1.2f)), 1.2f), "the front looks the way it does in the mirror");
    }

    static void Boxes()
    {
        // Every way the hand can go, and every way the camera can look.
        for (int turn = 0; turn < 360; turn += 15) for (int way = 0; way < 4; way++)
        {
            float a = turn * (float)Math.PI / 180f, tx = (way & 1) == 0 ? 80 : -80, tz = (way & 2) == 0 ? 60 : -60;
            Box b = new Box(10, 20, 10 + tx, 20 + tz, a);
            float minX, minZ, maxX, maxZ;
            b.Around(out minX, out minZ, out maxX, out maxZ);
            float x, z; b.Corner(2, out x, out z);
            if (b.Any && (!b.Has(10 + tx / 2, 20 + tz / 2) || b.Has(10 - tx, 20 - tz) || !Near(x, 10 + tx) || !Near(z, 20 + tz) || minX > 10.01f || maxX < 9.99f)) { Check(false, "a rectangle at " + turn + " way " + way); return; }
        }
        Check(!new Box(1, 1, 1, 1, 0).Has(1, 1), "a rectangle without size is empty");
        Check(true, "rectangles");
    }

    static void Land()
    {
        Random r = new Random(4);
        for (int round = 0; round < 200; round++)
        {
            Squares s = new Squares();
            HashSet<int> want = new HashSet<int>(), got = new HashSet<int>();
            for (int i = 0; i < 6; i++)
            {
                float x = r.Next(-9000, 9000), z = r.Next(-9000, 9000), w = r.Next(1, 900), d = r.Next(1, 900);
                s.Add(x, z, x + w, z + d);
                for (int j = Squares.At(z); j <= Squares.At(z + d); j++) for (int k = Squares.At(x); k <= Squares.At(x + w); k++) want.Add(j * Squares.Count + k);
            }
            foreach (Squares.Piece p in s.Take())
                for (int j = Squares.At(p.MinZ + 1); j <= Squares.At(p.MaxZ - 1); j++) for (int k = Squares.At(p.MinX + 1); k <= Squares.At(p.MaxX - 1); k++)
                    if (!got.Add(j * Squares.Count + k)) { Check(false, "two pieces overlap"); return; }
            if (!got.SetEquals(want) || s.Any) { Check(false, "the pieces do not cover the same land"); return; }
        }
        Check(true, "land");
        Squares far = new Squares(); far.Add(-8000, -8000, -7990, -7990); far.Add(8000, 8000, 8010, 8010);
        Same(far.Take().Count, 2, "two things far apart are two small pieces");
        far.Add(float.NaN, 0, 1, 1); Check(!far.Any, "no place is no land");
        far.Add(-99999, -99999, -9000, -9000); Check(far.Any, "outside the map does not fail");
    }

    static void Kinds()
    {
        Filter f = new Filter();
        Check(f.Lets(Kind.Props) && f.Lets(Kind.Segments | Kind.Roads), "everything at first");
        f.Turn(Kind.Roads); Check(!f.Lets(Kind.Segments | Kind.Roads) && f.Lets(Kind.Segments | Kind.Tracks) && f.Lets(Kind.Buildings), "no roads");
        f.Only(Kind.Trees); Check(f.Lets(Kind.Trees) && !f.Lets(Kind.Props) && !f.Has(Kind.Roads) && f.Has(Kind.Tracks), "only trees, and the networks as they were");
        f.Only(Kind.Trees); Check(f.Lets(Kind.Props) && f.Lets(Kind.Buildings), "once more is all again");
        Same(Filter.Read(Filter.Write(f.Wanted)), f.Wanted, "saved and read");
        Same(Filter.Read("Trees Dragons"), Kind.Trees | Kind.Objects, "an unknown name, and objects are on when the file is from before them");
        f = new Filter(); f.Turn(Kind.Objects); Check(!f.Lets(Kind.Objects) && f.Lets(Kind.Props) && !Filter.Read(Filter.Write(f.Wanted)).Equals(Filter.Read(Filter.Write(new Filter().Wanted))), "without objects");
        Same(Filter.Read(Filter.Write(f.Wanted)), f.Wanted, "and that is saved and read");
        f = new Filter(); f.Only(Kind.Objects); Check(f.Lets(Kind.Objects) && !f.Lets(Kind.Props) && !f.Lets(Kind.Buildings), "only objects");
        f = new Filter(); f.Only(Kind.Trees); f.Only(Kind.Roads);
        Check(f.Lets(Kind.Segments | Kind.Roads) && f.Lets(Kind.Nodes | Kind.Roads) && !f.Lets(Kind.Segments | Kind.Tracks) && !f.Lets(Kind.Trees), "only roads, also right after only trees");
        f.Only(Kind.Roads); Same(f.Wanted, Kind.All, "and all again");
        f.Wanted = Kind.Trees; f.Only(Kind.Nodes); Check(f.Lets(Kind.Nodes | Kind.Roads), "only nodes can be selected when no sort of road was on");
        f = new Filter(); f.Click(Kind.Trees, false, 1); Check(!f.Has(Kind.Trees) && f.Has(Kind.Props), "a click turns trees off");
        f.Click(Kind.Trees, false, 1.2); Check(f.Lets(Kind.Trees) && !f.Lets(Kind.Props), "a double click leaves only trees");
        f.Click(Kind.Trees, false, 1.3); Check(!f.Has(Kind.Trees), "a third click is a new one");
        f.Click(Kind.Trees, false, 3); f.Click(Kind.Trees, false, 5); f.Click(Kind.Trees, false, 5.2); Same(f.Wanted, Kind.All, "another double click gives all");
        f.Click(Kind.Trees, false, 7); f.Click(Kind.Props, false, 7.1); Check(!f.Has(Kind.Trees) && !f.Has(Kind.Props) && f.Has(Kind.Buildings), "two quick clicks on two buttons are two clicks");
        Same(Text.Kinds.Length, Filter.Order.Length, "a text for every button");
    }
}
