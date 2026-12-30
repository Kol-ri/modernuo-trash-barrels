using System;
using System.Collections.Generic;
using System.Linq;
using Server.Commands;
using Server.Engines.Spawners;
using Server.Items;
using Server.TrashBarrels;
using Xunit;
using Command = Server.TrashBarrels.TrashBarrels;

namespace Server.Tests.TrashBarrels;

/// <summary>What [TrashBarrels does, and how it knows its own barrels.</summary>
[Collection("Sequential UOContent Tests")]
public class TrashBarrelsCommandTests : TrashBarrelsTestBase
{
    [Fact]
    public void Looking_ChangesNothing_AndPlacingTwiceAddsNothing()
    {
        Assert.Equal(new TrashBarrelCount(2, 0, 2, 0), Command.Count(TwoSpots, "Trammel"));
        Assert.Equal(new TrashBarrelCount(0, 0, 0, 0), Command.Count(TwoSpots, "Malas"));
        Assert.Empty(PublicTrashBarrel.Placed);

        Assert.Equal(2, Command.Place(TwoSpots));
        Assert.Equal(new TrashBarrelCount(2, 2, 0, 0), Command.Count(TwoSpots, "Trammel"));
        Assert.All(TwoSpots, s => Assert.Equal((s.Location, Map.Trammel), (BarrelOf(s).Location, BarrelOf(s).Map)));
        var serials = World.Items.Keys.ToHashSet();

        Assert.Equal(0, Command.Place(TwoSpots));
        Assert.True(serials.SetEquals(World.Items.Keys));
    }

    [Fact]
    public void ABarrelAddedByHand_IsNeitherCountedNorRemoved_AndBlocksItsOwnTile()
    {
        var elsewhere = PutDown(new PublicTrashBarrel(), new Point3D(1505, 1505, 0));
        var onTheSpot = PutDown(new PublicTrashBarrel(), Beside);
        var blocked = new List<string>();

        Assert.Equal(new TrashBarrelCount(2, 0, 1, 1), Command.Count(TwoSpots, "Trammel", blocked));
        Assert.Contains("another trash barrel", Assert.Single(blocked));

        Assert.Equal(1, Command.Place(TwoSpots));
        Assert.Equal(1, Command.Remove());
        Assert.Equal(0, Command.Remove());
        Assert.False(elsewhere.Deleted);
        Assert.False(onTheSpot.Deleted);
    }

    [Fact]
    public void ACopyOfOurs_IsNotOurs()
    {
        Command.Place(TwoSpots);
        Assert.True(Dupe.DoDupe(BarrelOf(TwoSpots[0]), 1));

        var copy = World.Items.Values.OfType<PublicTrashBarrel>().Single(b => b.Spot == null);
        Assert.Equal(2, Command.Remove());
        Assert.False(copy.Deleted);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(180)]
    public void AfterARestart_AndMovedByAGm_ABarrelIsStillOurs(int delay)
    {
        Delay(delay);
        Command.Place(TwoSpots);
        BarrelOf(TwoSpots[0]).MoveToWorld(new Point3D(1530, 1530, 0), Map.Malas);

        var loaded = Restart(BarrelOf(TwoSpots[0]));
        TimerWheelScope.RunFor(100);

        Assert.Equal(TwoSpots[0].Id, loaded.Spot);
        Assert.Same(loaded, BarrelOf(TwoSpots[0]));
        Assert.Equal(new TrashBarrelCount(2, 2, 0, 0), Command.Count(TwoSpots, "Trammel"));
        Assert.Equal(0, Command.Place(TwoSpots));

        Assert.Equal(2, Command.Remove());
        Assert.True(loaded.Deleted);
    }

    [Fact]
    public void OneDeletedByHand_ComesBackWithTheNextConfirm()
    {
        Command.Place(TwoSpots);
        BarrelOf(TwoSpots[1]).Delete();

        Assert.Equal(new TrashBarrelCount(2, 1, 1, 0), Command.Count(TwoSpots, "Trammel"));
        Assert.Equal(1, Command.Place(TwoSpots));
    }

    [Fact]
    public void ABlockedSpot_SaysWhy_AndIsSkipped()
    {
        PutDown(new Spawner(), Here);
        PutDown(new Teleporter(), Beside);
        List<TrashBarrelSpot> spots =
        [
            .. TwoSpots,
            Spot("test-in-the-air", new Point3D(1520, 1500, 40)),
            Spot("test-other-facet", Here, "Tokuno")
        ];
        Command.Facets = ["Trammel"];
        var blocked = new List<string>();

        Assert.Equal(new TrashBarrelCount(3, 0, 0, 3), Command.Count(spots, "Trammel", blocked));
        Assert.Contains("a spawner", blocked[0]);
        Assert.Contains("a teleporter", blocked[1]);
        Assert.Contains("no room", blocked[2]);
        Assert.Equal(0, Command.Place(spots));
    }

    [Fact]
    public void Remove_AlsoTakesOursFromAFacetNoLongerInTheSetting()
    {
        Command.Place(TwoSpots);
        Command.Facets = ["Malas"];

        Assert.Equal(2, Command.Remove());
    }

    [Theory]
    [InlineData("Trammel, Ilshenar, Malas, Tokuno, TerMur", "Trammel Ilshenar Malas Tokuno TerMur", "")]
    [InlineData(" malas,TRAMMEL,,Malas ", "Trammel Malas", "")]
    [InlineData("Felucca, Ilshenar, Atlantis, felucca", "Ilshenar", "Felucca Atlantis")]
    [InlineData("", "", "")]
    [InlineData(null, "", "")]
    public void AnUnknownFacetName_IsNamedOnce_AndSkipped(string setting, string facets, string unknown)
    {
        Assert.Equal(facets, string.Join(' ', Command.ParseFacets(setting, out var names)));
        Assert.Equal(unknown, string.Join(' ', names));
    }

    [Fact]
    public void TheCommandItself_ReportsPlacesAndRemoves_ForAdministratorsOnly()
    {
        Command.Configure();
        Assert.Equal(Command.FacetsWithData, Command.Facets);
        Assert.Equal(TimeSpan.Zero, PublicTrashBarrel.EmptyAfter);

        // The test map is no real one, so only some of the real spots are free there.
        var free = Command.Facets.Sum(f => Command.Count(Command.Load(), f).Missing);
        Assert.True(free > 0);

        var pm = NewPlayer();
        CommandSystem.Handle(pm, "[TrashBarrels confirm");
        Assert.Empty(PublicTrashBarrel.Placed);

        pm.AccessLevel = AccessLevel.Administrator;
        CommandSystem.Handle(pm, "[TrashBarrels");
        CommandSystem.Handle(pm, "[TrashBarrels nonsense");
        Assert.Empty(PublicTrashBarrel.Placed);

        CommandSystem.Handle(pm, "[TrashBarrels confirm");
        Assert.Equal(free, PublicTrashBarrel.Placed.Count);
        CommandSystem.Handle(pm, "[TrashBarrels confirm");
        Assert.Equal(free, PublicTrashBarrel.Placed.Count);

        CommandSystem.Handle(pm, "[TrashBarrels remove");
        Assert.Empty(PublicTrashBarrel.Placed);
    }
}
