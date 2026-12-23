using System;
using System.Text.Json;
using System.Threading.Tasks;
using EFT;
using EFT.Game.Spawning;
using SPTushonka.Common.Http;
using Vector3 = System.Numerics.Vector3;

namespace Liquidwarp.Infil.Spawn;

internal sealed record SpawnLocation(string Id, SpawnPointData[] SpawnPointParams);

internal readonly record struct SpawnPointData(string Id, Vector3? Position, EPlayerSideMask Sides, ESpawnCategoryMask Categories);

internal static class ServerLocations
{
    public static async Task<SpawnLocation> Fetch(string locationKey)
    {
        var json = await RequestHandler.GetJsonAsync("/client/locations");
        return string.IsNullOrEmpty(json) ? null : await Task.Run(() => Extract(json, locationKey));
    }

    // Keep parsing entirely managed. Only the selected map's player spawn data
    // is needed, and the Unity objects cached at login may predate a variant change.
    internal static SpawnLocation Extract(string json, string locationKey)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("locations", out var locations) ||
            !locations.TryGetProperty(locationKey, out var location))
            return null;

        var id = location.GetProperty("Id").GetString();
        if (!location.TryGetProperty("SpawnPointParams", out var source) || source.ValueKind == JsonValueKind.Null)
            return new(id, []);
        if (source.ValueKind != JsonValueKind.Array)
            throw new JsonException("Invalid spawn point array");

        var points = new SpawnPointData[source.GetArrayLength()];
        var index = 0;
        foreach (var point in source.EnumerateArray())
        {
            Vector3? position = null;
            if (point.TryGetProperty("Position", out var pos) && pos.ValueKind == JsonValueKind.Object)
                position = new(pos.GetProperty("x").GetSingle(), pos.GetProperty("y").GetSingle(), pos.GetProperty("z").GetSingle());

            points[index++] = new(point.GetProperty("Id").GetString(), position,
                (EPlayerSideMask)ReadMask<EPlayerSideMask>(point, "Sides"),
                (ESpawnCategoryMask)ReadMask<ESpawnCategoryMask>(point, "Categories"));
        }
        return new(id, points);
    }

    private static int ReadMask<T>(JsonElement point, string key) where T : struct, Enum
    {
        var mask = 0;
        if (point.TryGetProperty(key, out var values) && values.ValueKind == JsonValueKind.Array)
            foreach (var value in values.EnumerateArray())
                if (Enum.TryParse<T>(value.GetString(), ignoreCase: true, out var flag))
                    mask |= Convert.ToInt32(flag);
        return mask;
    }
}
