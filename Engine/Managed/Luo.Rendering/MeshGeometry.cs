using System.Globalization;
using System.Numerics;

namespace Luo.Rendering;

internal sealed record Geometry(Vertex[] Vertices, uint[] Indices);

internal static class MeshGeometry
{
    private static readonly Vector3 Y = Vector3.UnitY;

    internal static Geometry BuiltIn(string name) => name.ToLowerInvariant() switch
    {
        "cube" => UnityPrimitiveGeometry.Cube(), "plane" => UnityPlaneGeometry.Plane(),
        "cylinder" => UnityPrimitiveGeometry.Cylinder(), "sphere" => Sphere(),
        _ => throw new ArgumentException("Unknown primitive: " + name)
    };
    private static Geometry Finish(List<Vertex> vertices, List<uint> indices) => new(vertices.ToArray(), indices.ToArray());
    private static Geometry Sphere()
    {
        const int slices = 32, rings = 16;
        var v = new List<Vertex>(); var ix = new List<uint>();
        for (int y = 0; y <= rings; ++y)
            for (int x = 0; x <= slices; ++x)
            {
                float phi = MathF.PI * y / rings, theta = MathF.Tau * x / slices;
                Vector3 n = new(MathF.Sin(phi) * MathF.Cos(theta), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(theta));
                v.Add(new(n * .5f, n, (float)x / slices, (float)y / rings));
            }
        for (int y = 0; y < rings; ++y)
            for (int x = 0; x < slices; ++x)
            {
                uint a = (uint)(y * (slices + 1) + x), b = a + 1, c = b + slices + 1, d = a + slices + 1;
                if (y != 0) ix.AddRange(new uint[] { a, b, c });
                if (y != rings - 1) ix.AddRange(new uint[] { a, c, d });
            }
        return Finish(v, ix);
    }
    private readonly record struct Corner(int P, int T, int N);
    internal static Geometry LoadObj(string path)
    {
        var positions = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>();
        var vertices = new List<Vertex>(); var indices = new List<uint>();
        static float Number(string s)
        {
            float v = float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            return float.IsFinite(v) ? v : throw new InvalidDataException("Non-finite OBJ value");
        }
        static int Index(string s, int count)
        {
            if (s.Length == 0) return -1;
            int i = int.Parse(s, CultureInfo.InvariantCulture);
            int index = i > 0 ? i - 1 : count + i;
            if (i == 0 || index < 0 || index >= count) throw new InvalidDataException("OBJ index out of range");
            return index;
        }
        int lineNo = 0;
        try
        {
            foreach (string raw in File.ReadLines(path))
            {
                ++lineNo;
                string line = raw.Split('#')[0].Trim();
                if (line.Length == 0) continue;
                string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                switch (fields[0])
                {
                    case "v" when fields.Length >= 4:
                        positions.Add(new(Number(fields[1]), Number(fields[2]), Number(fields[3]))); break;
                    case "vn" when fields.Length >= 4:
                        var n = new Vector3(Number(fields[1]), Number(fields[2]), Number(fields[3]));
                        normals.Add(n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.Zero); break;
                    case "vt" when fields.Length >= 3:
                        uvs.Add(new(Number(fields[1]), 1 - Number(fields[2]))); break;
                    case "f" when fields.Length >= 4:
                        var corners = fields.Skip(1).Select(s =>
                        {
                            string[] p = s.Split('/');
                            if (p.Length > 3 || p[0].Length == 0) throw new InvalidDataException("Invalid OBJ face");
                            return new Corner(Index(p[0], positions.Count),
                                p.Length > 1 ? Index(p[1], uvs.Count) : -1,
                                p.Length > 2 ? Index(p[2], normals.Count) : -1);
                        }).ToArray();
                        for (int i = 1; i < corners.Length - 1; ++i)
                        {
                            Corner[] tri = { corners[0], corners[i], corners[i + 1] };
                            Vector3 face = Vector3.Cross(positions[tri[1].P] - positions[tri[0].P], positions[tri[2].P] - positions[tri[0].P]);
                            if (face.LengthSquared() < 1e-12f) continue;
                            face = Vector3.Normalize(face);
                            foreach (Corner c in tri)
                            {
                                Vector3 normal = c.N >= 0 && normals[c.N].LengthSquared() > 0 ? normals[c.N] : face;
                                Vector2 uv = c.T >= 0 ? uvs[c.T] : Vector2.Zero;
                                indices.Add((uint)vertices.Count); vertices.Add(new(positions[c.P], normal, uv.X, uv.Y));
                            }
                        }
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidDataException or IndexOutOfRangeException)
        { throw new InvalidDataException($"Invalid OBJ {path}, line {lineNo}: {ex.Message}", ex); }
        if (indices.Count == 0) throw new InvalidDataException("OBJ contains no triangles: " + path);
        return Finish(vertices, indices);
    }
}
