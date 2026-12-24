using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.OnFoot;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// The shapes stations come in (assets/stations/shapes), every one in both sizes:
///
///   - as many hangars, pads and places for modules as the plan says, whatever the shape;
///   - its hull stays out of the hangars' rooms, their backs stand against it, and the way in is clear once the door is up;
///   - with every place taken, the modules' pieces stay out of the hangars and of the ways in;
///   - it wears any paint;
///   - companies' stations are of their shape and colours, and what they build is too; one born in play has a style of its
///     own, always the same; a pilot gets what they picked, or what they had;
///   - the sign over a hangar has its owner's logo, or their name, and changes with the owner;
///   - the terminal's picture has the hull in it and nothing that would make it a station.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/station_shapes_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class StationShapesTest : Node3D
{
    private int _failures;

    public override async void _Ready()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        BuildCatalog catalog = BuildCatalog.Current;
        StationPlan plan = StationPlan.Find("keel_base");
        Check($"{catalog.Shapes.Length} shapes, {catalog.Hulls.Count} paints", catalog.Shapes.Length >= 7 && catalog.Hulls.Count >= 9 && catalog.Shapes.All(s => s.Has(plan)));
        // Side by side, far from one another: the solids and the capsules are the world's
        int n = 0;
        var stations = new List<(string Name, Node3D Station, int Hangars, int Slots)>();
        foreach (StationShape shape in catalog.Shapes)
            foreach ((string scene, int hangars, int slots) in new[] { (shape.Small, 2, 6), (shape.Plans[plan.Id], plan.Hangars, plan.Slots) })
            {
                var station = GD.Load<PackedScene>(scene).Instantiate<Node3D>();
                station.Name = $"S{n}";
                station.Position = new Vector3(n++ * 3000, 0, 0);
                station.GetNode<StationRadio>("Radio").StationId = $"S{n}";
                AddChild(station);
                stations.Add(($"{shape.Name}, {hangars} hangars", station, hangars, slots));
            }
        await Frames(3);
        World3D world = Sectors.WorldOf(this);
        foreach ((string name, Node3D station, int hangars, int slots) in stations)
        {
            HangarDock[] docks = station.GetNode<StationRadio>("Radio").Docks.ToArray();
            StationModules modules = station.GetNode<StationModules>("Modules");
            Check($"{name}: its hangars, two pads in each, and {slots} places", docks.Length == hangars && docks.All(d => d.Pads.Count == 2) && modules.Slots.Count() == slots);
            // The widest and the longest pieces there are, in every place
            string[] big = { "slipway", "heavy_engine_works", "solar_array", "ore_mine", "greenhouse", "coil_winding" };
            modules.Show(Enumerable.Range(0, slots).Select(i => big[i % big.Length]).ToList());
            await Frames(2);
            List<Solid> hull = station.FindChildren("*", "", true, false).OfType<Solid>().ToList();
            foreach (HangarDock dock in docks)
            {
                Node pod = dock;
                while (pod.GetParent() != station)
                    pod = pod.GetParent();
                var frame = (Node3D)pod;
                bool Room(Vector3 v) => Mathf.Abs(v.X) < 33.5f && v.Y > 0 && v.Y < 26 && v.Z < 15 && v.Z > -82.5f;
                bool Way(Vector3 v) => Mathf.Abs(v.X) < 30 && v.Y > 0 && v.Y < 24 && v.Z > 24;
                int inside = 0, before = 0;
                float back = float.MinValue;
                foreach (Solid solid in hull.Where(s => !pod.IsAncestorOf(s)))
                {
                    Transform3D to = frame.GlobalTransform.AffineInverse() * solid.Frame;
                    for (int i = 0; i < solid.A.Length; i++)
                    {
                        Vector3 a = to * solid.A[i], b = to * solid.B[i], c = to * solid.C[i];
                        foreach (Vector3 v in Across(a, b, c))
                        {
                            inside += Room(v) ? 1 : 0;
                            before += Way(v) ? 1 : 0;
                            if (Mathf.Abs(v.X) < 30 && v.Y is > 0 and < 26 && v.Z < -80)
                                back = Mathf.Max(back, v.Z);
                        }
                    }
                }
                Check($"  {pod.Name}: nothing in its room or its way ({inside}, {before}), its back on the hull ({back:0.0})", inside == 0 && before == 0 && back > -90);
                dock.Use(null, true);
            }
        }
        List<HangarDock> doors = stations.SelectMany(s => s.Station.GetNode<StationRadio>("Radio").Docks).ToList();
        for (int i = 0; i < 1200 && doors.Any(d => d.Door.At < 1); i++)
            await Frames(1);
        int shut = 0;
        foreach ((string name, Node3D station, _, _) in stations)
            foreach (HangarDock dock in station.GetNode<StationRadio>("Radio").Docks)
            {
                Vector3 outside = dock.ApproachPoint + (dock.ApproachPoint - dock.InsidePoint).Normalized() * 600;
                if (Obstacles.Segment(world, outside, dock.InsidePoint, out float at, out _))
                {
                    shut++;
                    GD.Print($"     {name}: blocked at {at:0.00}");
                }
            }
        Check("with its door up, every hangar's way in is clear", shut == 0);

        Material red = GD.Load<Material>("res://assets/materials/synty_station_ostrander.tres");
        foreach (StationShape shape in catalog.Shapes)
        {
            var painted = StationShape.SceneOf(plan, shape.Id).Instantiate<Node3D>();
            PaintTheme.Repaint(painted, red);
            string wears = PaintTheme.HullPaint(painted);
            Check($"{shape.Name} wears another's colours, and is known for what it is", wears == red.ResourcePath && StationShape.Of(painted) == shape.Id);
            painted.Free();
        }

        // Whose is whose
        var book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        foreach (Organisation company in GD.Load<OrganisationCatalog>("res://assets/organisations/catalog.tres").Organisations.Where(o => o.Shape != null))
        {
            StationBook.Station theirs = book.Stations.First(s => s.Owner == company.Id);
            Check($"{company.Name}'s station is a {company.Shape.Name.ToLowerInvariant()} in its colours", theirs.Shape == company.Shape.Id && theirs.Paint == company.Hull.ResourcePath);
            StationBook.Station other = book.Stations.First(s => s.Owner != company.Id && s.Shape != "" && s.Shape != company.Shape.Id);
            Check("and it builds so, wherever it is", StationShape.StyleOf(company.Id, other) == (company.Shape.Id, company.Hull.ResourcePath));
        }
        StationBook.Station quartz = book.Find("QUARTZ");
        var styles = Enumerable.Range(0, 60).Select(i => StationShape.StyleOf($"company-{i}", quartz)).ToList();
        Check($"companies born in play have styles of their own ({styles.Distinct().Count()} among 60)", styles.Distinct().Count() > 20 && styles.Select(s => s.Shape).Distinct().Count() == catalog.Shapes.Length && StationShape.StyleOf("company-7", quartz) == styles[7]);
        string me = PilotRecord.OwnerPrefix + "me";
        Check("a pilot goes on with what they have", StationShape.StyleOf(me, quartz) == (quartz.Shape, quartz.Paint) && quartz.Shape == "keel");
        Check("or gets what they pick", StationShape.StyleOf(me, quartz, "gantry", red.ResourcePath) == ("gantry", red.ResourcePath));
        Check("and nothing that isn't on offer", StationShape.StyleOf(me, quartz, "nonsense", "res://assets/materials/synty_rock.tres") == (quartz.Shape, quartz.Paint));

        // The sign
        Node3D first = stations[0].Station;
        OwnerSign sign = first.FindChildren("*", "", true, false).OfType<OwnerSign>().First();
        string id = first.GetNode<StationRadio>("Radio").Id;
        async Task Sold(string to)
        {
            universe.State.Station(id).Owner = to;
            for (int i = 0; i < 600 && sign.Shown != to; i++)
                await Frames(1);
        }
        await Sold("hkp");
        Check($"HKP's sign has its logo ({sign.Shown})", sign.Shown == "hkp" && sign.GetNode<MeshInstance3D>("Logo").Visible && !sign.GetNode<Label3D>("Name").Visible);
        await Sold("cucsicorp");
        Vector2 logo = ((QuadMesh)sign.GetNode<MeshInstance3D>("Logo").Mesh).Size;
        Check($"and so has CucsiCorp's, on the board ({logo.X:0.0} x {logo.Y:0.0} m)", sign.GetNode<MeshInstance3D>("Logo").Visible && !sign.GetNode<Label3D>("Name").Visible && logo.X <= sign.Size.X + 0.01f && logo.Y <= sign.Size.Y + 0.01f);
        await Sold("dunmore");
        Check($"a company with no logo has its name up ({sign.GetNode<Label3D>("Name").Text})", sign.GetNode<Label3D>("Name") is { Visible: true, Text: "DUNMORE HEAVY CONSTRUCTION" } && !sign.GetNode<MeshInstance3D>("Logo").Visible);
        Aabb text = sign.GetNode<Label3D>("Name").GetAabb();
        Check($"on the board ({text.Size.X:0.0} x {text.Size.Y:0.0} m)", text.Size.X <= sign.Size.X + 0.5f && text.Size.Y <= sign.Size.Y + 0.5f && text.Size.X > sign.Size.X * 0.4f);
        await Sold(Solvency.Abandoned);
        Check("nobody's station has a blank one", !sign.GetNode<Label3D>("Name").Visible && !sign.GetNode<MeshInstance3D>("Logo").Visible);

        // The terminal's picture
        var window = GD.Load<PackedScene>("res://scenes/ui/base_window.tscn").Instantiate<BaseWindow>();
        window.Station = "";
        AddChild(window);
        StationPreview preview = window.GetNode<StationPreview>("%Preview");
        int radios = StationRadio.All.Count;
        preview.Show(StationShape.SceneOf(plan, "drum"), red);
        await Frames(2);
        List<Node> seen = preview.Hull.FindChildren("*", "", true, false).ToList();
        Check($"the picture: {seen.OfType<MeshInstance3D>().Count()} meshes, no radio, solids or lights", seen.OfType<MeshInstance3D>().Count() > 40 && !seen.Any(s => s is Solid or StationMarket or AvoidCapsule or Light3D or LandingPad) && StationRadio.All.Count == radios);
        Check("in the colours picked", preview.Hull.GetNode("Body").FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First().MaterialOverride == red);

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Points all over a triangle, a couple of metres apart at most
    private static IEnumerable<Vector3> Across(Vector3 a, Vector3 b, Vector3 c)
    {
        int steps = Mathf.Clamp((int)(Mathf.Max(a.DistanceTo(b), Mathf.Max(b.DistanceTo(c), c.DistanceTo(a))) / 4), 1, 24);
        for (int i = 0; i <= steps; i++)
            for (int j = 0; j <= steps - i; j++)
                yield return a + (b - a) * i / steps + (c - a) * j / steps;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
