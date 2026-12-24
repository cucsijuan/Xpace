using System.Linq;
using Godot;
using Xpace.Interiors;
using Xpace.OnFoot;

namespace Xpace.Tests;

/// <summary>
/// The interior kit: every module of scenes/interiors/kit loads, has its meshes painted and something to walk on or
/// bump into, sits in the middle of its cell, and its doors open for who comes near and shut again.
/// XPACE_KIT_SHOTS=dir (in a window) writes a picture of them all.
/// </summary>
public partial class KitTest : Node
{
    private int _failed;

    private void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failed++;
    }

    public override async void _Ready()
    {
        const string dir = "res://scenes/interiors/kit/";
        var catalog = Json.ParseString(FileAccess.GetFileAsString(dir + "catalog.json")).AsGodotDictionary<string, string[]>();
        var root = new Node3D();
        AddChild(root);
        int n = 0, bare = 0, unpainted = 0, off = 0, doors = 0;
        KitModule door = null;
        foreach ((string function, string[] scenes) in catalog)
            foreach (string scene in scenes)
            {
                if (GD.Load<PackedScene>(dir + scene)?.Instantiate() is not KitModule m)
                {
                    Check(false, $"{scene} loads");
                    continue;
                }
                m.Position = new Vector3(n % 12 * 20, 0, n / 12 * 20);
                root.AddChild(m);
                n++;
                var meshes = m.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(x => x.Mesh != null).ToList();
                if (meshes.Count == 0 || meshes.Any(x => x.MaterialOverride == null &&
                        Enumerable.Range(0, x.GetSurfaceOverrideMaterialCount()).Any(i => x.GetSurfaceOverrideMaterial(i) == null)))
                {
                    unpainted++;
                    GD.Print($"     not painted: {scene}");
                }
                if (function is "wall" or "floor" or "ceiling" or "window")
                {
                    Aabb box = default;
                    foreach (MeshInstance3D x in meshes)
                    {
                        Aabb b = m.GlobalTransform.AffineInverse() * x.GlobalTransform * x.Mesh.GetAabb();
                        box = box.Size == default ? b : box.Merge(b);
                    }
                    if (Mathf.Abs(box.GetCenter().X) > 0.3f || function is "floor" && Mathf.Abs(box.GetCenter().Z) > 0.3f)
                    {
                        off++;
                        GD.Print($"     off its cell's middle: {scene} {box}");
                    }
                }
                if (m.GetNodeOrNull<WalkSurface>("Walk") is WalkSurface walk && walk.Body.GetChildCount() == 0)
                {
                    bare++;
                    GD.Print($"     nothing to walk on: {scene}");
                }
                if (m.GetNodeOrNull<AutoDoor>("Model/Door") is AutoDoor d)
                {
                    doors++;
                    if (d.Meshes.Any(name => m.FindChild(name, true, false) is not MeshInstance3D))
                        Check(false, $"{scene}'s leaves are there");
                    if (scene.EndsWith("wall_doorframe_01.tscn"))
                        door = m;
                }
            }
        Check(n > 100, $"{n} modules");
        Check(unpainted == 0, "all painted");
        Check(bare == 0, "all solid");
        Check(off == 0, "all in the middle of their cells");
        Check(doors >= 6, $"{doors} sliding doors");

        Transform3D snapped = KitModule.Snapped(new Transform3D(new Basis(Vector3.Up, 1.5f), new Vector3(3.1f, 0.2f, -7.4f)), 5);
        Check(snapped.Origin.IsEqualApprox(new Vector3(2.5f, 0, -7.5f)) && snapped.Basis.IsEqualApprox(new Basis(Vector3.Up, Mathf.Pi / 2)),
              "modules snap to half cells and quarter turns");

        // A door for someone who comes, and goes
        var person = new Node3D();
        root.AddChild(person);
        person.AddToGroup(AutoDoor.PeopleGroup);
        AutoDoor slide = door.GetNode<AutoDoor>("Model/Door");
        person.GlobalPosition = door.GlobalPosition + new Vector3(0, 0, 8);
        await Seconds(1);
        Check(slide.At == 0, "a door is shut with nobody near");
        person.GlobalPosition = door.GlobalPosition + new Vector3(0, 0, -1.5f);
        await Seconds(1.2);
        Check(slide.At == 1, $"it opens for who comes near ({slide.At:0.00})");
        slide.Locked = true;
        await Seconds(1.2);
        Check(slide.At == 0, "a locked one does not");
        slide.Locked = false;
        person.GlobalPosition = door.GlobalPosition + new Vector3(0, 0, 8);
        await Seconds(1.2);
        Check(slide.At == 0, "it shuts behind them");

        if (OS.GetEnvironment("XPACE_KIT_SHOTS") is { Length: > 0 } shots)
        {
            var camera = new Camera3D { Far = 1000, Fov = 60 };
            AddChild(camera);
            var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) };
            AddChild(sun);
            for (int i = 0; i < 4; i++)
            {
                camera.LookAtFromPosition(new Vector3(30 + i % 2 * 120, 45, 40 + i / 2 * 110 + 40), new Vector3(50 + i % 2 * 120, 0, 40 + i / 2 * 110));
                camera.MakeCurrent();
                await Seconds(0.5);
                GetViewport().GetTexture().GetImage().SavePng($"{shots}/kit{i}.png");
            }
        }
        GD.Print(_failed == 0 ? "ALL PASSED" : $"{_failed} FAILED");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private SignalAwaiter Seconds(double s) => ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
}
