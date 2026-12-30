using Server.Items;
using Xunit;

namespace Server.Tests.TrashBarrels;

/// <summary>What the barrel does with what is dropped in, at once and with a delay.</summary>
[Collection("Sequential UOContent Tests")]
public class PublicTrashBarrelTests : TrashBarrelsTestBase
{
    [Fact]
    public void LooksLikeTheHouseBarrel_AndNeitherMovesNorBreaks()
    {
        var barrel = PutDown(new PublicTrashBarrel());
        var house = new TrashBarrel();

        Assert.Equal((house.ItemID, house.Hue, house.LabelNumber), (barrel.ItemID, barrel.Hue, barrel.LabelNumber));
        Assert.False(barrel.Movable);
        Assert.Equal(0, barrel.MaxWeight);

        // What an axe looks for in its target
        Assert.False(barrel is IChoppable or ICarvable);
        Assert.False(barrel.GetType().IsDefined(typeof(FurnitureAttribute), true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AtOnce_WhatIsDroppedIsGone_WithALineOverhead(bool intoWindow)
    {
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();
        var item = PutDown(new Dagger());

        Assert.True(Drag(pm, item, barrel, intoWindow));

        Assert.True(item.Deleted);
        Assert.Empty(barrel.Items);
        Assert.Equal(0, barrel.TotalItems);
        Assert.False(barrel.Deleted);
        Assert.Null(pm.Holding);
        Assert.True(WasTold(pm, 1042891, 1042898));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AtOnce_AStackIsGoneWhole(bool intoWindow)
    {
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();
        var gold = PutDown(new Gold(60000)); // 1200 stones

        Assert.True(Drag(pm, gold, barrel, intoWindow));
        Assert.True(gold.Deleted);
        Assert.Empty(barrel.Items);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(180, false)]
    [InlineData(180, true)]
    public void ABagOf125_IsTaken_ThoughTheOtherTwoRefuseIt(int delay, bool intoWindow)
    {
        Delay(delay);
        var pm = NewPlayer();
        var bag = PutDown(BagOf(125));

        Assert.False(Drag(pm, bag, PutDown(new TrashBarrel()), intoWindow));
        Assert.False(Drag(pm, bag, PutDown(new TrashChest()), intoWindow));
        Assert.False(bag.Deleted);
        Assert.Equal(125, bag.TotalItems);

        // With a delay the barrel is full at that, and empties at once too.
        var barrel = PutDown(new PublicTrashBarrel());
        Assert.True(Drag(pm, bag, barrel, intoWindow));
        Assert.True(bag.Deleted);
        Assert.Empty(barrel.Items);
        Assert.Equal(delay > 0, WasTold(pm, 1010442, 1010442) || WasTold(pm, 501478, 501478));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithADelay_TheCountdownRestartsWithEachItem(bool intoWindow)
    {
        Delay(180);
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();
        var first = PutDown(new Dagger());
        var second = PutDown(new Bandage());

        Assert.True(Drag(pm, first, barrel, intoWindow));
        Assert.False(first.Deleted);
        Assert.Same(barrel, first.Parent);
        Assert.True(WasTold(pm, 1010442, 1010442)); // The item will be deleted in three minutes

        TimerWheelScope.RunFor(120_000);
        Assert.True(Drag(pm, second, barrel, intoWindow));

        TimerWheelScope.RunFor(170_000);
        Assert.False(first.Deleted);
        Assert.False(second.Deleted);
        Assert.False(WasTold(pm, 501479, 501479));

        TimerWheelScope.RunFor(12_000);
        Assert.True(first.Deleted);
        Assert.True(second.Deleted);
        Assert.Empty(barrel.Items);
        Assert.True(WasTold(pm, 501479, 501479)); // Emptying the trashcan!
    }

    [Fact]
    public void WithADelay_DroppingOntoAPileOrIntoABagInside_AlsoRestartsTheCountdown()
    {
        Delay(60);
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();
        var gold = PutDown(new Gold(100));
        var bag = PutDown(new Bag());
        Assert.True(Drag(pm, bag, barrel, false));
        Assert.True(Drag(pm, gold, barrel, false));

        TimerWheelScope.RunFor(50_000);
        var more = PutDown(new Gold(50));
        Assert.True(Drag(pm, more, gold, false));
        Assert.True(more.Deleted);
        Assert.Equal(150, gold.Amount);

        TimerWheelScope.RunFor(50_000);
        Assert.False(gold.Deleted);
        var dagger = PutDown(new Dagger());
        Assert.True(Drag(pm, dagger, bag, false));
        Assert.Same(bag, dagger.Parent);

        TimerWheelScope.RunFor(50_000);
        Assert.False(gold.Deleted);

        TimerWheelScope.RunFor(12_000);
        Assert.True(gold.Deleted);
        Assert.True(bag.Deleted);
        Assert.True(dagger.Deleted);
    }

    [Fact]
    public void WithADelay_TheFiftiethItemEmptiesItAtOnce()
    {
        Delay(180);
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();

        Assert.True(Drag(pm, BagOf(48), barrel, false));
        Assert.Equal(49, barrel.TotalItems);

        Assert.True(Drag(pm, new Dagger(), barrel, false));
        Assert.Empty(barrel.Items);
        Assert.True(WasTold(pm, 501478, 501478)); // The trash is full!  Emptying!
    }

    [Fact]
    public void WithADelay_AnyoneCanTakeThingsOutUntilThen()
    {
        Delay(180);
        var barrel = PutDown(new PublicTrashBarrel());
        var dagger = new Dagger();
        Assert.True(Drag(NewPlayer(), dagger, barrel, false));

        var other = NewPlayer(new Point3D(1500, 1501, 0));
        Assert.True(Drag(other, dagger, other.Backpack, false));
        Assert.Same(other.Backpack, dagger.Parent);

        TimerWheelScope.RunFor(200_000);
        Assert.False(dagger.Deleted);
    }

    // ---- Saving and loading ----

    [Fact]
    public void AfterARestart_TheCountdownStartsAgain()
    {
        Delay(60);
        var barrel = PutDown(new PublicTrashBarrel());
        Assert.True(Drag(NewPlayer(), new Dagger(), barrel, false));
        TimerWheelScope.RunFor(50_000);

        barrel = Restart(barrel);
        var dagger = Assert.Single(barrel.Items);
        Assert.IsType<Dagger>(dagger);
        Assert.Null(barrel.Spot);
        Assert.Equal((Here, Map.Trammel, false), (barrel.Location, barrel.Map, barrel.Movable));

        TimerWheelScope.RunFor(50_000);
        Assert.False(dagger.Deleted);
        TimerWheelScope.RunFor(12_000);
        Assert.True(dagger.Deleted);
        Assert.Empty(barrel.Items);
    }

    [Fact]
    public void AfterARestart_AtOnceStillWorks_AndWhatADelayLeftIsCleared()
    {
        Delay(60);
        var barrel = PutDown(new PublicTrashBarrel());
        var pm = NewPlayer();
        Assert.True(Drag(pm, new Dagger(), barrel, false));

        Delay(0);
        barrel = Restart(barrel);
        TimerWheelScope.RunFor(100);
        Assert.Empty(barrel.Items);

        barrel = Restart(barrel); // and an empty one
        TimerWheelScope.RunFor(100);
        var item = new Dagger();
        Assert.True(Drag(pm, item, barrel, true));
        Assert.True(item.Deleted);
    }
}
