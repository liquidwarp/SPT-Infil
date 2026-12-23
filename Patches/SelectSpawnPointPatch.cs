using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Game.Spawning;
using Liquidwarp.Infil.Spawn;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;

namespace Liquidwarp.Infil.Patches;

public class SelectSpawnPointPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => ImplementationOf(nameof(ISpawnSystem.SelectSpawnPoint));

    internal static MethodBase ImplementationOf(string method)
    {
        var map = typeof(SpawnSystem).GetInterfaceMap(typeof(ISpawnSystem));
        return map.TargetMethods[Array.IndexOf(map.InterfaceMethods, typeof(ISpawnSystem).GetMethod(method))];
    }

    [PatchPostfix]
    public static void Postfix(SpawnSystem __instance, ESpawnCategory category, EPlayerSide side, IPlayer person, string profileId, ref ISpawnPoint __result)
    {
        if (category != ESpawnCategory.Player || profileId == null)
            return;

        try
        {
            Apply(__instance, side, person, profileId, PatchConstants.BackEndSession, ref __result);
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not apply the spawn choice: {ex}");
        }
    }

    internal static void Apply(SpawnSystem spawnSystem, EPlayerSide side, IPlayer person, string profileId, IEftSession session, ref ISpawnPoint result)
    {
        if (profileId == null || session == null || (profileId != session.Profile?.Id && profileId != session.ProfileOfPet?.Id))
            return;

        var spot = SpawnChoiceStore.GetForRaid(side);
        if (spot == null)
            return;

        SpawnChoiceStore.MarkReached();
        var points = new List<ISpawnPoint>(spot.PointIds.Count);
        var keepOriginal = false;
        foreach (var point in spawnSystem._spawnPoints)
        {
            if (!spot.PointIds.Contains(point.Id))
                continue;

            points.Add(point);
            if (result != null && point.Pointer == result.Pointer)
            {
                keepOriginal = true;
                break;
            }
        }

        if (points.Count == 0)
        {
            Plugin.LogSource.LogWarning($"Chosen spawn {spot.Label} does not exist on this map: keeping the default spawn");
            return;
        }

        // Keep EFT's pick anywhere in the chosen area, even if the point is now blocked.
        if (!keepOriginal)
            result = SafestPoint(spawnSystem, points, side, person);
        Plugin.LogSource.LogInfo($"Spawning at {spot.Label}: point {result.Id} {result.Position}");
    }

    private static ISpawnPoint SafestPoint(SpawnSystem spawnSystem, List<ISpawnPoint> points, EPlayerSide side, IPlayer person)
    {
        // Compact in scene order. If none qualify, keep the whole area as the fallback.
        var usable = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (!point.SpawnBlocked && point.Sides.Contain(side))
                points[usable++] = point;
        }
        if (usable > 0)
            points.RemoveRange(usable, points.Count - usable);

        var others = new Il2CppSystem.Collections.Generic.List<IPlayer>();
        foreach (var player in spawnSystem._players)
            if (person == null || player.Pointer != person.Pointer)
                others.Add(player);

        var candidates = points.ToIl2CppList();
        return candidates.FarthestFromPlayersOnDistanceWithRandom(others, spawnSystem._settings.SpawnSafeDistanceSqr)
            ?? candidates.RandomElement();
    }
}

// BaseLocalGame uses a separate interface slot for a solo player Scav.
// Fika still uses SelectSpawnPoint for both sides.
public class SelectScavSpawnPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        SelectSpawnPointPatch.ImplementationOf(nameof(ISpawnSystem.SelectPlayerSavageSpawn));

    [PatchPostfix]
    public static void Postfix(SpawnSystem __instance, ESpawnCategory category, IPlayer person, string profileId, ref ISpawnPoint __result) =>
        SelectSpawnPointPatch.Postfix(__instance, category, EPlayerSide.Savage, person, profileId, ref __result);
}
