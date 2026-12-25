using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using EFT;
using EFT.Game.Spawning;
using Liquidwarp.Infil.Spawn;
using Liquidwarp.Infil.Patches;
using NUnit.Framework;

namespace Liquidwarp.Infil.Tests;

public sealed class ServerLocationsTests
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task LateReplyCannotReopenPickerOrDismissAnotherRequest(bool replaced, bool failed)
    {
        var pending = new TaskCompletionSource<SpawnLocation>();
        object cover = null;
        int shows = 0, closes = 0;
        var request = LocationScreenAdvance.LoadPicker(() => cover = new object(), () => cover,
            () => { closes++; cover = null; }, () => pending.Task, _ => { shows++; return "fallback"; });
        Assert.That(cover, Is.Not.Null);
        Assert.That(request.IsCompleted, Is.False);

        var replacement = replaced ? new object() : null;
        cover = replacement;
        if (failed) pending.SetException(new IOException("Late response"));
        else pending.SetResult(new SpawnLocation("Woods", []));

        Assert.That(await request, Is.Null, "A stale response must not advance to default spawns.");
        Assert.That(shows, Is.Zero);
        Assert.That(closes, Is.Zero);
        Assert.That(cover, Is.SameAs(replacement));
    }

    [Test]
    public async Task CurrentReplyShowsPickerBeforeClosingItsOwnCover()
    {
        object cover = null;
        var location = new SpawnLocation("Woods", []);
        var pending = new TaskCompletionSource<SpawnLocation>();
        var events = new List<string>();
        var request = LocationScreenAdvance.LoadPicker(() => cover = new object(), () => cover,
            () => events.Add("close"), () => pending.Task, data => { events.Add(data.Id); return null; });
        pending.SetResult(location);
        Assert.That(await request, Is.Null);
        Assert.That(events, Is.EqualTo(new[] { "Woods", "close" }));
    }

    [Test]
    public void ExtractUsesTheServerKeyAndDeserializesOnlyTheSelectedLocation()
    {
        const string json = """
            {
              "locations": { "requested": { "Id": "outside-data" } },
              "data": {
                "locations": {
                  "other": {
                    "Id": "requested", "SpawnPointParams": "invalid in an unrelated map",
                    "nested": [{ "requested": { "Id": "nested" } }]
                  },
                  "requested": {
                    "_Id": "backend-id", "Id": "map-variant",
                    "SpawnPointParams": [{
                      "Id": "gate", "Position": { "x": -12.5, "y": 2, "z": 45 },
                      "Categories": ["Player", "Coop"], "Sides": ["Usec", "Savage"],
                      "ColliderParams": { "_parent": "SpawnSphereParams", "_props": { "Radius": 20 } }
                    }]
                  }
                }
              }
            }
            """;

        var location = ServerLocations.Extract(json, "requested");

        Assert.That(location.Id, Is.EqualTo("map-variant"));
        var point = location.SpawnPointParams.Single();
        Assert.That(point.Id, Is.EqualTo("gate"));
        Assert.That((point.Position.Value.X, point.Position.Value.Y, point.Position.Value.Z), Is.EqualTo((-12.5f, 2f, 45f)));
        Assert.That(point.Categories, Is.EqualTo(ESpawnCategoryMask.Player | ESpawnCategoryMask.Coop));
        Assert.That(point.Sides, Is.EqualTo(EPlayerSideMask.Usec | EPlayerSideMask.Savage));
    }

    [TestCase("""{"locations":{"wanted":{"Id":"outside-data"}}}""")]
    [TestCase("""{"data":{"subobject":{"locations":{"wanted":{"Id":"nested"}}}}}""")]
    [TestCase("""{"data":{"locations":{}}}""")]
    [TestCase("""{"data":{"locations":{"other":{"Id":"wanted"}}}}""")]
    public void AbsentLocationReturnsNull(string response)
    {
        Assert.That(ServerLocations.Extract(response, "wanted"), Is.Null);
    }

    [Test]
    public void InvalidSelectedSpawnDataPropagatesToThePickerFallback()
    {
        const string json = """{"data":{"locations":{"wanted":{"Id":"Woods","SpawnPointParams":"invalid"}}}}""";
        Assert.Throws<JsonException>(() => ServerLocations.Extract(json, "wanted"));
    }

    [TestCase("factory4_day")]
    [TestCase("icebreaker")]
    [TestCase("terminal")]
    [TestCase("tarkovstreets")]
    public void InstalledSpawnPointsSurviveTheServerResponseAndPickerPipeline(string map)
    {
        var path = Path.Combine(GameInstallation.Root, "SPT_Runtime", "SPT_Data", "database", "locations", map, "base.json");
        if (!File.Exists(path))
            Assert.Ignore($"The supplied client installation has no {map} server database.");

        var databaseJson = File.ReadAllText(path);
        using var database = JsonDocument.Parse(databaseJson);
        var row = database.RootElement;
        var key = row.GetProperty("_Id").GetString()!;
        var source = row.GetProperty("SpawnPointParams");
        var response = JsonSerializer.Serialize(new { data = new { locations = new Dictionary<string, JsonElement> { [key] = row } } });

        var location = ServerLocations.Extract(response, key);
        var spots = SpawnSpots.For(location, EPlayerSide.Usec);

        Assert.That(location.Id, Is.EqualTo(row.GetProperty("Id").GetString()));
        Assert.That(location.SpawnPointParams.Select(point => point.Id),
            Is.EqualTo(source.EnumerateArray().Select(point => point.GetProperty("Id").GetString())));
        var expectedUsecIds = source.EnumerateArray().Where(point =>
            point.GetProperty("Categories").EnumerateArray().Any(value => value.GetString() is "Player" or "All") &&
            point.GetProperty("Sides").EnumerateArray().Any(value => value.GetString() is "Usec" or "Pmc" or "All"))
            .Select(point => point.GetProperty("Id").GetString()).ToArray();
        Assert.That(expectedUsecIds, Is.Not.Empty);
        Assert.That(spots.SelectMany(spot => spot.PointIds), Is.EquivalentTo(expectedUsecIds));

        var expectedScavIds = source.EnumerateArray().Where(point =>
            point.GetProperty("Categories").EnumerateArray().Any(value => value.GetString() is "Player" or "All") &&
            point.GetProperty("Sides").EnumerateArray().Any(value => value.GetString() is "Savage" or "All"))
            .Select(point => point.GetProperty("Id").GetString()).ToArray();
        var scav = SpawnSpots.For(location, EPlayerSide.Savage);
        Assert.That(scav.SelectMany(spot => spot.PointIds), Is.EquivalentTo(expectedScavIds));
    }
}
