using System;
using UnityEngine;

namespace Liquidwarp.Infil.UI;

internal static class MarkerPixels
{
    internal const int DotSize = 128;
    internal const int RingSize = 256;
    internal const float DotEdgeRadius = 28f;
    private const float DotFillRadius = 24f;

    // Fill the native upload buffer directly. Unity's Vector2 and Color
    // constructors and Mathf helpers would each enter IL2CPP per pixel.
    internal static void Fill(Span<Color> pixels, bool ring)
    {
        var size = ring ? RingSize : DotSize;
        var center = (size - 1) / 2f;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x - center;
            var dy = y - center;
            var distance = MathF.Sqrt(dx * dx + dy * dy);
            var fill = ring ? 1f : Coverage(DotFillRadius - distance);
            ref var pixel = ref pixels[y * size + x];
            pixel.r = pixel.g = pixel.b = fill;
            pixel.a = ring
                ? Coverage(6f - MathF.Abs(distance - (RingSize / 2f - 10f)))
                : (0.6f + (1f - 0.6f) * fill) * Coverage(DotEdgeRadius - distance);
        }
    }

    private static float Coverage(float insideDistance) => Math.Clamp(insideDistance + 0.5f, 0f, 1f);
}
