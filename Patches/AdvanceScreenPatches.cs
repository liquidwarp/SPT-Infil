using System;
using System.Reflection;
using System.Threading.Tasks;
using EFT;
using EFT.UI;
using HarmonyLib;
using JsonType;
using Liquidwarp.Infil.Map;
using Liquidwarp.Infil.Spawn;
using Liquidwarp.Infil.UI;
using SPTushonka.Reflection.Patching;
using LocationScreen = EFT.UI.Matchmaker.MatchMakerSelectionLocationScreen;

namespace Liquidwarp.Infil.Patches;

// On EFT 48982 the button listeners invoke the delegates inline. Patching the
// shared controller methods misses the clicks and intercepts unrelated screens.
public class AdvanceScreenPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(LocationScreen), nameof(LocationScreen._Awake_b__33_0));

    [PatchPrefix]
    [HarmonyPriority(Priority.Low)]
    public static bool Prefix(LocationScreen __instance, bool __runOriginal) =>
        LocationScreenAdvance.Intercept(__instance, __runOriginal, ready: false);
}

public class ReadyScreenPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(LocationScreen), nameof(LocationScreen._Awake_b__33_2));

    [PatchPrefix]
    [HarmonyPriority(Priority.Low)]
    public static bool Prefix(LocationScreen __instance, bool __runOriginal) =>
        LocationScreenAdvance.Intercept(__instance, __runOriginal, ready: true);
}

internal static class LocationScreenAdvance
{
    internal static bool Intercept(LocationScreen screen, bool runOriginal, bool ready)
    {
        if (!runOriginal)
            return true;

        try
        {
            if (SpawnPickerWindow.IsOpen)
                return false;

            var controller = screen.ScreenController;
            var location = screen.SelectedLocation;
            if (controller == null || location == null || controller.RaidSettings.isInTransition)
            {
                SpawnChoiceStore.Clear();
                return true;
            }

            var callback = ready ? controller.OnShowReadyScreenField : controller.OnShowNextScreenField;
            if (callback == null)
                return true;

            Offer(screen, controller, location, ready ? screen._readyButton : screen._acceptButton, callback.Invoke);
            return false;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not offer the spawn picker, using default spawns: {ex}");
            SpawnChoiceStore.Clear();
            return true;
        }
    }

    private static async void Offer(LocationScreen screen, LocationScreen.SelectionLocationScreenController controller,
        LocationSettings.Location location, DefaultUIButton owner, Action advance)
    {
        var fallback = await LoadPicker(
            () => SpawnPickerWindow.OpenCover(screen, owner), () => SpawnPickerWindow.CurrentCover,
            SpawnPickerWindow.CloseCover, () => ServerLocations.Fetch(location._Id), Show);

        string Show(SpawnLocation data)
        {
            if (!StillSelected()) return null;
            return data == null ? $"The server sent no data for {location.Id}" : OpenPicker(screen, location, data, owner, advance);
        }

        if (fallback == null)
            return;

        SpawnChoiceStore.Clear();
        Plugin.LogSource.LogInfo($"{fallback}, using default spawns");
        try
        {
            if (StillSelected())
                advance();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not advance from the location screen: {ex}");
        }

        bool StillSelected() => screen != null && screen.isActiveAndEnabled &&
            screen.ScreenController?.Pointer == controller.Pointer && screen.SelectedLocation?.Pointer == location.Pointer;
    }

    // The request owns only the cover it opened. A null result suppresses fallback navigation.
    internal static async Task<string> LoadPicker(Action openCover, Func<object> currentCover, Action closeCover,
        Func<Task<SpawnLocation>> fetch, Func<SpawnLocation, string> show)
    {
        object cover = null;
        bool Superseded() => cover is not null && !ReferenceEquals(cover, currentCover());
        try
        {
            openCover();
            cover = currentCover();
            var data = await fetch();
            return Superseded() ? null : show(data);
        }
        catch (Exception ex)
        {
            if (Superseded()) return null;
            Plugin.LogSource.LogError($"Could not open the spawn picker: {ex}");
            return "The spawn picker failed";
        }
        finally
        {
            if (!Superseded()) closeCover();
        }
    }

    internal static string OpenPicker(LocationScreen screen, LocationSettings.Location location, SpawnLocation data, DefaultUIButton owner, Action advance)
    {
        var controller = screen.ScreenController;
        var side = controller.RaidSettings.Side;
        var playerSide = side == ESideType.Savage ? EPlayerSide.Savage : controller.Session.Profile.Info.Side;
        var spots = SpawnSpots.For(data, playerSide);
        if (spots.Count == 0)
            return $"No {playerSide} spawn point on {data.Id}";

        var map = MapDefCatalog.Find(location.Id);
        if (map == null)
            return $"No DynamicMaps map for {location.Id}";

        SpawnPickerWindow.Open(map, location, spots, side, screen, owner, advance);
        return null;
    }
}
