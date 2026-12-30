namespace MSFSBlindAssist.Services.SceneryIndex;

/// <summary>
/// The yellow or white X that says a taxiway or runway is closed, told by its OUTLINE: 12 corners, one inner and
/// two outer ones four times over. Every maker has its own material for it, so the material says nothing
/// (measured 2026-12-29: 100 crosses at 16 installed airports of 13 makers, all of them this one shape).
/// </summary>
public static class PaintedCross
{
    private const int Corners = 12;
    /// <summary>From the middle to an arm's end. The largest installed one reaches 39 m; a larger X is two roads.</summary>
    private const double MinArmMetres = 1, MaxArmMetres = 40;

    /// <summary>The middle of the cross, or null when the shape is not one.</summary>
    public static (double Lat, double Lon)? CentreOf(GroundShape shape)
    {
        var c = shape.Corners;
        if (c.Count is not (Corners or Corners + 1)) return null;
        double perLat = 110574, perLon = 111320 * Math.Cos(c[0].Lat * Math.PI / 180);
        var p = c.Select(q => (X: (q.Lon - c[0].Lon) * perLon, Y: (q.Lat - c[0].Lat) * perLat)).ToList();
        if (p.Count > Corners)
        {
            if (Math.Abs(p[^1].X) > 0.3 || Math.Abs(p[^1].Y) > 0.3) return null;       // 13 corners that do not come back to the first
            p.RemoveAt(Corners);
        }

        double x = p.Average(q => q.X), y = p.Average(q => q.Y);
        var reach = p.Select(q => Math.Sqrt((q.X - x) * (q.X - x) + (q.Y - y) * (q.Y - y))).ToList();
        if (reach.Max() is < MinArmMetres or > MaxArmMetres) return null;
        for (int first = 0; first < 3; first++)
        {
            var inner = reach.Where((_, i) => i % 3 == first).ToList();
            var outer = reach.Where((_, i) => i % 3 != first).ToList();
            if (inner.Max() < 0.6 * outer.Min() && outer.Max() < 1.35 * outer.Min())
                return (c[0].Lat + y / perLat, c[0].Lon + x / perLon);
        }
        return null;
    }
}
