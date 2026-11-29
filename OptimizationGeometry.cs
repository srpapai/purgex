namespace PurgeX;

/// <summary>Geometria pura da detecção de tela cheia, sem dependência de WPF ou Win32.</summary>
internal static class OptimizationGeometry
{
    /// <summary>Retângulo e work area em DIPs. margin fração (ex.: 0.05).</summary>
    internal static bool CoversWorkArea(double left, double top, double right, double bottom,
        double areaLeft, double areaTop, double areaWidth, double areaHeight, double margin = 0.05)
    {
        if (margin < 0 || margin >= 0.5) margin = 0.05;
        double width = right - left, height = bottom - top;
        return width >= areaWidth * (1 - margin) && height >= areaHeight * (1 - margin)
            && left <= areaLeft + areaWidth * margin && top <= areaTop + areaHeight * margin;
    }
}
