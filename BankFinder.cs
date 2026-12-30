// =====================================================================================
//  TrashBarrels / BankFinder.cs
//
//  [TrashBarrels find <facet>: the banks of any map, and a spot for a barrel at each.
//
//  1. The bankers and minters in the world now. Those close together are one bank.
//  2. From them, on foot, to the nearest place under the open sky: the way out of the bank. If there
//     is a bank sign by another door, that door comes first.
//  3. From there, on foot and staying outside, the best tile that passes every rule in SpotRules.
//
//  A bank with a public trash barrel close by is skipped. A bank with no good tile is left out.
//  Nothing here changes the world: TrashBarrels.PlaceFound does.
// =====================================================================================

using System.Collections.Generic;
using Server.Engines.ConPVP;
using Server.Items;
using Server.Mobiles;
using Server.Multis;
using Server.Regions;

namespace Server.TrashBarrels;

/// <summary>
/// One bank: where a banker stands, and the spot for its barrel or, if <paramref name="Spot"/> is null, why there is none.
/// </summary>
/// <param name="Steps">How many steps the spot is from the way out of the bank.</param>
/// <param name="HasBarrel">Whether there is none because the bank has a barrel already.</param>
/// <param name="BySign">Whether a bank sign led to another way out than the nearest one.</param>
public sealed record FoundBank(
    string Name, Point3D Banker, Point3D? Spot, int Steps, bool HasBarrel, string Reason, bool BySign = false
);

internal sealed class BankFinder
{
    // Bankers this close to each other, or to one in between, belong to the same bank.
    private const int SameBank = 16;

    // Customers stand this close to a banker, who may be shut in behind a counter.
    private const int CounterRange = 4;

    // How far to walk from the banker to the open.
    private const int MaxStepsOut = 80;

    // Fewer connected tiles than this under the open sky are a courtyard, a balcony or a hall without a roof.
    private const int OpenGround = 500;

    private const int MinSteps = 3;
    private const int MaxSteps = 12;

    // What it is worth, in steps, to have something at the barrel's back instead of a place in the open, and to be seen.
    private const int AgainstNothing = 4;
    private const int HiddenFromView = 6;

    // A barrel this close to a banker, or this many steps from the way out, is the bank's own.
    private const int NearBanker = 12;
    private const int NearSteps = 24;

    private const int EyeHeight = 14;

    // SignType.Bank, facing north and west
    private const int BankSignNorth = 0xC0B;
    private const int BankSignWest = 0xC0C;

    // A sign belongs to a door this close to it, and hangs no higher or lower than this.
    private const int SignRange = 8;
    private const int SignHeight = 30;

    // Tiles outside this close to each other are the same way out.
    private const int SameDoor = 2;

    private readonly Map _map;
    private readonly SpotRules _rules;
    private readonly Dictionary<Point3D, bool> _covered = [];
    private readonly HashSet<Point3D> _courtyards = [];

    private BankFinder(Map map)
    {
        _map = map;
        _rules = new SpotRules(map);
    }

    /// <summary>
    /// Every bank on the map, from west to east. Bankers walk about, and the best tile can change with them: a bank that is
    /// in <paramref name="earlier"/> keeps the spot it had there, if that is still a good one.
    /// </summary>
    public static List<FoundBank> Find(Map map, List<FoundBank> earlier = null)
    {
        var barrels = new List<Point3D>();

        foreach (var barrel in map.GetItemsInBounds<PublicTrashBarrel>(new Rectangle2D(0, 0, map.Width, map.Height)))
        {
            barrels.Add(barrel.Location);
        }

        var finder = new BankFinder(map);
        var found = new List<FoundBank>();
        var everyBanker = Bankers(map);

        foreach (var bankers in Group(everyBanker))
        {
            var bank = finder.Look(bankers, everyBanker, barrels, earlier ?? []);
            found.Add(bank);

            if (bank.Spot != null)
            {
                barrels.Add(bank.Spot.Value); // so that two banks side by side don't get one each
            }
        }

        return found;
    }

    private static List<Point3D> Bankers(Map map)
    {
        var bankers = new List<Point3D>();

        foreach (var banker in map.GetMobilesInBounds<Banker>(new Rectangle2D(0, 0, map.Width, map.Height)))
        {
            // Gypsy wagons and camps come and go, and a registrar keeps no bank.
            if (!banker.Deleted && banker is not (GypsyBanker or TournamentRegistrar) && !IsInACampOrHouse(banker, map))
            {
                bankers.Add(banker.Location);
            }
        }

        bankers.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Z.CompareTo(b.Z));
        return bankers;
    }

    private static bool IsInACampOrHouse(Mobile banker, Map map)
    {
        foreach (var multi in map.GetMultisInSector(banker.Location))
        {
            if (multi is BaseCamp or BaseHouse && multi.Contains(banker.Location))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts bankers together who are close to each other, directly or through others.</summary>
    internal static List<List<Point3D>> Group(List<Point3D> bankers)
    {
        var left = new List<Point3D>(bankers);
        var groups = new List<List<Point3D>>();

        while (left.Count > 0)
        {
            var group = new List<Point3D> { left[0] };
            left.RemoveAt(0);

            for (var i = 0; i < group.Count; i++)
            {
                for (var j = left.Count - 1; j >= 0; j--)
                {
                    if (SpotRules.Distance(group[i], left[j]) <= SameBank)
                    {
                        group.Add(left[j]);
                        left.RemoveAt(j);
                    }
                }
            }

            groups.Add(group);
        }

        return groups;
    }

    private FoundBank Look(
        List<Point3D> bankers, List<Point3D> everyBanker, List<Point3D> barrels, List<FoundBank> earlier
    )
    {
        var name = NameOf(bankers[0]);

        foreach (var barrel in barrels)
        {
            if (bankers.Exists(b => SpotRules.Distance(b, barrel) <= NearBanker))
            {
                return HasOne(barrel);
            }
        }

        var starts = Starts(bankers, false);

        if (!TryFindWayOut(starts, out var wayOut, out var stepsOut) &&
            !TryFindWayOut(starts = Starts(bankers, true), out wayOut, out stepsOut))
        {
            return new FoundBank(name, bankers[0], null, 0, false, "no way from the bankers to the open was found");
        }

        // From the bankers, not from the way out: the bank may have a second door, with the barrel there.
        if (TryFindBarrel(Walk(starts, stepsOut + NearSteps, _ => true), barrels, out var near))
        {
            return HasOne(near);
        }

        var hasSign = TryFindWayOutBySign(starts, wayOut, bankers, everyBanker, out var signed);

        // The door with the sign can be further from the bankers than the walk above went.
        if (hasSign && TryFindBarrel(Walk([signed], NearSteps, p => !IsCovered(p)), barrels, out near))
        {
            return HasOne(near);
        }

        foreach (var bank in earlier)
        {
            if (bank.Spot != null && bankers.Exists(b => SpotRules.Distance(b, bank.Banker) <= SameBank) &&
                _rules.WhyNot(bank.Spot.Value) == null)
            {
                return bank;
            }
        }

        if (hasSign && TryPick(signed, out var spot, out var steps))
        {
            return new FoundBank(name, bankers[0], spot, steps, false, null, true);
        }

        return TryPick(wayOut, out spot, out steps)
            ? new FoundBank(name, bankers[0], spot, steps, false, null)
            : new FoundBank(name, bankers[0], null, 0, false, $"no good tile near the way out at {wayOut}");

        FoundBank HasOne(Point3D barrel) => new(name, bankers[0], null, 0, true, $"there is a trash barrel at {barrel}");
    }

    private static bool TryFindBarrel(Dictionary<Point3D, int> tiles, List<Point3D> barrels, out Point3D found)
    {
        foreach (var p in tiles.Keys)
        {
            foreach (var barrel in barrels)
            {
                if (SpotRules.Distance(p, barrel) <= 1 && System.Math.Abs(p.Z - barrel.Z) < EyeHeight)
                {
                    found = barrel;
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    /// <summary>The best tile near a way out that passes every rule.</summary>
    private bool TryPick(Point3D wayOut, out Point3D spot, out int stepsAway)
    {
        var outside = Walk([wayOut], MaxSteps, p => !IsCovered(p));
        var eaves = new Dictionary<Point3D, int>();
        var candidates = new List<(int Score, int Steps, Point3D At)>();

        foreach (var (p, steps) in outside)
        {
            if (steps is >= MinSteps and <= MaxSteps)
            {
                candidates.Add((Score(p, steps), steps, p));
            }
        }

        // Under the eaves, against the bank's own wall
        foreach (var (p, steps) in outside)
        {
            for (var d = 0; d < 8; d++)
            {
                if (_rules.Step(p, (Direction)d, out var to) && IsCovered(to))
                {
                    eaves.TryAdd(to, steps + 1);
                }
            }
        }

        foreach (var (p, steps) in eaves)
        {
            if (steps is >= MinSteps and <= MaxSteps && !LeadsInside(p, eaves))
            {
                candidates.Add((Score(p, steps), steps, p));
            }
        }

        candidates.Sort((a, b) => a.CompareTo(b));

        foreach (var (_, steps, at) in candidates)
        {
            if (_rules.WhyNot(at) == null)
            {
                spot = at;
                stepsAway = steps;
                return true;
            }
        }

        spot = default;
        stepsAway = 0;
        return false;
    }

    /// <summary>
    /// The way out with a bank sign by it, if that is another door than <paramref name="nearest"/>. The sign is only a hint:
    /// where the barrel goes still depends on the rules.
    /// </summary>
    private bool TryFindWayOutBySign(
        List<Point3D> starts, Point3D nearest, List<Point3D> bankers, List<Point3D> everyBanker, out Point3D wayOut
    )
    {
        wayOut = nearest;
        var ways = WaysOut(starts);
        var signs = BankSigns(ways);

        // Another bank's sign
        signs.RemoveAll(s => Nearest(s, everyBanker) < Nearest(s, bankers));

        var best = SignRange + 1;

        foreach (var sign in signs)
        {
            foreach (var way in ways)
            {
                var distance = SpotRules.Distance(way, sign);

                if (distance < best && System.Math.Abs(way.Z - sign.Z) < SignHeight)
                {
                    best = distance;
                    wayOut = way;
                }
            }
        }

        if (best > SignRange)
        {
            return false;
        }

        // The whole door, in order of steps from the banker
        var door = new List<Point3D> { wayOut };

        for (var i = 0; i < door.Count; i++)
        {
            foreach (var way in ways)
            {
                if (SpotRules.Distance(way, door[i]) <= SameDoor && !door.Contains(way))
                {
                    door.Add(way);
                }
            }
        }

        wayOut = ways.Find(door.Contains);
        return !door.Exists(p => SpotRules.Distance(p, nearest) <= SameDoor);
    }

    private static int Nearest(Point3D p, List<Point3D> others)
    {
        var nearest = int.MaxValue;

        foreach (var other in others)
        {
            nearest = System.Math.Min(nearest, SpotRules.Distance(p, other));
        }

        return nearest;
    }

    /// <summary>
    /// The first tiles in the open at every door, the nearest first. It never walks on from there or along the eaves, so it
    /// doesn't get into other buildings.
    /// </summary>
    private List<Point3D> WaysOut(List<Point3D> starts)
    {
        var ways = new List<Point3D>();
        var open = new HashSet<Point3D>();
        var seen = new HashSet<Point3D>(starts);
        var queue = new Queue<(Point3D At, int Steps)>();

        foreach (var start in starts)
        {
            queue.Enqueue((start, 0));
        }

        while (queue.TryDequeue(out var next))
        {
            if (IsOpen(next.At))
            {
                ways.Add(next.At);
                continue;
            }

            var inside = new List<Point3D>();
            var atTheDoor = false;

            for (var d = 0; next.Steps < MaxStepsOut && d < 8; d++)
            {
                if (!_rules.Step(next.At, (Direction)d, out var to) || IsLocked(to) || seen.Contains(to))
                {
                    continue;
                }

                if (IsOpen(to))
                {
                    atTheDoor = true;
                    seen.Add(to);
                    ways.Add(to);
                }
                else
                {
                    inside.Add(to);
                }
            }

            foreach (var to in inside)
            {
                if ((!atTheDoor || next.Steps == 0) && seen.Add(to))
                {
                    queue.Enqueue((to, next.Steps + 1));
                }
            }
        }

        return ways;

        bool IsOpen(Point3D p)
        {
            if (IsCovered(p) || _courtyards.Contains(p))
            {
                return false;
            }

            if (open.Contains(p))
            {
                return true;
            }

            var ground = Walk([p], int.MaxValue, q => !IsCovered(q), OpenGround);
            (ground.Count >= OpenGround ? open : _courtyards).UnionWith(ground.Keys);
            return open.Contains(p);
        }
    }

    /// <summary>The bank signs around these tiles: items in the world, and those that are part of the map.</summary>
    private List<Point3D> BankSigns(List<Point3D> around)
    {
        var signs = new List<Point3D>();

        if (around.Count == 0)
        {
            return signs;
        }

        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;

        foreach (var p in around)
        {
            left = System.Math.Min(left, p.X);
            top = System.Math.Min(top, p.Y);
            right = System.Math.Max(right, p.X);
            bottom = System.Math.Max(bottom, p.Y);
        }

        left = System.Math.Max(left - SignRange, 0);
        top = System.Math.Max(top - SignRange, 0);
        right = System.Math.Min(right + SignRange, _map.Width - 1);
        bottom = System.Math.Min(bottom + SignRange, _map.Height - 1);

        foreach (var item in _map.GetItemsInBounds(new Rectangle2D(left, top, right - left + 1, bottom - top + 1)))
        {
            if (item.Visible && item.ItemID is BankSignNorth or BankSignWest)
            {
                signs.Add(item.Location);
            }
        }

        for (var x = left; x <= right; x++)
        {
            for (var y = top; y <= bottom; y++)
            {
                foreach (var tile in _map.Tiles.GetStaticTiles(x, y))
                {
                    if (tile.ID is BankSignNorth or BankSignWest)
                    {
                        signs.Add(new Point3D(x, y, tile.Z));
                    }
                }
            }
        }

        return signs;
    }

    /// <summary>
    /// Where the bankers stand, and their customers. For a banker without a roof the customers only count if
    /// <paramref name="booths"/> is set: such a banker can normally walk out, but some are shut in a booth in the open.
    /// </summary>
    private List<Point3D> Starts(List<Point3D> bankers, bool booths)
    {
        var starts = new HashSet<Point3D>(bankers);

        foreach (var banker in bankers)
        {
            if (booths || IsCovered(banker))
            {
                AddCustomers(banker, starts);
            }
        }

        return [.. starts];
    }

    /// <summary>The nearest tile on foot from any of the starts that lies in the open.</summary>
    private bool TryFindWayOut(List<Point3D> starts, out Point3D wayOut, out int stepsOut)
    {
        var seen = new HashSet<Point3D>(starts);
        var queue = new Queue<(Point3D At, int Steps)>();

        foreach (var start in starts)
        {
            queue.Enqueue((start, 0));
        }

        while (queue.TryDequeue(out var next))
        {
            if (!IsCovered(next.At) && !_courtyards.Contains(next.At))
            {
                var ground = Walk([next.At], int.MaxValue, p => !IsCovered(p), OpenGround);

                if (ground.Count >= OpenGround)
                {
                    wayOut = next.At;
                    stepsOut = next.Steps;
                    return true;
                }

                _courtyards.UnionWith(ground.Keys);
            }

            if (next.Steps >= MaxStepsOut)
            {
                continue;
            }

            for (var d = 0; d < 8; d++)
            {
                if (_rules.Step(next.At, (Direction)d, out var to) && !IsLocked(to) && seen.Add(to))
                {
                    queue.Enqueue((to, next.Steps + 1));
                }
            }
        }

        wayOut = default;
        stepsOut = 0;
        return false;
    }

    // The banker may be shut in by a counter. Then the way out starts at the other side of it.
    private void AddCustomers(Point3D banker, HashSet<Point3D> starts)
    {
        var covered = IsCovered(banker);
        var eyes = new Point3D(banker.X, banker.Y, banker.Z + EyeHeight);

        for (var x = banker.X - CounterRange; x <= banker.X + CounterRange; x++)
        {
            for (var y = banker.Y - CounterRange; y <= banker.Y + CounterRange; y++)
            {
                var p = new Point3D(x, y, banker.Z);

                if (_map.CanFit(p, 16, false, false) && !IsLocked(p) && IsCovered(p) == covered &&
                    _map.LineOfSight(eyes, new Point3D(x, y, banker.Z + EyeHeight)))
                {
                    starts.Add(p);
                }
            }
        }
    }

    /// <summary>
    /// The tiles one can walk to from here over tiles that pass, each with its number of steps. Stops at
    /// <paramref name="enough"/> tiles.
    /// </summary>
    private Dictionary<Point3D, int> Walk(
        List<Point3D> from, int maxSteps, System.Predicate<Point3D> passes, int enough = int.MaxValue
    )
    {
        var steps = new Dictionary<Point3D, int>();
        var queue = new Queue<Point3D>();

        foreach (var start in from)
        {
            steps[start] = 0;
            queue.Enqueue(start);
        }

        while (steps.Count < enough && queue.TryDequeue(out var at))
        {
            var next = steps[at] + 1;

            for (var d = 0; next <= maxSteps && d < 8; d++)
            {
                if (_rules.Step(at, (Direction)d, out var to) && !steps.ContainsKey(to) && passes(to))
                {
                    steps[to] = next;
                    queue.Enqueue(to);
                }
            }
        }

        return steps;
    }

    private bool IsCovered(Point3D p)
    {
        if (!_covered.TryGetValue(p, out var covered))
        {
            _covered[p] = covered = _rules.IsCovered(p);
        }

        return covered;
    }

    private bool IsLocked(Point3D p)
    {
        foreach (var door in _map.GetItemsAt<BaseDoor>(p))
        {
            if (door.Locked && System.Math.Abs(door.Z - p.Z) < EyeHeight)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a tile under a roof has more roof behind it: a gateway or a porch, not the eaves.</summary>
    private bool LeadsInside(Point3D p, Dictionary<Point3D, int> eaves)
    {
        for (var d = 0; d < 8; d++)
        {
            if (_rules.Step(p, (Direction)d, out var next) && IsCovered(next) && !eaves.ContainsKey(next))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// How good a tile is; less is better. Close to the way out, with something at its back, and where it can be seen: the
    /// client looks from the south-east, so a wall north or west of a barrel is behind it and one south or east hides it.
    /// </summary>
    private int Score(Point3D p, int steps)
    {
        if (_rules.Step(p, Direction.North, out _) && _rules.Step(p, Direction.West, out _))
        {
            steps += AgainstNothing;
        }

        return IsHidden(p) ? steps + HiddenFromView : steps;
    }

    private bool IsHidden(Point3D p)
    {
        for (var d = Direction.East; d <= Direction.South; d++)
        {
            if (!_rules.Step(p, d, out var next) || !_rules.Step(next, d, out _))
            {
                return true;
            }
        }

        return false;
    }

    private string NameOf(Point3D p)
    {
        var region = Region.Find(p, _map);
        return region.GetRegion<TownRegion>()?.Name ?? region.Name ?? "no town";
    }
}
