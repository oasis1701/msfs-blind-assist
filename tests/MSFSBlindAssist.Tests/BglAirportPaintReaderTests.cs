// Synthetic airport BGLs: header, one airport section, one airport record with painted lines and ground
// shapes. Never a payware file. Layout as measured on 260 installed airport records, 2026-12-29.
using MSFSBlindAssist.Services.SceneryIndex;

namespace MSFSBlindAssist.Tests;

public class BglAirportPaintReaderTests
{
    internal static readonly Guid Yellow = new("f16861d3-0000-0000-0000-000000000001"), Hold = new("cff1e235-0000-0000-0000-000000000002"),
        Asphalt = new("d88f16d6-0000-0000-0000-000000000003");

    internal static byte[] BuildBgl(ushort recordId, int airportHeader, double lat, double lon, params PaintedLine[] lines)
        => BuildBgl(recordId, airportHeader, lat, lon, lines, Array.Empty<GroundShape>());

    internal static byte[] BuildBgl(ushort recordId, int airportHeader, double lat, double lon, PaintedLine[] lines, GroundShape[] shapes)
    {
        const int header = 0x38, sectionEntry = 20, subEntry = 16;
        int LineSize(PaintedLine l) => 28 + 8 * l.Points.Count;
        int ShapeSize(GroundShape s) => 52 + 8 * s.Corners.Count + 2 * s.Triangles.Count;
        const int other = 14;                                          // a subrecord of another kind in front
        int record = airportHeader + other + lines.Sum(LineSize) + shapes.Sum(ShapeSize);
        int subTable = header + sectionEntry, data = subTable + subEntry;
        var b = new byte[data + record];
        void U32(int at, uint v) => BitConverter.TryWriteBytes(b.AsSpan(at, 4), v);
        void U16(int at, ushort v) => BitConverter.TryWriteBytes(b.AsSpan(at, 2), v);
        uint Lon(double v) => (uint)Math.Round((v + 180.0) * (3.0 * (1 << 28)) / 360.0);
        uint Lat(double v) => (uint)Math.Round((90.0 - v) * (2.0 * (1 << 28)) / 180.0);

        U32(0, 0x19920201); U32(0x14, 1);
        U32(header, 0x03); U32(header + 4, 1); U32(header + 8, 1); U32(header + 12, (uint)subTable); U32(header + 16, subEntry);
        U32(subTable + 4, 1); U32(subTable + 8, (uint)data); U32(subTable + 12, (uint)record);

        U16(data, recordId); U32(data + 2, (uint)record); U32(data + 0x0C, Lon(lon)); U32(data + 0x10, Lat(lat));
        int p = data + airportHeader;
        U16(p, 0x19); U32(p + 2, other); p += other;
        foreach (var line in lines)
        {
            U16(p, 0xCF); U32(p + 2, (uint)LineSize(line)); U16(p + 8, (ushort)line.Points.Count);
            line.Material.ToByteArray().CopyTo(b, p + 12);
            for (int i = 0; i < line.Points.Count; i++) { U32(p + 28 + 8 * i, Lon(line.Points[i].Lon)); U32(p + 32 + 8 * i, Lat(line.Points[i].Lat)); }
            p += LineSize(line);
        }
        foreach (var shape in shapes)
        {
            U16(p, 0xD0); U32(p + 2, (uint)ShapeSize(shape));
            U16(p + 48, (ushort)shape.Corners.Count); U16(p + 50, (ushort)(shape.Triangles.Count / 3));
            shape.Material.ToByteArray().CopyTo(b, p + 12);
            int i = p + 52;
            foreach (var c in shape.Corners) { U32(i, Lon(c.Lon)); U32(i + 4, Lat(c.Lat)); i += 8; }
            foreach (ushort t in shape.Triangles) { U16(i, t); i += 2; }
            p += ShapeSize(shape);
        }
        return b;
    }

    private static readonly PaintedLine Centre = new(Yellow, new[] { (1.3310, 104.0050), (1.3320, 104.0055), (1.3330, 104.0060) });
    private static readonly PaintedLine Bar = new(Hold, new[] { (1.3400, 104.0100), (1.3400, 104.0103) });
    private static readonly GroundShape Apron = new(Asphalt,
        new[] { (1.3300, 104.0000), (1.3300, 104.0100), (1.3400, 104.0100), (1.3400, 104.0000) }, new ushort[] { 0, 1, 2, 0, 2, 3 });

    private static AirportGround Read(byte[] bgl) => BglAirportPaintReader.ReadGround(new MemoryStream(bgl), (_, _) => true, out _);

    [Theory]
    [InlineData((ushort)0x56, 68)] [InlineData((ushort)0x56, 60)] [InlineData((ushort)0x56, 58)]
    [InlineData((ushort)0x113, 92)] [InlineData((ushort)0x113, 76)]
    public void Reads_the_ground_whatever_the_airport_headers_length(ushort id, int header)
    {
        using var bgl = new MemoryStream(BuildBgl(id, header, 1.3592, 103.9890, new[] { Centre, Bar }, new[] { Apron }));

        var ground = BglAirportPaintReader.ReadGround(bgl, (_, _) => true, out bool complete);

        Assert.True(complete);
        Assert.Equal(new[] { Yellow, Hold }, ground.Lines.Select(l => l.Material));
        Assert.Equal(new[] { 3, 2 }, ground.Lines.Select(l => l.Points.Count));
        Assert.Equal(1.3320, ground.Lines[0].Points[1].Lat, 6);
        Assert.Equal(104.0055, ground.Lines[0].Points[1].Lon, 6);
        var shape = Assert.Single(ground.Shapes);
        Assert.Equal(Asphalt, shape.Material);
        Assert.Equal(Apron.Triangles, shape.Triangles);
        Assert.Equal(1.3400, shape.Corners[2].Lat, 6);
        Assert.Equal(104.0100, shape.Corners[2].Lon, 6);
    }

    [Fact]
    public void Reads_where_the_airport_is_and_only_the_airport_asked_for()
    {
        using var bgl = new MemoryStream(BuildBgl(0x113, 92, 1.3592, 103.9890, Centre));

        var (lat, lon) = Assert.Single(BglAirportPaintReader.ReadPositions(bgl, out _));
        Assert.Equal(1.3592, lat, 6); Assert.Equal(103.9890, lon, 6);
        Assert.Empty(BglAirportPaintReader.ReadGround(bgl, (la, _) => la > 2, out _).Lines);
    }

    [Fact]
    public void A_cut_or_foreign_file_yields_nothing_and_never_throws()
    {
        byte[] whole = BuildBgl(0x56, 68, 1.3592, 103.9890, new[] { Centre, Bar }, new[] { Apron });
        for (int n = 0; n < whole.Length; n += 7)
        {
            var ground = Read(whole[..n]);
            Assert.Empty(ground.Lines); Assert.Empty(ground.Shapes);
        }
        Assert.Empty(BglAirportPaintReader.ReadPositions(new MemoryStream(BglPlacementReaderTests.BuildBgl((1.0, 2.0, 0.0, Guid.NewGuid()))), out _));
    }

    [Fact]
    public void A_line_claiming_more_points_than_it_holds_gives_the_ones_there_are()
    {
        byte[] b = BuildBgl(0x56, 68, 1.3592, 103.9890, Centre);
        int line = 0x38 + 20 + 16 + 68 + 14;
        BitConverter.TryWriteBytes(b.AsSpan(line + 8, 2), (ushort)60000);
        Assert.Equal(3, Assert.Single(Read(b).Lines).Points.Count);
    }

    [Theory]
    [InlineData(48, 60000)]     // more corners than there are
    [InlineData(50, 60000)]     // more triangles than there are
    [InlineData(52 + 4 * 8, 9)] // a corner number no corner has
    public void A_shape_that_does_not_add_up_is_left_out(int at, int value)
    {
        byte[] b = BuildBgl(0x56, 68, 1.3592, 103.9890, Array.Empty<PaintedLine>(), new[] { Apron });
        Assert.Single(Read(b).Shapes);
        BitConverter.TryWriteBytes(b.AsSpan(0x38 + 20 + 16 + 68 + 14 + at, 2), (ushort)value);
        Assert.Empty(Read(b).Shapes);
    }
}
