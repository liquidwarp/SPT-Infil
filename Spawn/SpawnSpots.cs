using System;
using System.Collections.Generic;
using EFT;
using EFT.Game.Spawning;
using Vector3 = System.Numerics.Vector3;

namespace Liquidwarp.Infil.Spawn;

public class SpawnSpot
{
    public string Label;
    public string Title => $"Spawn area {Label}";
    public Vector3 Position;
    public string Where;
    public HashSet<string> PointIds;
    public List<Vector3> PointPositions;
}

public static class SpawnSpots
{
    private const float DefaultMaxSpread = 200f;

    private static readonly Dictionary<string, float> MaxSpreadByLocation = new(StringComparer.OrdinalIgnoreCase)
    {
        ["factory4_day"] = 50f,
        ["factory4_night"] = 50f,
        ["laboratory"] = 30f,
        ["labyrinth"] = 25f,
        ["RezervBase"] = 125f,
        ["Lighthouse"] = 125f,
        ["Sandbox"] = 100f,
        ["Sandbox_high"] = 100f,
    };

    internal static List<SpawnSpot> For(SpawnLocation location, EPlayerSide side)
    {
        var maxSpread = MaxSpreadByLocation.TryGetValue(location.Id, out var spread) ? spread : DefaultMaxSpread;
        var ids = new List<string>();
        var positions = new List<Vector3>();
        if (location.SpawnPointParams != null)
        {
            foreach (var point in location.SpawnPointParams)
            {
                if ((point.Categories & ESpawnCategoryMask.Player) == 0 ||
                    (point.Sides & (EPlayerSideMask)side) == 0 ||
                    point.Position is not { } position || string.IsNullOrEmpty(point.Id))
                    continue;

                ids.Add(point.Id);
                positions.Add(position);
            }
        }

        var spots = new List<SpawnSpot>();
        foreach (var members in Cluster(positions, maxSpread))
        {
            var spot = new SpawnSpot
            {
                Label = $"#{spots.Count + 1}",
                PointIds = new HashSet<string>(members.Count),
                PointPositions = new List<Vector3>(members.Count),
            };
            foreach (var index in members)
            {
                spot.PointIds.Add(ids[index]);
                spot.PointPositions.Add(positions[index]);
                spot.Position += positions[index];
            }
            spot.Position /= members.Count;
            spots.Add(spot);
        }

        return spots;
    }

    // Complete linkage uses the farthest pair of points between two clusters.
    private static List<List<int>> Cluster(List<Vector3> positions, float maxSpread)
    {
        var count = positions.Count;
        var clusters = new List<List<int>>(count);
        var distances = new float[count, count];
        for (var i = 0; i < count; i++)
            for (var j = i + 1; j < count; j++)
                distances[i, j] = distances[j, i] = HorizontalDistance(positions[i], positions[j]);

        var active = new bool[count];
        Array.Fill(active, true);
        var nearest = new int[count];
        for (var i = 0; i < count; i++)
        {
            clusters.Add([i]);
            nearest[i] = Nearest(distances, active, i);
        }

        while (true)
        {
            var (survivor, absorbed) = ClosestPair(distances, active, nearest);
            if (survivor < 0 || distances[survivor, absorbed] > maxSpread)
                break;

            clusters[survivor].AddRange(clusters[absorbed]);
            active[absorbed] = false;
            for (var k = 0; k < count; k++)
                if (active[k] && k != survivor)
                    distances[survivor, k] = distances[k, survivor] = MathF.Max(distances[survivor, k], distances[absorbed, k]);

            // Merging never reduces a distance, so other nearest neighbors stay valid.
            for (var k = 0; k < count; k++)
                if (active[k] && (k == survivor || nearest[k] == survivor || nearest[k] == absorbed))
                    nearest[k] = Nearest(distances, active, k);
        }

        for (var i = count - 1; i >= 0; i--)
            if (!active[i])
                clusters.RemoveAt(i);
        return clusters;
    }

    private static (int Survivor, int Absorbed) ClosestPair(float[,] distances, bool[] active, int[] nearest)
    {
        int survivor = -1, absorbed = -1;
        for (var i = 0; i < active.Length; i++)
        {
            if (!active[i] || nearest[i] < 0)
                continue;

            // Keep the first pair on ties so area numbers follow the source order.
            if (survivor < 0 || distances[i, nearest[i]] < distances[survivor, absorbed])
                (survivor, absorbed) = (i, nearest[i]);
        }

        return (survivor, absorbed);
    }

    private static int Nearest(float[,] distances, bool[] active, int i)
    {
        var nearest = -1;
        for (var j = 0; j < active.Length; j++)
            if (active[j] && j != i && (nearest < 0 || distances[i, j] < distances[i, nearest]))
                nearest = j;

        return nearest;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) => new System.Numerics.Vector2(a.X - b.X, a.Z - b.Z).Length();
}
