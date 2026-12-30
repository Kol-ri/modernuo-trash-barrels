using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server.Engines.Spawners;
using Server.Json;
using Server.Movement;
using Server.TrashBarrels;
using Xunit;
using Command = Server.TrashBarrels.TrashBarrels;

namespace Server.Tests.TrashBarrels;

/// <summary>What TrashBarrels.json holds, and whether each spot is free on the client's own maps.</summary>
[Collection("Sequential UOContent Tests")]
public class TrashBarrelsDataTests
{
    private const string ClientFilesVariable = "MODERNUO_CLIENT_FILES";

    private static readonly List<TrashBarrelSpot> _spots = Command.Load();

    private static string DataPath(params string[] path) => Path.Combine([Core.BaseDirectory, "Data", .. path]);

    [Fact]
    public void EachSpot_HasAnIdAndATileOfItsOwn_OnAFacetWeKnow()
    {
        Assert.Equal(26, _spots.Count);
        Assert.Equal(_spots.Count, _spots.Select(s => s.Id).Distinct().Count());
        Assert.Equal(_spots.Count, _spots.Select(s => (s.Facet, s.Location.X, s.Location.Y)).Distinct().Count());
        Assert.All(_spots, s => Assert.False(string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Bank)));
        Assert.Equal(Command.FacetsWithData.Order(), _spots.Select(s => s.Facet).Distinct().Order());
    }

    [Fact]
    public void EachSpot_IsNearABanker_AndNotOnASpawnersTile()
    {
        var spawners = Directory.EnumerateFiles(DataPath("Spawns"), "*.json", SearchOption.AllDirectories)
            .SelectMany(f => JsonConfig.Deserialize<List<SpawnerDto>>(f, SpawnerJsonSerializer.Options))
            .ToList();
        var bankers = spawners.Where(d => d.EntryView.Any(e => e.SpawnedName is "Banker" or "Minter")).ToList();

        foreach (var spot in _spots)
        {
            Assert.DoesNotContain(spawners, d => d.Map.Name == spot.Facet && Distance(d.Location, spot.Location) == 0);
            Assert.True(
                bankers.Any(d => d.Map.Name == spot.Facet && Distance(d.Location, spot.Location) <= 40),
                $"{spot.Id} is far from every bank"
            );
        }
    }

    [Fact]
    public void NoSpot_IsAtATeleporter()
    {
        using var teleporters = JsonDocument.Parse(File.ReadAllText(DataPath("teleporters.json")));

        foreach (var end in teleporters.RootElement.EnumerateArray().SelectMany(t => new[] { t.GetProperty("src"), t.GetProperty("dst") }))
        {
            var facet = end.GetProperty("map").GetString();
            var loc = end.GetProperty("loc");
            var at = new Point3D(loc[0].GetInt32(), loc[1].GetInt32(), loc[2].GetInt32());

            Assert.DoesNotContain(_spots, s => s.Facet == facet && Distance(s.Location, at) <= 1);
        }
    }

    [SkippableFact]
    public void EachSpot_IsFreeOnTheClientsMaps_AndLeavesTheWayOpen()
    {
        var folders = ClientFolders();
        Skip.If(folders.Count == 0, $"No client files: set {ClientFilesVariable} to their folder");

        using var client = new ClientMaps(folders);
        var walker = new Mobile { Player = true, Body = 0x190 };

        try
        {
            foreach (var spot in _spots)
            {
                var map = client.Get(spot.Facet);
                var where = $"{spot.Id} at {spot.Location}";

                Assert.True(map.CanFit(spot.Location, 16, true), $"{where}: no room, or no ground at that height");

                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        foreach (var tile in map.Tiles.GetStaticTiles(spot.Location.X + dx, spot.Location.Y + dy))
                        {
                            var data = TileData.ItemTable[tile.ID];
                            Assert.False(data.Door, $"{where}: beside a door");
                            Assert.False(dx == 0 && dy == 0 && data.Bridge, $"{where}: on stairs");
                        }
                    }
                }

                AssertLeavesTheWayOpen(walker, map, spot.Location, where);
            }
        }
        finally
        {
            walker.Delete();
        }
    }

    /// <summary>
    /// All the tiles around the barrel that one can walk to must still connect, by straight steps close by. And where a way
    /// passes it there must be nothing beside the barrel, or room for two.
    /// </summary>
    private static void AssertLeavesTheWayOpen(Mobile walker, Map map, Point3D spot, string where)
    {
        var around = new List<Point3D>();

        for (var d = 0; d < 8; d++)
        {
            if (Step(walker, map, spot, (Direction)d, out var next))
            {
                around.Add(next);

                Assert.False(
                    d % 2 == 0 && !Step(walker, map, next, (Direction)d, out _),
                    $"{where}: leaves a way only one tile wide"
                );
            }
        }

        Assert.NotEmpty(around);
        var reached = new HashSet<Point3D> { around[0] };
        var queue = new Queue<Point3D>(reached);

        while (queue.TryDequeue(out var at))
        {
            for (var d = 0; d < 8; d += 2)
            {
                if (Step(walker, map, at, (Direction)d, out var next) && Distance(next, spot) is > 0 and <= 2 && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        Assert.True(around.All(reached.Contains), $"{where}: cuts a way off");
    }

    private static bool Step(Mobile walker, Map map, Point3D from, Direction d, out Point3D to)
    {
        int x = from.X, y = from.Y;
        Movement.Movement.Offset(d, ref x, ref y);
        var ok = Movement.Movement.Impl.CheckMovement(walker, map, from, d, out var z);
        to = new Point3D(x, y, z);
        return ok;
    }

    private static int Distance(Point3D a, Point3D b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary>
    /// The folder in the environment variable or, without it, those of the server this was built in (dataDirectories in its
    /// modernuo.json). None if they hold no map.
    /// </summary>
    private static List<string> ClientFolders()
    {
        var folders = new List<string>();

        if (Environment.GetEnvironmentVariable(ClientFilesVariable) is { Length: > 0 } folder)
        {
            folders.Add(folder);
        }
        else
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                var file = Path.Combine(dir.FullName, "Distribution", "Configuration", "modernuo.json");

                if (File.Exists(file))
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(file));

                    if (json.RootElement.TryGetProperty("dataDirectories", out var list))
                    {
                        folders.AddRange(list.EnumerateArray().Select(d => d.GetString()));
                    }

                    break;
                }
            }
        }

        var complete = folders.Any(f => File.Exists(Path.Combine(f, "tiledata.mul"))) &&
                       folders.Any(f => File.Exists(Path.Combine(f, "map1LegacyMUL.uop")) || File.Exists(Path.Combine(f, "map1.mul")));

        return complete ? folders : [];
    }

    /// <summary>The client's tile data and maps, in place of the made-up ones of the test host until disposed.</summary>
    private sealed class ClientMaps : IDisposable
    {
        private readonly List<string> _folders = [.. ServerConfiguration.DataDirectories];
        private readonly LandData[] _land = [.. TileData.LandTable];
        private readonly ItemData[] _items = [.. TileData.ItemTable];
        private readonly Dictionary<string, Map> _maps = [];

        public ClientMaps(List<string> folders)
        {
            ServerConfiguration.DataDirectories.Clear();
            folders.ForEach(f => ServerConfiguration.DataDirectories.Add(f));
            TileData.Load();
        }

        // Maps of our own: those of the test host hold its made-up ground, and what other tests put there.
        public Map Get(string facet)
        {
            if (!_maps.TryGetValue(facet, out var map))
            {
                var host = Map.Parse(facet);
                map = new Map(host.MapID, host.MapIndex, host.MapID, host.Width, host.Height, host.Season, facet, host.Rules);
                Assert.True(map.Tiles.MapFilesFingerprint != 0, $"The client has no map for {facet}");
                _maps[facet] = map;
            }

            return map;
        }

        public void Dispose()
        {
            ServerConfiguration.DataDirectories.Clear();
            _folders.ForEach(f => ServerConfiguration.DataDirectories.Add(f));
            TileData.Load();
            _land.CopyTo(TileData.LandTable, 0);
            _items.CopyTo(TileData.ItemTable, 0);
        }
    }
}
