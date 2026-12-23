using System.Reflection;
using DynamicMaps.Data;
using DynamicMaps.UI.Components;
using Liquidwarp.Infil.Map;
using NUnit.Framework;
using UnityEngine;

namespace Liquidwarp.Infil.Tests;

[TestFixture, Category("Client")]
public class MapDescriptionTests
{
    [Test]
    public void UsesNearestNamedLandmarkInTheMapPlaneAndFormatsMultilineNames()
    {
        var map = new MapDef
        {
            Labels =
            [
                new MapLabelDef { Text = " ", Position = new Vector3(60, 12, 0) },
                new MapLabelDef { Text = "Warehouse", Position = new Vector3(85, 12, 0) },
                new MapLabelDef { Text = "  Train\nStation ", Position = new Vector3(61, 12, 500) }
            ]
        };

        Assert.That(MapDefCatalog.DescribeWhere(map, new Vector3(60, 12, 0)), Is.EqualTo("near Train Station"));
    }

    [TestCase(0, 0, 0, "middle")]
    [TestCase(0.32f, 0, 0, "middle")]
    [TestCase(0.34f, 0, 0, "east")]
    [TestCase(1, 1, 0, "north-east")]
    [TestCase(0, 1, 0, "north")]
    [TestCase(-1, 1, 0, "north-west")]
    [TestCase(-1, 0, 0, "west")]
    [TestCase(-1, -1, 0, "south-west")]
    [TestCase(0, -1, 0, "south")]
    [TestCase(1, -1, 0, "south-east")]
    [TestCase(1, 0, 90, "north")]
    [TestCase(1, 0, -90, "south")]
    public void CompassUsesTheDisplayedMapCenterScaleAndRotation(float x, float y, float rotation, string direction)
    {
        var map = new MapDef
        {
            Bounds = new BoundingRectangle { Min = new Vector2(-120, 20), Max = new Vector2(280, 100) },
            CoordinateRotation = rotation,
            Labels = null
        };
        var position = new Vector3(80f + x * 200f, 60f + y * 40f, 0f);

        Assert.That(MapDefCatalog.DescribeWhere(map, position), Is.EqualTo($"in the {direction}"));
    }

    [Test]
    public void NoLandmarksAndMissingOrZeroSizedBoundsYieldNoDescription()
    {
        var map = new MapDef { Labels = [new MapLabelDef { Text = "\t" }] };
        Assert.That(MapDefCatalog.DescribeWhere(map, Vector3.zero), Is.Null);

        map.Bounds = new BoundingRectangle { Min = Vector2.zero, Max = new Vector2(0, 10) };
        Assert.That(MapDefCatalog.DescribeWhere(map, Vector3.zero), Is.Null);

        map.Bounds.Max = new Vector2(10, 0);
        Assert.That(MapDefCatalog.DescribeWhere(map, Vector3.zero), Is.Null);
    }

    [Test]
    public void FloorChoiceUsesTheSmallestContainingBoundInEitherLayerOrder()
    {
        var building = LayerWithBounds(10);
        var room = LayerWithBounds(5);

        Assert.That(MapDefCatalog.FindLayer([building, room], Vector3.zero), Is.SameAs(room));
        Assert.That(MapDefCatalog.FindLayer([room, building], Vector3.zero), Is.SameAs(room));
        Assert.That(MapDefCatalog.FindLayer([room, building], new Vector3(0, 8, 0)), Is.SameAs(building));
        Assert.That(MapDefCatalog.FindLayer([room, building], new Vector3(0, 0, 12)), Is.Null);
        Assert.That(MapDefCatalog.FindLayer([room, building], new Vector3(0, 0, 12), building), Is.SameAs(building));
        Assert.That(MapDefCatalog.FindLayer([room, building], Vector3.zero, building), Is.SameAs(room));
    }

    [Test]
    public void FloorSummaryFallsBackToTheTotalOrCountsUnassignedPoints()
    {
        List<System.Numerics.Vector3> positions = [new(20, 4, 0), new(0, 0, 40)];

        Assert.That(MapDefCatalog.DescribeLevels([], positions), Is.Null);
        Assert.That(MapDefCatalog.DescribeLevels([LayerWithBounds(5)], positions), Is.EqualTo("Other: 2"));
    }

    private static MapLayer LayerWithBounds(float halfSize)
    {
        var layer = new GameObject("Test layer").AddComponent<MapLayer>();
        var bounds = new BoundingRectangularSolid { Min = Vector3.one * -halfSize, Max = Vector3.one * halfSize };
        typeof(MapLayer).GetField("_def", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(layer, new MapLayerDef { GameBounds = [bounds] });
        return layer;
    }
}
