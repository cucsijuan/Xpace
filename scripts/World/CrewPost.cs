using System;
using Godot;

namespace Xpace.World;

/// <summary>A kind of post aboard a ship, a .tres in assets/crew/posts: what whoever is at it does there, and with which skills.</summary>
[GlobalClass]
public partial class CrewPost : Resource
{
    public const string Pilot = "pilot", DockingOperator = "docking_operator", FirstOfficer = "first_officer";

    [Export] public string Id = "";
    [Export] public string Name = "";
    /// <summary>Whoever is at it has the ship's panels at hand: their buttons and screens' keys.</summary>
    [Export] public bool AtPanels;
    /// <summary>The room it is in, as the ship's list says it ("": nowhere in particular).</summary>
    [Export] public string Room = "";
    [Export] public Skill[] Skills = Array.Empty<Skill>();
}
