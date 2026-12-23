using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT;
using EFT.Game.Spawning;
using EFT.UI.Matchmaker;
using JsonType;
using Liquidwarp.Infil.Patches;
using Liquidwarp.Infil.Spawn;
using NUnit.Framework;
using Controller = EFT.UI.Matchmaker.MatchMakerSelectionLocationScreen.SelectionLocationScreenController;

namespace Liquidwarp.Infil.Tests;

[NonParallelizable]
public sealed class PickerTests
{
    private ManualLogSource previousLogger;

    [SetUp]
    public void SetUp()
    {
        previousLogger = Plugin.LogSource;
        Plugin.LogSource = new ManualLogSource(nameof(PickerTests));
        SpawnChoiceStore.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        SpawnChoiceStore.Clear();
        Plugin.LogSource.Dispose();
        Plugin.LogSource = previousLogger;
    }

    [Test, Category("Client")]
    public void PickerAndCoverCanJoinTheNativeInputTree()
    {
        var screen = ClientTests.Component<MatchMakerSelectionLocationScreen>();
        var picker = ClientTests.Component<UI.SpawnPickerWindow>();
        screen.Add(picker);
        Assert.That(picker.ShouldLockCursor(), Is.EqualTo(EFT.InputSystem.ECursorResult.ShowCursor));
        screen.Remove(picker);
        var button = ClientTests.Component<EFT.UI.DefaultUIButton>();
        try
        {
            UI.SpawnPickerWindow.OpenCover(screen, button);
            Assert.That(UI.SpawnPickerWindow.IsOpen, Is.True);
        }
        finally
        {
            UI.SpawnPickerWindow.CloseCover();
        }
    }

    [Test, Category("Client")]
    public void FactoryMarkerSelectsItsAreaAndResumesOnce()
    {
        var file = Path.Combine(DynamicMaps.Plugin.Path, "Maps", "Factory_TarkovDev", "Factory_TarkovDev.jsonc");
        var map = DynamicMaps.Data.MapDef.LoadFromPath(file);
        Assert.That(map, Is.Not.Null);
        var picker = ClientTests.Component<UI.SpawnPickerWindow>();
        var calls = 0;
        var location = new LocationSettings.Location { Id = "factory4_day" };
        var button = ClientTests.Component<EFT.UI.DefaultUIButton>();
        var info = ClientTests.Component<TMPro.TextMeshProUGUI>();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Set(string field, object value) => typeof(UI.SpawnPickerWindow).GetField(field, flags).SetValue(picker, value);
        Set("_location", location);
        Set("_side", ESideType.Pmc);
        Set("_ownerButton", button);
        Set("_infoText", info);
        Set("_onNext", new Action(() => calls++));
        var spots = SpawnSpots.For(new SpawnLocation(location.Id,
            [new("gate", System.Numerics.Vector3.Zero, EPlayerSideMask.Pmc, ESpawnCategoryMask.Player)]), EPlayerSide.Usec);
        typeof(UI.SpawnPickerWindow).GetMethod("BuildMap", flags).Invoke(picker, [picker.gameObject, map, spots]);
        var overview = picker.transform.Find("MapArea/InfilMap");
        Assert.That(overview.GetComponentsInChildren<DynamicMaps.UI.Components.MapLayer>(true).Length, Is.EqualTo(map.Layers.Count));
        var marker = overview.Find("InfilMarkers/Spawn #1");
        var click = new UnityEngine.EventSystems.PointerEventData(null) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
        marker.GetComponent<EFT.UI.ClickTrigger>().OnPointerClick(click);
        Assert.That(info.text, Does.Contain("Selected: #1"));
        Assert.That(SpawnChoiceStore.Get(location.Id, ESideType.Pmc), Is.Null);
        var confirm = typeof(UI.SpawnPickerWindow).GetMethod("Next", flags);
        confirm.Invoke(picker, null);
        confirm.Invoke(picker, null); // Unity destroys the picker at the end of the frame.
        Assert.That(SpawnChoiceStore.Get(location.Id, ESideType.Pmc), Is.SameAs(spots[0]));
        Assert.That(calls, Is.EqualTo(1));
    }

    [Category("Client")]
    [TestCase(false)]
    [TestCase(true)]
    public void TransitClearsTheChoiceAndContinuesThroughTheRequestedButtonOnce(bool ready)
    {
        SpawnChoiceStore.Set("Woods", ESideType.Pmc, new SpawnSpot { Label = "#3" });
        var screen = LocationScreen(new LocationSettings.Location { Id = "Woods" }, transit: true);
        var calls = new List<bool>();
        screen.ScreenController.OnShowNextScreenField = new Action(() => calls.Add(false));
        screen.ScreenController.OnShowReadyScreenField = new Action(() => calls.Add(true));

        // Invoke the generated listener through IL2CPP to exercise the actual prefix.
        if (ready)
            screen._Awake_b__33_2();
        else
            screen._Awake_b__33_0();

        Assert.That(calls, Is.EqualTo(new[] { ready }));
        Assert.That(SpawnChoiceStore.Get("Woods", ESideType.Pmc), Is.Null);
    }

    [Test, Category("Client")]
    public void SkippedAdvancesPreserveThePendingChoice()
    {
        var spot = new SpawnSpot { Label = "#1" };
        SpawnChoiceStore.Set("Woods", ESideType.Pmc, spot);
        var screen = LocationScreen(new LocationSettings.Location { Id = "Woods" }, transit: true);
        Assert.That(LocationScreenAdvance.Intercept(screen, false, true), Is.True);
        Assert.That(SpawnChoiceStore.Get("Woods", ESideType.Pmc), Is.SameAs(spot));
    }

    [Test, Category("Client")]
    public void AMapWithOnlyPmcSpawnsFallsBackForAScavRaid()
    {
        var location = new LocationSettings.Location { Id = "Woods" };
        var data = new SpawnLocation("Woods", [new("pmc", System.Numerics.Vector3.Zero, EPlayerSideMask.Pmc, ESpawnCategoryMask.Player)]);
        var screen = LocationScreen(location);
        screen.ScreenController.RaidSettings.Side = ESideType.Savage;
        var reason = LocationScreenAdvance.OpenPicker(screen, location, data, null, () => Assert.Fail("Unexpected advance"));
        Assert.That(reason, Is.EqualTo("No Savage spawn point on Woods"));
    }

    private static MatchMakerSelectionLocationScreen LocationScreen(LocationSettings.Location location, bool transit = false)
    {
        var screen = ClientTests.Component<MatchMakerSelectionLocationScreen>();
        screen.ScreenController = ClientTests.Bare<Controller>();
        screen._selectedLocation = location;
        screen.ScreenController.RaidSettings = ClientTests.Bare<RaidSettings>();
        screen.ScreenController.RaidSettings.isInTransition = transit;
        return screen;
    }

    [TestCase("Sandbox_high", ESideType.Pmc, "near Gate", "Spawn area #3, near Gate")]
    [TestCase("Sandbox", ESideType.Pmc, null, "Spawn area #3")]
    [TestCase("Sandbox", ESideType.Savage, null, null)]
    [TestCase("Woods", ESideType.Pmc, null, null)]
    [TestCase(null, ESideType.Pmc, null, null)]
    public void ConfirmationDescribesOnlyTheChoiceForThisRaid(string map, ESideType side, string where, string expected)
    {
        SpawnChoiceStore.Set("Sandbox", ESideType.Pmc, new SpawnSpot { Label = "#3", Where = where });
        Assert.That(ConfirmationScreenPatch.Describe(map, side), Is.EqualTo(expected));
    }
}
