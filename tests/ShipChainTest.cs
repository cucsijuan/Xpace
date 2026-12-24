using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// What ships are made of: every device a ship flies with is a part someone makes, the weights add up from the ore to
/// the hull, a yard gets a ship together as its materials and parts come in, without veilite no ship is built, and a ship
/// takes the other way to Stillwater when its owner fears the first.
///
/// Run: Godot --headless --path . res://tests/ship_chain_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class ShipChainTest : Node
{
    private static readonly string[] Models = { "freighter", "escort", "free_fighter", "scout_s3", "scout_s4", "escape_pod", "transport" };
    private int _failures;

    public override void _Ready()
    {
        StationBook book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        List<ShipModel> models = Models.Select(m => GD.Load<ShipModel>($"res://assets/ship/models/{m}.tres")).ToList();
        foreach (ShipModel model in models)
            Aboard(model);
        foreach (Outfit part in models.SelectMany(m => m.Parts.Concat(Fitted(m))).DistinctBy(p => p.Id).OrderBy(p => p.Id))
            Made(part, book);
        Building(book, models[0]);
        Building(book, models[^1]);
        Ways(book, models[0]);
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static IEnumerable<Outfit> Fitted(ShipModel model) => model.Hull.Fitting.Values.OfType<Outfit>();

    // What its scene has aboard is what the yard buys, and it weighs what the hull says
    private void Aboard(ShipModel model)
    {
        var parts = model.Parts.Select(p => p.Id).ToHashSet();
        Node ship = model.Scene.Instantiate();
        var aboard = ship.FindChildren("*", "", true, false)
            .Select(n => n.Get("Spec").VariantType == Variant.Type.Object ? n.Get("Spec").AsGodotObject() as Outfit : null)
            .Where(o => Fittings.IsBuiltIn(o)).Select(o => o.Id).ToHashSet();
        ship.Free();
        string[] free = aboard.Except(parts).ToArray(), idle = model.Equipment.Select(e => e.Id).Where(id => Fittings.IsBuiltIn(GD.Load<Resource>(model.Equipment.First(e => e.Id == id).ResourcePath))).Except(aboard).ToArray();
        Check($"{model.Name}: every device aboard is a part its yard buys ({aboard.Count}{(free.Length > 0 ? $"; for nothing: {string.Join(", ", free)}" : "")}{(idle.Length > 0 ? $"; paid for and not there: {string.Join(", ", idle)}" : "")})", aboard.Count >= 3 && free.Length == 0 && idle.Length == 0);
        double materials = model.Materials.Values.Sum() * 1000, bought = model.Parts.Concat(Fitted(model)).Sum(p => (double)p.Mass);
        // Its pods are aboard and not in its hull's own weight table, so they count as a part of it
        Check($"{model.Name}: {materials / 1000:0.0} t of materials and {bought / 1000:0.0} t of parts make a hull of {model.Hull.Mass / 1000:0.0} t; worth {model.Worth:N0}", Math.Abs(materials + bought - model.Hull.Mass) < model.Hull.Mass * 0.12);
    }

    // Someone makes it, and of no less than it weighs
    private void Made(Outfit part, StationBook book)
    {
        var maker = book.Stations.FirstOrDefault(s => s.Outfits?.Any(o => o?.Id == part.Id) == true);
        Recipe recipe = maker?.Factories.FirstOrDefault(f => Recipe.IdOf(f.Recipe?.Output) == part.Id)?.Recipe;
        double tonnes = recipe?.Inputs.Sum(p => (double)p.Amount) ?? 0;
        double cost = recipe?.Inputs.Sum(p => p.Amount * (GoodsCatalog.Find(Recipe.IdOf(p.Item))?.BasePrice ?? 0)) ?? 0;
        string missing = recipe == null ? "" : string.Join(", ", recipe.Inputs.Select(p => Recipe.IdOf(p.Item)).Where(g => !maker.Goods.Any(l => l.Good.Id == g)));
        Check($"{part.Id}: made at {maker?.Id ?? "nowhere"} of {tonnes:0.00} t, weighs {part.Mass / 1000:0.00}; {cost:N0} of goods, {part.Price:N0} new{(missing != "" ? $"; {maker.Id} doesn't deal in {missing}" : "")}",
              recipe != null && missing == "" && part.Mass > 0 && tonnes * 1000 >= part.Mass * 0.99 && part.Price > cost);
    }

    // A yard gets it together as things come in; with no shields or generators to be had, it waits
    private void Building(StationBook book, ShipModel model)
    {
        var state = new UniverseState { Clock = 1 };
        IAccount Account(string id) => string.IsNullOrEmpty(id) ? null : state.Organisation(id, () => new OrganisationRecord { Id = id, Name = id, Credits = 50_000_000 });
        CargoShips.Muster(state, book, Account);
        StationBook.Station yard = book.Find("DRYDOCK"), ofs = book.Find("OFS");
        foreach (StationBook.Station s in book.Stations)
            CargoShips.Bring(state, s, Account);
        StationRecord slip = state.Station(yard.Id), fields = state.Station(ofs.Id);
        // Nobody's ships move: what is short stays short
        void Tick(double seconds, bool fed)
        {
            for (double until = state.Clock + seconds; state.Clock < until;)
            {
                state.Clock += 60;
                foreach (CargoShipRecord ship in state.CargoShips.Values)
                    ship.NextLook = 1e15;
                if (fed)
                    foreach (StationBook.Station maker in book.Stations)
                        foreach (OutfitLine line in maker.Outfits ?? [])
                            state.Station(maker.Id).Stock[line.Id] = Math.Max(2, state.Station(maker.Id).Stock.GetValueOrDefault(line.Id));
                foreach (OutfitLine line in ofs.Outfits)
                    fields.Stock[line.Id] = fed ? Math.Max(1, fields.Stock.GetValueOrDefault(line.Id)) : 0;
                if (fed)
                    foreach (string good in model.Materials.Keys)
                        slip.Stock[good] = Math.Max(slip.Stock.GetValueOrDefault(good), 60);
                else
                    fields.Stock["coils"] = fields.Stock["veilite"] = 0;
                CargoShips.Tick(state, book, Account);
            }
        }
        var order = state.ShipOrders["TEST"] = new ShipOrderRecord { Id = "TEST", Model = model.ResourcePath, Owner = "someone", Home = yard.Id, Yard = yard.Id,
            Fittings = model.Hull.Fitting.Where(f => f.Value != null).ToDictionary(f => f.Key, f => f.Value.ResourcePath) };
        long asked = CargoShips.PriceOf(model, yard, state, book, Account), money = Account("someone").Credits;
        foreach (string good in model.Materials.Keys)
            slip.Stock[good] = 1;
        Tick(1800, false);
        Check($"{model.Name}: with no veilite there is no ship ({order.Lacks}; {order.Got.Values.Sum()} parts in, {order.Laid.Values.Sum():0.0} t laid down)", order.Ready == 0 && order.Lacks != "" && order.Got.Count > 0 && order.Laid.Count > 0);
        Check("and nobody has paid the yard yet", Account("someone").Credits == money);
        double began = state.Clock;
        while (order.Ready == 0 && state.Clock < began + 400 * 3600)
            Tick(600, true);
        Check($"as they come, it starts {(state.Clock - began) / 3600:0.0} h later, for {money - Account("someone").Credits:N0} (it asked {asked:N0} at first)", order.Ready > 0 && money - Account("someone").Credits > model.Worth * 0.8);
        Check("with every part in it", model.Parts.Concat(Fitted(model)).GroupBy(p => p.Id).All(g => order.Got.GetValueOrDefault(g.Key) == g.Count())
              && model.Materials.All(m => Math.Abs(order.Laid.GetValueOrDefault(m.Key) - m.Value) < 1e-3));

        // Called off half way: the yard keeps what it put aside
        slip.Stock["metals"] = 5;
        double before = slip.Stock["metals"];
        var second = state.ShipOrders["TEST2"] = new ShipOrderRecord { Id = "TEST2", Model = model.ResourcePath, Owner = "someone", Home = yard.Id, Yard = yard.Id };
        second.Laid["metals"] = 3;
        CargoShips.CallOff(state, second);
        Check("an order called off leaves its materials with the yard", slip.Stock["metals"] == before + 3 && !state.ShipOrders.ContainsKey("TEST2"));
    }

    // Two ways to Stillwater: the pirates' is shorter, the long one goes round them
    private void Ways(StationBook book, ShipModel model)
    {
        StationBook.Station lode = book.Find("LODE"), ofs = book.Find("OFS");
        List<List<StationBook.Gate>> ways = book.Ways(ofs.Sector, lode.Sector);
        foreach (List<StationBook.Gate> way in ways)
            GD.Print($"     by {string.Join(", ", way.Select(g => g.Id))}: tolls {way.Sum(g => g.Toll)}");
        Check($"there are two ways to Stillwater from the second sector ({ways.Count})", ways.Count == 2 && ways.Any(w => w.Count == 1) && ways.Any(w => w.Any(g => g.Leads == "sector_03")));
        IReadOnlyList<string> choices = book.Choices(ofs, lode, model);
        string usual = choices[0], round = choices[1];
        double first = book.Seconds(ofs, lode, model, 0), other = book.Seconds(ofs, lode, model, 0, round);
        Check($"the usual one is the quicker ({first / 60:0} min against {other / 60:0})", first < other);
        Check("and each is a way of its own", book.Way(ofs.Sector, lode.Sector, round) != book.Way(ofs.Sector, lode.Sector, usual));

        var state = new UniverseState { Clock = 1000 };
        IAccount Account(string id) => string.IsNullOrEmpty(id) ? null : state.Organisation(id, () => new OrganisationRecord { Id = id, Name = id, Credits = 5_000_000 });
        CargoShips.Muster(state, book, Account);
        foreach (CargoShipRecord each in state.CargoShips.Values)
            each.NextLook = 1e15;
        CargoShipRecord ship = state.CargoShips.Values.First(s => s.Home == "OFS" && CargoShips.ModelOf(s) == model);
        var owner = (OrganisationRecord)Account(ship.Owner);
        string Sent()
        {
            ship.Phase = CargoShipRecord.Parked;
            ship.At = "OFS";
            ship.State = CargoShipRecord.Waiting;
            CargoShips.Bring(state, ofs, Account).Stock["veilite"] = 0;
            foreach (StationBook.Station s in book.Stations)
                MarketNews.See(owner, s, state, Account);
            foreach (MarketGood line in ofs.Goods.Where(g => g.Good.Id != "veilite"))
                state.Station("OFS").Stock[line.Good.Id] = line.Stock;
            ship.NextLook = 0;
            state.Clock += 5;
            CargoShips.Tick(state, book, Account);
            return ship.Phase == CargoShipRecord.Parked ? "stays" : $"{ship.Good} from {ship.Going} by '{ship.Via}'";
        }
        string calm = Sent();
        Check($"short of veilite, its freighter goes for it ({calm})", ship.Going == "LODE" && ship.Via == usual);
        // They lose one on the way through the first gate of the usual way that the other one doesn't take
        StationBook.Leg lost = book.Departure(ofs, null, lode, model, 0, out _, via: usual).First(l => l.From.DistanceTo(l.To) > 20000 && l.Sector != ofs.Sector);
        Vector3 there = lost.From.Lerp(lost.To, 0.4f);
        owner.Incidents.Add(new Incident { Sector = lost.Sector, X = there.X, Y = there.Y, Z = there.Z, Clock = state.Clock, Lost = true });
        string afraid = Sent();
        Check($"having lost a ship on that way, it goes by the other ({afraid})", ship.Going == "LODE" && ship.Via == round);
        double takes = ship.Arrives - ship.Left;
        Check($"and it takes as long as that way does ({takes / 60:0} min)", takes > first && Math.Abs(book.Way(ship, model, out _).Sum(l => l.Seconds + l.Transit) - takes) < 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
