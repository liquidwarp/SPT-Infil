using System.Reflection;
using EFT;
using HarmonyLib;
using Liquidwarp.Infil.Spawn;
using SPTushonka.Reflection.Patching;

namespace Liquidwarp.Infil.Patches;

public class RaidStartedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted));

    [PatchPostfix]
    public static void Postfix(GameWorld __instance) => ClearChoice(__instance.LocationId);

    internal static void ClearChoice(string locationId)
    {
        if (SpawnChoiceStore.Unreached is { } unreached)
        {
            if (SpawnChoiceStore.IsFor(locationId))
                Plugin.LogSource.LogWarning($"{unreached} was never applied: the spawn was chosen without Infil");
            else
                Plugin.LogSource.LogInfo($"Dropping {unreached}: this game is on {locationId}");
        }

        SpawnChoiceStore.Clear();
    }
}
