// =====================================================================================
//  TrashBarrels / TrashBarrels.cs
//
//  [TrashBarrels           (Administrator)  Reports, per facet, what is there and what is missing.
//  [TrashBarrels confirm   Places what is missing. Running it again adds nothing.
//  [TrashBarrels remove    Removes the barrels the command placed, and no others.
//
//  THE DATA: Data/TrashBarrels.json, one spot per bank. Each spot has a fixed id, which the barrel
//  placed for it keeps in the world save. That is how the command knows its own, also after a
//  restart or when a GM has moved one. A barrel from [add PublicTrashBarrel has no id.
//
//  THE FACETS: the setting trashBarrels.facets. Nothing is placed or reported on any other facet.
//  "remove" takes ours away from every facet, so that a facet can leave the setting.
//
//  See README.md.
// =====================================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;
using Server.Engines.Spawners;
using Server.Items;
using Server.Json;
using Server.Logging;
using Server.Multis;

namespace Server.TrashBarrels;

/// <summary>A place for one barrel. The id is in the world save: never change or reuse one.</summary>
public sealed record TrashBarrelSpot(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("facet")] string Facet,
    [property: JsonPropertyName("location")] Point3D Location,
    [property: JsonPropertyName("bank")] string Bank
);

/// <summary>How many of a facet's barrels are planned, there, missing and blocked.</summary>
public readonly record struct TrashBarrelCount(int Planned, int Present, int Missing, int Blocked);

public enum TrashBarrelState
{
    Present,
    Missing,
    Blocked
}

public static class TrashBarrels
{
    private const string FacetsSetting = "trashBarrels.facets";
    private const string EmptyAfterSetting = "trashBarrels.emptyAfterSeconds";
    private const int MaxEmptyAfterSeconds = 24 * 60 * 60;
    private const int PersonHeight = 16;

    private static readonly ILogger logger = LogFactory.GetLogger(typeof(TrashBarrels));

    /// <summary>The facets there are spots for.</summary>
    public static readonly string[] FacetsWithData = ["Trammel", "Ilshenar", "Malas", "Tokuno", "TerMur"];

    /// <summary>The facets in the setting that there are spots for.</summary>
    public static string[] Facets { get; internal set; } = FacetsWithData;

    public static string DataFile => Path.Combine(Core.BaseDirectory, "Data", "TrashBarrels.json");

    public static void Configure()
    {
        var seconds = ServerConfiguration.GetSetting(EmptyAfterSetting, 0);
        PublicTrashBarrel.EmptyAfter = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, MaxEmptyAfterSeconds));

        Facets = ParseFacets(
            ServerConfiguration.GetSetting(FacetsSetting, string.Join(", ", FacetsWithData)),
            out var unknown
        );

        foreach (var name in unknown)
        {
            logger.Warning(
                "{Setting}: there are no trash barrel spots for \"{Facet}\", so it is skipped. Known are {Known}.",
                FacetsSetting,
                name,
                string.Join(", ", FacetsWithData)
            );
        }

        CommandSystem.Register("TrashBarrels", AccessLevel.Administrator, TrashBarrels_OnCommand);
    }

    /// <summary>Reads a list of facets, separated by commas. Each comes once, in the order of <see cref="FacetsWithData"/>.</summary>
    internal static string[] ParseFacets(string setting, out List<string> unknown)
    {
        unknown = [];
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in (setting ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (wanted.Add(name) && !Array.Exists(FacetsWithData, f => f.InsensitiveEquals(name)))
            {
                unknown.Add(name);
            }
        }

        return Array.FindAll(FacetsWithData, wanted.Contains);
    }

    [Usage("TrashBarrels [confirm | remove]")]
    [Description("Public trash barrels beside the banks. Without an argument it only reports; 'confirm' places what is missing, 'remove' takes away what it placed.")]
    private static void TrashBarrels_OnCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        var argument = e.Length > 0 ? e.GetString(0) : "";

        if (argument.InsensitiveEquals("confirm"))
        {
            var spots = Load();
            var placed = Place(spots);

            Report(from, spots);
            from.SendMessage(66, $"Placed {placed} trash barrels. [save to keep them.");
            return;
        }

        if (argument.InsensitiveEquals("remove"))
        {
            from.SendMessage(66, $"Removed {Remove()} trash barrels. [save to keep it that way.");
            return;
        }

        if (argument.Length > 0)
        {
            from.SendMessage(33, "Usage: [TrashBarrels, [TrashBarrels confirm or [TrashBarrels remove.");
            return;
        }

        Report(from, Load());
        from.SendMessage("Run [TrashBarrels confirm to place what is missing.");
    }

    private static void Report(Mobile from, List<TrashBarrelSpot> spots)
    {
        if (spots.Count == 0)
        {
            from.SendMessage(33, $"No spots found. Is {DataFile} there?");
            return;
        }

        if (Facets.Length == 0)
        {
            from.SendMessage(33, $"The setting {FacetsSetting} names no facet there are spots for.");
            return;
        }

        var blocked = new List<string>();

        foreach (var facet in Facets)
        {
            var count = Count(spots, facet, blocked);

            from.SendMessage(
                $"{facet}: {count.Planned} planned, {count.Present} present, {count.Missing} missing, {count.Blocked} blocked."
            );
        }

        foreach (var line in blocked)
        {
            from.SendMessage(33, line);
        }
    }

    public static List<TrashBarrelSpot> Load() => JsonConfig.Deserialize<List<TrashBarrelSpot>>(DataFile) ?? [];

    /// <summary>
    /// Counts what is there of one facet's spots. Changes nothing. Each blocked spot is described in <paramref name="blocked"/>.
    /// </summary>
    public static TrashBarrelCount Count(List<TrashBarrelSpot> spots, string facet, List<string> blocked = null)
    {
        var known = PlacedIds();
        int planned = 0, present = 0, missing = 0, blockedCount = 0;

        foreach (var spot in spots)
        {
            if (!spot.Facet.InsensitiveEquals(facet))
            {
                continue;
            }

            planned++;

            switch (StateOf(spot, known, out var reason))
            {
                case TrashBarrelState.Present:
                    {
                        present++;
                        break;
                    }
                case TrashBarrelState.Missing:
                    {
                        missing++;
                        break;
                    }
                default:
                    {
                        blockedCount++;
                        blocked?.Add($"  Blocked: {spot.Bank} at {spot.Location} [{spot.Facet}]: {reason}");
                        break;
                    }
            }
        }

        return new TrashBarrelCount(planned, present, missing, blockedCount);
    }

    /// <summary>Places the barrels that are missing and not blocked. Returns how many.</summary>
    public static int Place(List<TrashBarrelSpot> spots)
    {
        var known = PlacedIds();
        var placed = 0;

        foreach (var spot in spots)
        {
            if (StateOf(spot, known, out _) == TrashBarrelState.Missing)
            {
                var barrel = new PublicTrashBarrel { Spot = spot.Id };
                barrel.MoveToWorld(spot.Location, Map.Parse(spot.Facet));
                known.Add(spot.Id);
                placed++;
            }
        }

        return placed;
    }

    /// <summary>Deletes the barrels <see cref="Place"/> placed, on every facet and wherever they are now. Returns how many.</summary>
    public static int Remove()
    {
        var barrels = new List<PublicTrashBarrel>(PublicTrashBarrel.Placed);

        foreach (var barrel in barrels)
        {
            barrel.Delete();
        }

        return barrels.Count;
    }

    private static HashSet<string> PlacedIds()
    {
        var ids = new HashSet<string>();

        foreach (var barrel in PublicTrashBarrel.Placed)
        {
            ids.Add(barrel.Spot);
        }

        return ids;
    }

    private static TrashBarrelState StateOf(TrashBarrelSpot spot, HashSet<string> known, out string reason)
    {
        if (known.Contains(spot.Id))
        {
            reason = null;
            return TrashBarrelState.Present;
        }

        reason = Array.Exists(Facets, f => f.InsensitiveEquals(spot.Facet))
            ? WhyBlocked(spot.Location, Map.Parse(spot.Facet))
            : $"nothing is placed on this facet (see {FacetsSetting})";

        return reason == null ? TrashBarrelState.Missing : TrashBarrelState.Blocked;
    }

    private static string WhyBlocked(Point3D location, Map map)
    {
        if (map == null || map == Map.Internal)
        {
            return "this server does not have the facet";
        }

        foreach (var item in map.GetItemsAt(location))
        {
            var what = item switch
            {
                PublicTrashBarrel      => "another trash barrel",
                BaseSpawner            => "a spawner",
                Teleporter or Moongate => "a teleporter",
                _                      => null
            };

            if (what != null)
            {
                return $"{what} is there ({item.Serial})";
            }
        }

        if (BaseHouse.FindHouseAt(location, map, PersonHeight) != null)
        {
            return "a house stands there";
        }

        return map.CanFit(location, PersonHeight, checkMobiles: false) ? null : "there is no room, or no ground at that height";
    }
}
