using System.Buffers.Binary;

namespace MSFSBlindAssist.Services.SceneryIndex;

/// <summary>One line painted on the ground of an airport, in order; <paramref name="Material"/> is the paint's own ID.</summary>
public sealed record PaintedLine(Guid Material, IReadOnlyList<(double Lat, double Lon)> Points);

/// <summary>One ground shape of an airport as triangles (three corner numbers each): pavement, grass or dirt alike;
/// only <paramref name="Material"/>, a surface's own ID, tells them apart.</summary>
public sealed record GroundShape(Guid Material, IReadOnlyList<(double Lat, double Lon)> Corners, IReadOnlyList<ushort> Triangles);

/// <summary>What a scenery file draws on an airport's ground.</summary>
public sealed record AirportGround(List<PaintedLine> Lines, List<GroundShape> Shapes)
{
    /// <summary>An installed file could not be read (to the end) just now, so there may be more than this.</summary>
    public bool Partial { get; init; }
}

/// <summary>
/// Reads an airport's PAINTED LINES and GROUND SHAPES out of an MSFS scenery BGL (layout in docs/taxi-guidance.md, "Taxiways
/// painted in the scenery but missing from its data"). An airport record is 0x56 (MSFS 2020) or 0x113
/// (MSFS 2024); its header length differs between compilers, so it is found, never assumed: the one after
/// which the subrecords follow each other exactly to the record's end. Bounds-checked throughout, like
/// <see cref="BglPlacementReader"/>: a truncated or foreign file yields what parsed, never an exception.
/// </summary>
public static class BglAirportPaintReader
{
    private const uint Magic = 0x19920201, AirportSection = 0x03;
    private const int HeaderSize = 0x38, SectionEntrySize = 20, PositionBytes = 0x14;
    private const ushort Airport2020 = 0x56, Airport2024 = 0x113, PaintedLineId = 0xCF, GroundShapeId = 0xD0;
    private const int MinAirportHeader = 0x34, MaxAirportHeader = 0x90;
    private const double LonScale = 360.0 / (3.0 * (1 << 28)), LatScale = 180.0 / (2.0 * (1 << 28));

    /// <summary>Largest record read whole. The largest of 260 installed ones is 6.8 MB.</summary>
    private const int MaxRecordBytes = 64 * 1024 * 1024;
    /// <summary>Airport records looked at in one file; the most in any installed one is 5.</summary>
    private const int MaxRecords = 256;

    /// <summary>The reference point of every airport record in the file: a few seeks, never a whole record.
    /// <paramref name="complete"/> as in <see cref="BglPlacementReader.Read(Stream, out bool)"/>.</summary>
    public static List<(double Lat, double Lon)> ReadPositions(Stream bgl, out bool complete)
    {
        var found = new List<(double, double)>();
        complete = Walk(bgl, (at, _) =>
        {
            var head = new byte[PositionBytes];
            if (Fill(bgl, at, head)) found.Add(Position(head));
        });
        return found;
    }

    /// <summary>The painted lines and ground shapes of every airport record <paramref name="wanted"/> accepts by
    /// its reference point.</summary>
    public static AirportGround ReadGround(Stream bgl, Func<double, double, bool> wanted, out bool complete)
    {
        var ground = new AirportGround(new List<PaintedLine>(), new List<GroundShape>());
        complete = Walk(bgl, (at, size) =>
        {
            var head = new byte[PositionBytes];
            if (!Fill(bgl, at, head)) return;
            var (lat, lon) = Position(head);
            if (!wanted(lat, lon)) return;
            var record = new byte[size];
            if (Fill(bgl, at, record)) ReadRecord(record, ground);
        });
        return ground;
    }

    private static (double, double) Position(ReadOnlySpan<byte> record)
        => (90.0 - U32(record, 0x10) * LatScale, U32(record, 0x0C) * LonScale - 180.0);

    /// <summary>Hands every airport record's place and size to <paramref name="onAirport"/>. False only when a
    /// transient failure cut the walk short.</summary>
    private static bool Walk(Stream bgl, Action<long, int> onAirport)
    {
        try
        {
            if (!bgl.CanSeek) return true;
            long length = bgl.Length;
            var header = new byte[HeaderSize];
            if (!Fill(bgl, 0, header) || U32(header, 0) != Magic) return true;
            uint sections = U32(header, 0x14);
            if (sections == 0 || sections > 4096) return true;
            var table = new byte[(int)sections * SectionEntrySize];
            if (!Fill(bgl, HeaderSize, table)) return true;

            int seen = 0;
            for (int s = 0; s < sections; s++)
            {
                int e = s * SectionEntrySize;
                if (U32(table, e) != AirportSection) continue;
                uint subCount = U32(table, e + 8), subOff = U32(table, e + 12), subSize = U32(table, e + 16);
                if (subCount == 0 || subCount > MaxRecords || subSize < 16 || subSize > subCount * 64 || (long)subOff + subSize > length) continue;
                int subEntry = (int)(subSize / subCount);
                if (subEntry < 16) continue;
                var subs = new byte[subSize];
                if (!Fill(bgl, subOff, subs)) continue;

                for (int i = 0; i < subCount; i++)
                {
                    int so = i * subEntry;
                    long at = U32(subs, so + subEntry - 8), end = at + U32(subs, so + subEntry - 4);
                    if (end > length) continue;
                    var id = new byte[6];
                    while (at + PositionBytes <= end && Fill(bgl, at, id))
                    {
                        ushort kind = U16(id, 0);
                        uint size = U32(id, 2);
                        if (size < PositionBytes || at + size > end) break;
                        if (kind is Airport2020 or Airport2024 && size <= MaxRecordBytes)
                        {
                            if (++seen > MaxRecords) return true;
                            onAirport(at, (int)size);
                        }
                        at += size;
                    }
                }
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { return false; }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException) { return true; }
    }

    private static void ReadRecord(ReadOnlySpan<byte> record, AirportGround into)
    {
        for (int header = MinAirportHeader; header <= MaxAirportHeader && header < record.Length; header += 2)
        {
            if (!ClosesExactly(record, header)) continue;
            for (int p = header; p + 6 <= record.Length; p += (int)U32(record, p + 2))
            {
                var sub = record.Slice(p, (int)U32(record, p + 2));
                ushort kind = U16(sub, 0);
                if (kind == PaintedLineId && TryReadLine(sub) is { } line) into.Lines.Add(line);
                else if (kind == GroundShapeId && TryReadShape(sub) is { } shape) into.Shapes.Add(shape);
            }
            return;
        }
    }

    /// <summary>+12 the material's ID, +48 corner count, +50 triangle count, +52 the corners, 8 bytes each,
    /// then three corner numbers per triangle. A shape cut short is left out whole.</summary>
    private static GroundShape? TryReadShape(ReadOnlySpan<byte> r)
    {
        const int first = 52, each = 8;
        if (r.Length < first) return null;
        int corners = U16(r, 48), triangles = U16(r, 50), numbers = first + corners * each;
        if (corners < 3 || triangles < 1 || numbers + triangles * 6 > r.Length) return null;
        var points = new (double, double)[corners];
        for (int i = 0; i < corners; i++)
            points[i] = (90.0 - U32(r, first + i * each + 4) * LatScale, U32(r, first + i * each) * LonScale - 180.0);
        var order = new ushort[triangles * 3];
        for (int i = 0; i < order.Length; i++)
            if ((order[i] = U16(r, numbers + 2 * i)) >= corners) return null;
        return new GroundShape(new Guid(r.Slice(12, 16)), points, order);
    }

    private static bool ClosesExactly(ReadOnlySpan<byte> record, int at)
    {
        while (at + 6 <= record.Length)
        {
            uint size = U32(record, at + 2);
            if (size < 6 || size > record.Length - at) return false;
            at += (int)size;
        }
        return at == record.Length;
    }

    /// <summary>+8 point count, +12 the material's ID, +28 the points, 8 bytes each: longitude, latitude.</summary>
    private static PaintedLine? TryReadLine(ReadOnlySpan<byte> r)
    {
        const int first = 28, each = 8;
        if (r.Length < first + 2 * each) return null;
        int count = Math.Min(U16(r, 8), (r.Length - first) / each);
        if (count < 2) return null;
        var points = new (double, double)[count];
        for (int i = 0; i < count; i++)
            points[i] = (90.0 - U32(r, first + i * each + 4) * LatScale, U32(r, first + i * each) * LonScale - 180.0);
        return new PaintedLine(new Guid(r.Slice(12, 16)), points);
    }

    private static bool Fill(Stream s, long at, byte[] into)
    {
        s.Position = at;
        int have = 0;
        while (have < into.Length) { int n = s.Read(into, have, into.Length - have); if (n <= 0) return false; have += n; }
        return true;
    }

    private static uint U32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(at, 4));
    private static ushort U16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(at, 2));
}
