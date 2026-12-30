using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Tests.Network;
using Server.TrashBarrels;
using Xunit;
using Command = Server.TrashBarrels.TrashBarrels;

namespace Server.Tests.TrashBarrels;

/// <summary>A barrel and a player on empty ground, with a clock of their own, and all of it cleared away afterwards.</summary>
public abstract class TrashBarrelsTestBase : IDisposable
{
    // Flat, empty ground on the test map
    protected static readonly Point3D Here = new(1500, 1500, 0);
    protected static readonly Point3D Beside = new(1510, 1500, 0);

    private readonly string[] _facets = Command.Facets;
    private readonly TimeSpan _emptyAfter = PublicTrashBarrel.EmptyAfter;
    private readonly HashSet<Serial> _before = World.Items.Keys.Concat(World.Mobiles.Keys).ToHashSet();
    private readonly List<NetState> _states = [];
    private readonly TimerWheelScope _clock = new(1000);

    protected TrashBarrelsTestBase()
    {
        // Whatever the server's own settings say
        Command.Facets = Command.FacetsWithData;
        PublicTrashBarrel.EmptyAfter = TimeSpan.Zero;
    }

    public void Dispose()
    {
        foreach (var ns in _states)
        {
            ns.Mobile?.NetState = null;
            ns.Mobile = null;
            ns.Dispose();
        }

        foreach (var item in World.Items.Values.Where(i => !_before.Contains(i.Serial)).ToList())
        {
            item.Delete();
        }

        foreach (var mobile in World.Mobiles.Values.Where(m => !_before.Contains(m.Serial)).ToList())
        {
            mobile.Delete();
        }

        Assert.Empty(PublicTrashBarrel.Placed);

        Command.Facets = _facets;
        PublicTrashBarrel.EmptyAfter = _emptyAfter;
        _clock.Dispose();
    }

    protected static void Delay(int seconds) => PublicTrashBarrel.EmptyAfter = TimeSpan.FromSeconds(seconds);

    protected static T PutDown<T>(T item, Point3D? at = null) where T : Item
    {
        item.MoveToWorld(at ?? Here, Map.Trammel);
        return item;
    }

    protected PlayerMobile NewPlayer(Point3D? at = null)
    {
        var pm = new PlayerMobile { Player = true };
        pm.RawStr = pm.RawDex = pm.RawInt = 90;
        pm.Hits = pm.HitsMax;
        pm.AddItem(new Backpack { Movable = false });
        pm.MoveToWorld(at ?? new Point3D(1501, 1500, 0), Map.Trammel);

        var ns = PacketTestUtilities.CreateTestNetState();
        _states.Add(ns);
        ns.Mobile = pm;
        pm.NetState = ns;
        return pm;
    }

    /// <summary>
    /// Picks an item up off the ground and lets it go, as the client's packets do: onto the target itself, or at a place in
    /// its open window.
    /// </summary>
    protected static bool Drag(PlayerMobile pm, Item item, Item onto, bool intoWindow)
    {
        if (item.Map != pm.Map)
        {
            item.MoveToWorld(pm.Location, pm.Map);
        }

        TimerWheelScope.RunFor(1000); // a player lifts only so many things a second
        pm.Lift(item, item.Amount, out var rejected, out var reason);
        Assert.False(rejected, $"{item.GetType().Name} can't be picked up: {reason}");
        return pm.Drop(onto, intoWindow ? new Point3D(60, 60, 0) : new Point3D(-1, -1, 0));
    }

    protected static Bag BagOf(int items)
    {
        var bag = new Bag();

        for (var i = 0; i < items; i++)
        {
            bag.AddItem(new Item(0x1BF2));
        }

        Assert.Equal(items, bag.TotalItems);
        return bag;
    }

    /// <summary>Whether what was sent since <paramref name="from"/> holds the number of a localized message in the range.</summary>
    protected static bool WasTold(PlayerMobile pm, int first, int last)
    {
        var sent = pm.NetState.SendBuffer.GetReadSpan();

        for (var i = 0; i + 4 <= sent.Length; i++)
        {
            var number = BinaryPrimitives.ReadInt32BigEndian(sent[i..]);

            if (number >= first && number <= last)
            {
                return true;
            }
        }

        return false;
    }

    protected static byte[] Save(Item item)
    {
        var writer = new BufferWriter(true);
        item.Serialize(writer);
        return writer.Buffer[..(int)writer.Position];
    }

    /// <summary>
    /// Saves the barrel and what is in it, takes them out of the world, and loads them again in the order a server does. The
    /// clock is a new one, so no timer from before is left.
    /// </summary>
    protected static PublicTrashBarrel Restart(PublicTrashBarrel barrel)
    {
        var contents = barrel.Items.ToList();
        var savedBarrel = Save(barrel);
        var saved = contents.Select(i => (i.Serial, Type: i.GetType(), Data: Save(i))).ToList();
        var serial = barrel.Serial;
        barrel.Delete();
        Assert.All(contents, i => Assert.True(i.Deleted));
        Timer.Init(Core.TickCount);

        var loaded = new PublicTrashBarrel(serial);
        World.AddEntity(loaded);
        var items = saved.Select(s => (Item)Activator.CreateInstance(s.Type, s.Serial)).ToList();
        items.ForEach(World.AddEntity);

        loaded.Deserialize(new BufferReader(savedBarrel));

        for (var i = 0; i < items.Count; i++)
        {
            items[i]!.Deserialize(new BufferReader(saved[i].Data));
        }

        loaded.UpdateTotals();
        return loaded;
    }

    protected static TrashBarrelSpot Spot(string id, Point3D at, string facet = "Trammel") => new(id, facet, at, id);

    protected static readonly List<TrashBarrelSpot> TwoSpots = [Spot("test-one", Here), Spot("test-two", Beside)];

    protected static PublicTrashBarrel BarrelOf(TrashBarrelSpot spot) =>
        PublicTrashBarrel.Placed.SingleOrDefault(b => b.Spot == spot.Id);
}
