using System;
using System.Collections.Generic;
using Server.Items;
using Server.Multis;

namespace Server.TrashBarrels;

/// <summary>
/// What makes a tile good for a barrel, on one map. The spots in TrashBarrels.json are tested against these rules, and
/// [TrashBarrels find looks for places that pass them. Changes nothing in the world.
/// </summary>
internal sealed class SpotRules
{
    private const int PersonHeight = 16;
    private const int GhostBody = 0x192;

    private readonly Map _map;
    private readonly Mobile _walker;

    public SpotRules(Map map)
    {
        _map = map;

        // Never added to the world. A ghost, because it walks through closed doors.
        _walker = new Mobile(Serial.Zero);
        _walker.DefaultMobileInit();
        _walker.Player = true;
        _walker.Body = GhostBody;
    }

    /// <summary>One step on foot, with doors open. Other mobiles are never in the way.</summary>
    public bool Step(Point3D from, Direction d, out Point3D to)
    {
        int x = from.X, y = from.Y;
        Movement.Movement.Offset(d, ref x, ref y);

        // Where a tile has more than one floor, movement takes the one nearest to the walker's own height.
        _walker.Z = from.Z;

        var ok = Movement.Movement.Impl.CheckMovement(_walker, _map, from, d, out var z);
        to = new Point3D(x, y, z);
        return ok;
    }

    /// <summary>Whether there is a roof, an upper floor or anything else overhead.</summary>
    public bool IsCovered(Point3D p)
    {
        foreach (var tile in _map.Tiles.GetStaticAndMultiTiles(p.X, p.Y))
        {
            if (tile.Z >= p.Z + PersonHeight && !TileData.ItemTable[tile.ID & TileData.MaxItemValue][TileFlag.Foliage])
            {
                return true;
            }
        }

        foreach (var item in _map.GetItemsAt(p))
        {
            if (item.Visible && item is not BaseMulti && item.Z >= p.Z + PersonHeight && !item.ItemData[TileFlag.Foliage])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Why a barrel can't stand here, or null if it can. A roof overhead is no reason: that can be the eaves, beside the door.
    /// </summary>
    public string WhyNot(Point3D p) =>
        TrashBarrels.WhyBlocked(p, _map)
        ?? (_map.CanFit(p, PersonHeight, true, false) ? null : "there is no room, or no ground at that height")
        ?? WhatIsThere(p)
        ?? WhyInTheWay(p);

    private string WhatIsThere(Point3D p)
    {
        foreach (var item in _map.GetItemsAt(p))
        {
            if (item is not BaseMulti)
            {
                return $"something is there ({item.GetType().Name})";
            }
        }

        foreach (var multi in _map.GetMultisInSector(p))
        {
            if (multi.Contains(p))
            {
                return $"it is on a {multi.GetType().Name}";
            }
        }

        foreach (var item in _map.GetItemsInRange(p, 1))
        {
            if (item is BaseDoor)
            {
                return "it is beside a door";
            }

            if (item is Teleporter or Moongate)
            {
                return "it is beside a teleporter";
            }
        }

        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                foreach (var tile in _map.Tiles.GetStaticAndMultiTiles(p.X + dx, p.Y + dy))
                {
                    var data = TileData.ItemTable[tile.ID & TileData.MaxItemValue];

                    if (data.Door)
                    {
                        return "it is beside a door";
                    }

                    if (dx == 0 && dy == 0 && data.Bridge)
                    {
                        return "it is on stairs";
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// All the tiles around the barrel that one can walk to must still connect, by straight steps close by. And where a way
    /// passes it there must be nothing beside the barrel, or room for two.
    /// </summary>
    private string WhyInTheWay(Point3D p)
    {
        var around = new List<Point3D>();

        for (var d = 0; d < 8; d++)
        {
            if (Step(p, (Direction)d, out var next))
            {
                around.Add(next);

                if (d % 2 == 0 && !Step(next, (Direction)d, out _))
                {
                    return "it leaves a way only one tile wide";
                }
            }
        }

        if (around.Count == 0)
        {
            return "nobody can get there";
        }

        var reached = new HashSet<Point3D> { around[0] };
        var queue = new Queue<Point3D>(reached);

        while (queue.TryDequeue(out var at))
        {
            for (var d = 0; d < 8; d += 2)
            {
                if (Step(at, (Direction)d, out var next) && Distance(next, p) is > 0 and <= 2 && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return around.TrueForAll(reached.Contains) ? null : "it cuts a way off";
    }

    /// <summary>The distance in tiles, whatever is in between. Heights don't count.</summary>
    public static int Distance(Point3D a, Point3D b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}
