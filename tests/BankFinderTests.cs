using System.Collections.Generic;
using System.Linq;
using Server.Commands;
using Server.Engines.ConPVP;
using Server.Items;
using Server.Mobiles;
using Server.Tests.Terrain;
using Server.TrashBarrels;
using Xunit;
using Command = Server.TrashBarrels.TrashBarrels;

namespace Server.Tests.TrashBarrels;

/// <summary>[TrashBarrels find: which bankers make a bank, and where its barrel goes.</summary>
[Collection("Sequential UOContent Tests")]
public class BankFinderTests : TrashBarrelsTestBase
{
    // The middle of a bank's floor. Its walls stand 4 tiles away, and the door is in the south wall.
    private static readonly Point3D _bank = new(1600, 1600, 0);
    private static readonly Point3D _door = new(1600, 1604, 0);

    private static Mobile NewBanker(Point3D at, Banker banker = null)
    {
        banker ??= new Banker();
        banker.MoveToWorld(at, Map.Trammel);
        return banker;
    }

    /// <summary>Four walls with a door in the south one, and a banker inside.</summary>
    private static void BuildBank(Point3D? at = null, bool roof = true, bool door = true)
    {
        var middle = at ?? _bank;

        for (var x = -4; x <= 4; x++)
        {
            for (var y = -4; y <= 4; y++)
            {
                var p = new Point3D(middle.X + x, middle.Y + y, middle.Z);

                if ((x is -4 or 4 || y is -4 or 4) && !(door && x == 0 && y == 4))
                {
                    PutDown(new Static(TestTiles.Wall), p);
                }

                if (roof)
                {
                    PutDown(new Static(TestTiles.Roof), new Point3D(p.X, p.Y, p.Z + 20));
                }
            }
        }

        NewBanker(middle);
    }

    private static FoundBank OnlyBank() => Assert.Single(BankFinder.Find(Map.Trammel));

    [Fact]
    public void BankersCloseTogether_AreOneBank_AlsoThroughOneInBetween()
    {
        List<Point3D> bankers =
        [
            new(100, 100, 0), new(116, 100, 0), new(132, 100, 20), // a chain, the last one upstairs
            new(149, 100, 0),                                      // 17 further on
            new(100, 300, 0)
        ];

        var groups = BankFinder.Group(bankers);

        Assert.Equal([3, 1, 1], groups.Select(g => g.Count));
        Assert.Equal(bankers.Count, groups.SelectMany(g => g).Distinct().Count());
        Assert.Empty(BankFinder.Group([]));
    }

    [Fact]
    public void OnlyThoseWhoKeepABank_Count()
    {
        NewBanker(new Point3D(1500, 1500, 0), new Minter());
        NewBanker(new Point3D(1550, 1500, 0), new GypsyBanker());
        NewBanker(new Point3D(1600, 1500, 0), new TournamentRegistrar());

        Assert.Equal(new Point3D(1500, 1500, 0), OnlyBank().Banker);
    }

    [Fact]
    public void TheSpot_IsOutside_AFewStepsFromTheDoor_AndPassesEveryRule()
    {
        BuildBank();

        var bank = OnlyBank();
        var spot = Assert.NotNull(bank.Spot);

        Assert.Null(bank.Reason);
        Assert.True(spot.Y > _door.Y, $"{spot} is not on the side of the door");
        Assert.InRange(SpotRules.Distance(spot, _door), 2, 12);
        Assert.Null(new SpotRules(Map.Trammel).WhyNot(spot));
        Assert.Empty(PublicTrashBarrel.Placed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABankNobodyCanWalkOutOf_IsLeftOut(bool roof)
    {
        BuildBank(roof: roof, door: false);

        var bank = OnlyBank();

        Assert.Null(bank.Spot);
        Assert.False(bank.HasBarrel);
        Assert.Contains("no way", bank.Reason);
        Assert.Equal(0, Command.PlaceFound([bank], Map.Trammel));
        Assert.Empty(PublicTrashBarrel.Placed);
    }

    [Fact]
    public void ABankBehindALockedDoor_IsLeftOut()
    {
        BuildBank();
        PutDown(new MetalDoor(DoorFacing.WestCW) { Locked = true }, _door);

        Assert.Null(OnlyBank().Spot);
    }

    /// <summary>
    /// An alley at the south door, two tiles wide and longer than the search goes: a barrel would leave a way of one tile
    /// anywhere in it.
    /// </summary>
    private static void BuildAlley()
    {
        for (var y = 1; y <= 16; y++)
        {
            PutDown(new Static(TestTiles.Wall), new Point3D(_door.X - 1, _door.Y + y, 0));
            PutDown(new Static(TestTiles.Wall), new Point3D(_door.X + 2, _door.Y + y, 0));
        }
    }

    [Fact]
    public void ABankWithNoGoodTileNearItsDoor_IsLeftOut()
    {
        BuildBank();
        BuildAlley();

        var bank = OnlyBank();

        Assert.Null(bank.Spot);
        Assert.Contains("no good tile", bank.Reason);
    }

    private const int BankSign = 0xC0B;
    private const int TheatreSign = 0xC0D;
    private static readonly Point3D _bySouthDoor = new(1602, 1605, 0);

    /// <summary>A bank with a second door, in the north wall, and its banker close to that one.</summary>
    private static void BuildBankWithTwoDoors()
    {
        BuildBank();
        var north = new Point3D(_bank.X, _bank.Y - 4, 0);

        foreach (var item in World.Items.Values.Where(i => i.Location == north && i.ItemID == TestTiles.Wall).ToList())
        {
            item.Delete();
        }

        World.Mobiles.Values.OfType<Banker>().Single(b => b.Location == _bank).Location = new Point3D(_bank.X, _bank.Y - 2, 0);
    }

    private static void AssertSide(bool south, bool bySign)
    {
        var bank = OnlyBank();
        var spot = Assert.NotNull(bank.Spot);

        // North of the bank the building would hide a barrel, so there it goes round the corner.
        var northDoor = new Point3D(_bank.X, _bank.Y - 4, 0);
        Assert.True(
            south == SpotRules.Distance(spot, _door) < SpotRules.Distance(spot, northDoor),
            $"{spot} is at the wrong door"
        );
        Assert.Equal(bySign, bank.BySign);
        Assert.Null(new SpotRules(Map.Trammel).WhyNot(spot));
    }

    [Fact]
    public void WithoutASign_TheNearestDoorIsTheWayOut()
    {
        BuildBankWithTwoDoors();

        AssertSide(south: false, bySign: false);
    }

    [Theory]
    [InlineData(BankSign)]
    [InlineData(BankSign + 1)]
    public void OfTwoDoors_TheOneWithTheBankSignComesFirst(int sign)
    {
        BuildBankWithTwoDoors();
        PutDown(new Static(sign), _bySouthDoor);

        AssertSide(south: true, bySign: true);

        Assert.Equal(1, Command.PlaceFound(BankFinder.Find(Map.Trammel), Map.Trammel));
        Assert.True(OnlyBank().HasBarrel);
    }

    [Fact]
    public void ASignThatIsPartOfTheMap_CountsToo()
    {
        BuildBankWithTwoDoors();
        using var terrain = TestTerrain.Scope();
        TestTerrain.AddStatic(_bySouthDoor.X, _bySouthDoor.Y, BankSign, 0);

        AssertSide(south: true, bySign: true);
    }

    [Theory]
    [InlineData(TheatreSign, 0, 0)] // another kind of shop
    [InlineData(BankSign, 0, 20)]   // no door near it
    [InlineData(BankSign, 0, -10)]  // by the nearest door
    public void OtherSigns_ChangeNothing(int sign, int dx, int dy)
    {
        BuildBankWithTwoDoors();
        PutDown(new Static(sign), new Point3D(_bySouthDoor.X + dx, _bySouthDoor.Y + dy, 0));

        AssertSide(south: false, bySign: false);
    }

    [Fact]
    public void ASignWhereNoSpotPasses_LeavesTheNearestDoor()
    {
        BuildBankWithTwoDoors();
        PutDown(new Static(BankSign), _bySouthDoor);
        BuildAlley();

        AssertSide(south: false, bySign: false);
    }

    [Fact]
    public void ABankWithABarrelCloseBy_IsSkipped_AlsoOneAddedByHand()
    {
        BuildBank();
        var byHand = PutDown(new PublicTrashBarrel(), new Point3D(_door.X + 15, _door.Y + 10, 0));

        Assert.True(OnlyBank().HasBarrel);
        Assert.Null(OnlyBank().Spot);

        byHand.MoveToWorld(new Point3D(_door.X + 60, _door.Y + 60, 0), Map.Trammel);
        Assert.NotNull(OnlyBank().Spot);
    }

    [Fact]
    public void Confirm_PlacesWhatTheReportSaid_AndTwiceAddsNothing()
    {
        BuildBank();
        var pm = NewPlayer();

        CommandSystem.Handle(pm, "[TrashBarrels find Trammel confirm");
        Assert.Empty(PublicTrashBarrel.Placed); // not for players

        pm.AccessLevel = AccessLevel.Administrator;
        CommandSystem.Handle(pm, "[TrashBarrels find");
        CommandSystem.Handle(pm, "[TrashBarrels find Atlantis confirm");
        CommandSystem.Handle(pm, "[TrashBarrels find Trammel");
        Assert.Empty(PublicTrashBarrel.Placed);
        var spot = OnlyBank().Spot;

        Command.Facets = []; // the setting is for the planned spots only
        CommandSystem.Handle(pm, "[TrashBarrels find trammel CONFIRM");
        var barrel = Assert.Single(PublicTrashBarrel.Placed);
        Assert.Equal((spot, Map.Trammel), (barrel.Location, barrel.Map));

        CommandSystem.Handle(pm, "[TrashBarrels find Trammel confirm");
        Assert.Single(PublicTrashBarrel.Placed);
    }

    [Fact]
    public void ABankKeepsTheSpotItHadInTheReport_WhileThatIsGood()
    {
        BuildBank();
        var other = new Point3D(_door.X + 9, _door.Y + 5, 0);
        List<FoundBank> earlier = [new("", _bank, other, 9, false, null)];

        Assert.Equal(other, Assert.Single(BankFinder.Find(Map.Trammel, earlier)).Spot);

        PutDown(new Static(TestTiles.Plain), other);
        Assert.NotEqual(other, Assert.Single(BankFinder.Find(Map.Trammel, earlier)).Spot);
    }

    [Fact]
    public void FoundBarrels_AreNoPlannedSpots_AndRemoveTakesThemToo()
    {
        BuildBank();
        Assert.Equal(1, Command.PlaceFound(BankFinder.Find(Map.Trammel), Map.Trammel));

        Assert.Equal(new TrashBarrelCount(2, 0, 2, 0), Command.Count(TwoSpots, "Trammel"));
        Assert.Equal(1, Command.CountFound());

        Command.Place(TwoSpots);
        Assert.Equal(1, Command.CountFound());
        Assert.Equal(3, Command.Remove());
        Assert.Equal(0, Command.CountFound());
    }

    [Fact]
    public void AfterARestart_AFoundBarrelIsStillOurs()
    {
        BuildBank();
        Command.PlaceFound(BankFinder.Find(Map.Trammel), Map.Trammel);
        var barrel = Assert.Single(PublicTrashBarrel.Placed);
        var id = barrel.Spot;

        var loaded = Restart(barrel);
        TimerWheelScope.RunFor(100);

        Assert.StartsWith("found:Trammel:", id);
        Assert.Equal(id, loaded.Spot);
        Assert.Equal(1, Command.CountFound());
        Assert.True(OnlyBank().HasBarrel);
        Assert.Equal(1, Command.Remove());
    }

    [Theory]
    [InlineData("felucca", "Felucca")]
    [InlineData("TERMUR", "TerMur")]
    [InlineData("Atlantis", null)]
    [InlineData("Internal", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    public void AFacet_IsKnownByItsName(string name, string facet) => Assert.Equal(facet, Command.FindFacet(name)?.Name);
}
