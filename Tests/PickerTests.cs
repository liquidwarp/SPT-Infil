using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT;
using EFT.Game.Spawning;
using EFT.InputSystem;
using EFT.UI.Matchmaker;
using JsonType;
using Liquidwarp.Infil.Patches;
using Liquidwarp.Infil.Spawn;
using Liquidwarp.Infil.UI;
using NUnit.Framework;
using Controller = EFT.UI.Matchmaker.MatchMakerSelectionLocationScreen.SelectionLocationScreenController;
using Object = UnityEngine.Object;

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
    public void CoverReusesInputButKeepsEachRequestsIdentity()
    {
        var screen = ClientTests.Component<MatchMakerSelectionLocationScreen>();
        var button = ClientTests.Component<EFT.UI.DefaultUIButton>();
        try
        {
            SpawnPickerWindow.OpenCover(screen, button);
            Assert.That(SpawnPickerWindow.IsOpen, Is.True);
            var oldRoot = SpawnPickerWindow.CurrentCover;
            var input = screen._children[0];
            Assert.That(input.TranslateCommand(ECommand.Escape), Is.EqualTo(InputNode.ETranslateResult.BlockAll));
            SpawnPickerWindow.OpenCover(screen, button);
            var replacement = SpawnPickerWindow.CurrentCover;
            Assert.That(replacement, Is.Not.SameAs(oldRoot));
            Object.DestroyImmediate(oldRoot);
            Assert.That(SpawnPickerWindow.CurrentCover, Is.SameAs(replacement));
            Assert.That(screen._children.Count, Is.EqualTo(1));
            Assert.That(screen._children[0].Pointer, Is.EqualTo(input.Pointer));
            Object.DestroyImmediate(replacement);
            Assert.That(SpawnPickerWindow.CurrentCover, Is.Null);
            Assert.That(screen._children.Count, Is.Zero);
            Assert.That(input.gameObject.activeSelf, Is.False);
            SpawnPickerWindow.OpenCover(screen, button);
            Assert.That(screen._children[0].Pointer, Is.EqualTo(input.Pointer));
        }
        finally
        {
            if (SpawnPickerWindow.CurrentCover != null) Object.DestroyImmediate(SpawnPickerWindow.CurrentCover);
        }
    }

    [Test, Category("Client")]
    public void PickerInputSurvivesSameFrameReopenAndMovesBetweenScreens()
    {
        var first = ClientTests.Component<MatchMakerSelectionLocationScreen>();
        var second = ClientTests.Component<MatchMakerSelectionLocationScreen>();
        var root = new UnityEngine.GameObject("First picker");
        var replacement = new UnityEngine.GameObject("Replacement picker");
        try
        {
            root.AddComponent<SpawnPickerWindow>().Attach(first);
            var input = first._children[0];
            Assert.That(input.ShouldLockCursor(), Is.EqualTo(ECursorResult.ShowCursor));
            Assert.That(input.TranslateCommand(ECommand.Escape), Is.EqualTo(InputNode.ETranslateResult.BlockAll));
            Assert.That(root.activeSelf, Is.False);
            Assert.That(first._children.Count, Is.EqualTo(1), "Detach after input dispatch");
            replacement.AddComponent<SpawnPickerWindow>().Attach(second);
            Object.DestroyImmediate(root);
            Assert.That(first._children.Count, Is.Zero);
            Assert.That(second._children.Count, Is.EqualTo(1));
            Assert.That(second._children[0].Pointer, Is.EqualTo(input.Pointer));
            input.TranslateCommand(ECommand.Escape);
            Assert.That(replacement.activeSelf, Is.False);
            Object.DestroyImmediate(replacement);
            Assert.That(second._children.Count, Is.Zero);
            Assert.That(input.gameObject.activeSelf, Is.False);
            Assert.That(SpawnPickerWindow.IsOpen, Is.False);
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            if (replacement != null) Object.DestroyImmediate(replacement);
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
        marker.GetComponent<EFT.UI.ClickTrigger>().OnPointerClick(click);
        foreach (var field in new[] { "_location", "_ownerButton", "_infoText", "_onNext", "_markers", "_pulse" })
            Assert.That(typeof(SpawnPickerWindow).GetField(field, flags).GetValue(picker), Is.Null, field);
        Assert.That(SpawnChoiceStore.Get(location.Id, ESideType.Pmc), Is.SameAs(spots[0]));
        Assert.That(calls, Is.EqualTo(1));
    }

    [TestCase(false, 128)]
    [TestCase(true, 256)]
    public void MarkerPixelsMatchOriginalFalloffWithoutManagedAllocations(bool ring, int size)
    {
        var pixels = new UnityEngine.Color[size * size];
        MarkerPixels.Fill(pixels, ring);
        var before = GC.GetAllocatedBytesForCurrentThread();
        MarkerPixels.Fill(pixels, ring);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);

        var center = (size - 1) / 2f;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var radius = new System.Numerics.Vector2(x - center, y - center).Length();
            var white = ring ? 1f : Math.Clamp(24.5f - radius, 0f, 1f);
            var opacity = ring
                ? Math.Clamp(6.5f - Math.Abs(radius - 118f), 0f, 1f)
                : float.Lerp(0.6f, 1f, white) * Math.Clamp(28.5f - radius, 0f, 1f);
            var pixel = pixels[y * size + x];
            if (pixel.r != white || pixel.g != white || pixel.b != white || Math.Abs(pixel.a - opacity) > 0.000001f)
                Assert.Fail($"Incorrect marker pixel at ({x}, {y})");
        }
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
