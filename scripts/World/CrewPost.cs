using System;
using Godot;

namespace Xpace.World;

/// <summary>A kind of post aboard a ship, a .tres in assets/crew/posts: what whoever is at it does there, and with which skills.</summary>
[GlobalClass]
public partial class CrewPost : Resource
{
    public const string Pilot = "pilot", DockingOperator = "docking_operator";

    [Export] public string Id = "";
    [Export] public string Name = "";
    [Export] public Skill[] Skills = Array.Empty<Skill>();
}
