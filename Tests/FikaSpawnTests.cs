using System.Reflection;
using Comfort.Common;
using EFT;
using Liquidwarp.Infil.Compat;
using Liquidwarp.Infil.Spawn;
using NUnit.Framework;

namespace Liquidwarp.Infil.Tests;

[TestFixture, NonParallelizable, Category("Client")]
public class FikaSpawnTests
{
    private sealed class Controller
    {
        public RaidSettings RaidSettings { get; init; }
    }

    private readonly FieldInfo _getter = typeof(FikaClientSpawnPatch).GetField("_getRaidSettings", BindingFlags.NonPublic | BindingFlags.Static);
    private MethodInfo _previousGetter;
    private GameWorld _previousWorld;

    [SetUp]
    public void EnterRaid()
    {
        _previousGetter = (MethodInfo)_getter.GetValue(null);
        _getter.SetValue(null, typeof(Controller).GetProperty(nameof(Controller.RaidSettings)).GetMethod);
        _previousWorld = Singleton<GameWorld>.Instance;
        var world = ClientTests.Component<ClientLocalGameWorld>();
        world.LocationId = "woods";
        Singleton<GameWorld>.Instance = world;
        SpawnChoiceStore.Clear();
    }

    [TearDown]
    public void LeaveRaid()
    {
        SpawnChoiceStore.Clear();
        Singleton<GameWorld>.Instance = _previousWorld;
        _getter.SetValue(null, _previousGetter);
    }

    [TestCase(true, null, ESideType.Pmc, ESideType.Pmc, true)]
    [TestCase(true, "Woods", ESideType.Pmc, ESideType.Pmc, false)]
    [TestCase(true, "Woods", ESideType.Savage, ESideType.Savage, false)]
    [TestCase(true, "Woods", ESideType.Savage, ESideType.Pmc, true)]
    [TestCase(true, "factory4_day", ESideType.Pmc, ESideType.Pmc, true)]
    [TestCase(false, null, ESideType.Pmc, ESideType.Pmc, false)]
    [TestCase(false, "Woods", ESideType.Pmc, ESideType.Pmc, false)]
    public void PersonalChoiceOverridesOnlyAMatchingSpawnTogetherRaid(bool together, string chosenMap,
        ESideType chosenSide, ESideType side, bool expected)
    {
        if (chosenMap != null)
            SpawnChoiceStore.Set(chosenMap, chosenSide, new SpawnSpot { Label = "#2" });

        var settings = ClientTests.Bare<RaidSettings>();
        settings.Side = side;
        var controller = new Controller { RaidSettings = settings };
        var result = together;
        FikaClientSpawnPatch.Postfix(controller, ref result);
        Assert.That(result, Is.EqualTo(expected));
    }
}
