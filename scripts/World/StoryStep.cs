using Godot;

namespace Xpace.World;

/// <summary>
/// One step of a story chain (<see cref="StoryChain"/>): a contract offered to one pilot only, at a station's contract
/// board, by an owner who pays it from its own money like any other. Kinds as in <see cref="ContractRecord"/>.
/// <see cref="Lead"/> is shown when it is offered (where to get it), <see cref="Guide"/> once it is taken (how to do it).
/// </summary>
[GlobalClass]
public partial class StoryStep : Resource
{
    [Export] public string Id = "";
    [Export] public string Title = "";
    /// <summary>What the giver says on the board.</summary>
    [Export(PropertyHint.MultilineText)] public string Briefing = "";
    /// <summary>The help shown when the step is offered: where to go for it.</summary>
    [Export(PropertyHint.MultilineText)] public string Lead = "";
    /// <summary>The help shown once it is taken: how to do it.</summary>
    [Export(PropertyHint.MultilineText)] public string Guide = "";
    /// <summary>Who offers and pays it: an organisation's id.</summary>
    [Export] public string Giver = "";
    /// <summary>The station whose board offers it.</summary>
    [Export] public string Station = "";
    /// <summary>
    /// <see cref="ContractRecord.Deliver"/>, <see cref="ContractRecord.Haul"/>, <see cref="ContractRecord.Visit"/>,
    /// <see cref="ContractRecord.Recover"/>, <see cref="ContractRecord.Report"/>, <see cref="ContractRecord.Hunt"/> or
    /// <see cref="ContractRecord.Give"/>. Texts may name the chain's facts and roles as {name}.
    /// </summary>
    [Export(PropertyHint.Enum, "haul,deliver,visit,recover,report,hunt,give")] public string Kind = ContractRecord.Haul;
    [Export] public Good Good;
    [Export] public int Tonnes;
    /// <summary>Where a haul's cargo is collected.</summary>
    [Export] public string From = "";
    /// <summary>Where the cargo is handed over.</summary>
    [Export] public string To = "";
    /// <summary>A visit's place: its sector, the point in it and how near counts.</summary>
    [Export] public string Sector = "";
    [Export] public Vector3 Point;
    [Export] public float Radius = 2000;
    /// <summary>
    /// A wreck at the step's place (<see cref="Sector"/>, <see cref="Point"/>) while it is taken: its callsign (its
    /// distress beacon sends it), with a recovery's cargo drifting round it in pods and the thing below, if any.
    /// </summary>
    [Export] public string Wreck = "";
    /// <summary>
    /// Pods at the wreck someone opened before the pilot came, emptied but for a tonne each and sealed again with their
    /// seal (an owner's id; empty or none: no such pods): stolen goods to whoever takes them, and a scanner reads who.
    /// </summary>
    [Export] public string OpenedBy = "";
    [Export] public int OpenedPods;
    /// <summary>A diskette found at the wreck (empty name: none): its name, and its one file's name and text.</summary>
    [Export] public string ItemName = "";
    [Export] public string ItemFile = "";
    [Export(PropertyHint.MultilineText)] public string ItemText = "";
    /// <summary>A report's answer, as the pilot types it at the terminal (case and spaces don't matter).</summary>
    [Export] public string Answer = "";
    /// <summary>
    /// A report answered from a station's logbook (by id; empty: <see cref="Answer"/> is the answer): the hangar and pad
    /// of any docking there logged under the callsign <see cref="Answer"/> names, typed as two numbers ("2 1", "hangar 2 pad 1").
    /// </summary>
    [Export] public string AnswerLog = "";
    /// <summary>A hunt's quarry: one of the chain's roles, by name. Its <see cref="Reward"/> is put on their head, for whoever gets them.</summary>
    [Export] public string Target = "";
    /// <summary>What a give step hands over: a thing the pilot carries, by its name (facts allowed).</summary>
    [Export] public string Gives = "";
    /// <summary>
    /// Other offers of the same step, posted with it, each its own giver and terms: taking one to its end withdraws the
    /// rest (the story's choices).
    /// </summary>
    [Export] public StoryStep[] Alternatives = System.Array.Empty<StoryStep>();
    /// <summary>An owner (by id) who hears what the pilot did when it is done, and takes it badly: by <see cref="SpiteFeeling"/>.</summary>
    [Export] public string Spites = "";
    [Export] public double SpiteFeeling = -2;
    [Export] public long Reward;
    /// <summary>Hours to do it once taken (0: no limit).</summary>
    [Export] public float Hours;
}
