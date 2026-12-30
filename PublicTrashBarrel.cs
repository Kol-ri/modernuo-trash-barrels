using System;
using System.Collections.Generic;
using ModernUO.Serialization;

namespace Server.Items;

/// <summary>
/// A trash barrel for public places. What is dropped in is deleted at once, or after a countdown if
/// trashBarrels.emptyAfterSeconds is above 0. It looks like the barrel players place in their houses.
/// </summary>
[SerializationGenerator(0)]
public partial class PublicTrashBarrel : Container
{
    private const int FullAt = 50;
    private const int MessageHue = 0x3B2;

    // The barrels [TrashBarrels placed, so that the command never has to search the world for them.
    private static readonly List<PublicTrashBarrel> _placed = [];

    /// <summary>How long a barrel keeps what is dropped in. Zero: not at all.</summary>
    public static TimeSpan EmptyAfter { get; internal set; }

    /// <summary>The barrels [TrashBarrels placed, wherever they are now.</summary>
    public static IReadOnlyList<PublicTrashBarrel> Placed => _placed;

    /// <summary>The id of the spot [TrashBarrels placed this barrel for, or null if someone added it by hand.</summary>
    [SerializedIgnoreDupe]
    [SerializableField(0, setter: "internal", fieldChanged: nameof(OnSpotChanged))]
    [SerializedCommandProperty(AccessLevel.GameMaster, readOnly: true)]
    private string _spot;

    private TimerExecutionToken _emptyTimer;

    [Constructible]
    public PublicTrashBarrel() : base(0xE77)
    {
        Hue = 0x3B2;
        Movable = false;
    }

    public override int LabelNumber => 1041064; // a trash barrel

    public override int DefaultMaxWeight => 0; // A value of 0 signals unlimited weight

    public override bool IsDecoContainer => false;

    // The number of items is never checked: a bag that holds 125 counts as 126, more than any container takes.
    public override bool CheckHold(Mobile m, Item item, bool message, bool checkItems, int plusItems, int plusWeight) =>
        base.CheckHold(m, item, message, false, plusItems, plusWeight);

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (!base.OnDragDrop(from, dropped))
        {
            return false;
        }

        OnTrashAdded(from);
        return true;
    }

    public override bool OnDragDropInto(Mobile from, Item item, Point3D p)
    {
        if (!base.OnDragDropInto(from, item, p))
        {
            return false;
        }

        OnTrashAdded(from);
        return true;
    }

    // With a delay: dropped onto a pile of the same thing that is already in the barrel
    public override bool OnStackAttempt(Mobile from, Item stack, Item dropped)
    {
        if (!base.OnStackAttempt(from, stack, dropped))
        {
            return false;
        }

        OnTrashAdded(from);
        return true;
    }

    // With a delay: put into a bag that is already in the barrel
    public override void OnSubItemAdded(Item item)
    {
        base.OnSubItemAdded(item);

        if (EmptyAfter > TimeSpan.Zero)
        {
            StartCountdown();
        }
    }

    public override void OnAfterDelete()
    {
        base.OnAfterDelete();

        _emptyTimer.Cancel();
        _placed.Remove(this);
    }

    private void OnTrashAdded(Mobile from)
    {
        if (EmptyAfter <= TimeSpan.Zero)
        {
            DeleteContents();
            PublicOverheadMessage(MessageType.Regular, MessageHue, Utility.Random(1042891, 8));
        }
        else if (TotalItems >= FullAt)
        {
            Empty(501478); // The trash is full!  Emptying!
        }
        else
        {
            StartCountdown();

            var seconds = (int)EmptyAfter.TotalSeconds;

            if (seconds == 180)
            {
                SendLocalizedMessageTo(from, 1010442); // The item will be deleted in three minutes
            }
            else
            {
                SendMessageTo(from, MessageHue, $"The item will be deleted in {seconds} seconds.");
            }
        }
    }

    private void StartCountdown()
    {
        _emptyTimer.Cancel();
        Timer.StartTimer(EmptyAfter, OnCountdownOver, out _emptyTimer);
    }

    private void OnCountdownOver() => Empty(501479); // Emptying the trashcan!

    private void Empty(int message)
    {
        _emptyTimer.Cancel();

        if (Items.Count > 0)
        {
            PublicOverheadMessage(MessageType.Regular, MessageHue, message);
            DeleteContents();
        }
    }

    private void DeleteContents()
    {
        var items = Items;

        // Deleting one item can take others with it.
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (i < items.Count)
            {
                items[i].Delete();
            }
        }
    }

    private void OnSpotChanged(string oldValue, string newValue)
    {
        _placed.Remove(this);

        if (newValue != null)
        {
            _placed.Add(this);
        }
    }

    // After the whole world is there, because this can delete items.
    [AfterDeserialization(false)]
    private void AfterDeserialization()
    {
        if (Deleted)
        {
            return;
        }

        if (_spot != null)
        {
            _placed.Add(this);
        }

        if (Items.Count == 0)
        {
            return;
        }

        if (EmptyAfter > TimeSpan.Zero)
        {
            StartCountdown();
        }
        else
        {
            // Left from before the delay was switched off
            DeleteContents();
        }
    }
}
