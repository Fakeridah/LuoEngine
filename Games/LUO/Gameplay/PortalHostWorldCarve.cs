using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

/// <summary>
/// Unity <c>Portal.cs:3039-3192</c> <c>BuildWorldCarvedMesh</c>:
/// portal-aligned world holes, <c>CarveTrianglesWorld</c>, <c>TryBuildWorldHoleUnionCaps</c>.
/// </summary>
internal static class PortalHostWorldCarve
{
    private const float SourceHoleCarveHu = 0.1f;
    private const float SourceAabbCarveHu = (0.1f + 1f / 16f) * 4f;
    private const float HorizontalThroughThreshold = 0.7f;
    private const float AlignmentTolerance = 0.999f;
    private const float Epsilon = 1e-5f;

    private readonly record struct CarveTriangle(
        Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, uint OwnerPortalId, bool IsBackCap = false);

    private readonly record struct PortalHoleWorld(
        uint PortalId,
        Vector3 Origin,
        Vector3 Right,
        Vector3 Up,
        Vector3 Normal,
        float RightExtent,
        float TopExtent,
        float BottomExtent,
        float Front,
        float Back,
        bool Through);

    internal static bool TryCarve(
        in PortalCarveHostContext host,
        IReadOnlyList<PortalCarveOpening> openings,
        out List<SourceBrush> carved,
        out List<PortalCarvedHost> carvedHosts)
    {
        carved = [];
        carvedHosts = [];
        if (openings.Count == 0) return false;

        Vector3 boxMin = host.ColliderLocalCenter - host.ColliderLocalHalfExtents;
        Vector3 boxMax = host.ColliderLocalCenter + host.ColliderLocalHalfExtents;
        if (host.Kind == ShapeKind.Box)
        {
            foreach (var opening in openings)
                PortalHostBoxCarve.ThickenBoxForPortalPublic(ref boxMin, ref boxMax, opening.Frame, host);
        }

        var holes = new List<PortalHoleWorld>(openings.Count);
        foreach (var opening in openings)
        {
            if (!TryGetWorldHole(opening, host, boxMin, boxMax, out var hole)) return false;
            holes.Add(hole);
        }

        var source = BuildSourceTriangles(host, boxMin, boxMax);
        if (source.Count == 0) return false;

        var carvedTris = CarveTrianglesWorld(source, holes);
        if (TryBuildWorldHoleUnionCaps(holes, out var unionCaps))
            carvedTris.AddRange(unionCaps);
        else
        {
            for (int h = 0; h < holes.Count; h++)
            {
                var caps = new List<CarveTriangle>(12);
                AppendWorldHoleCaps(caps, holes[h]);
                carvedTris.AddRange(CarveTrianglesWorld(caps, holes));
            }
        }

        if (carvedTris.Count == 0) return false;

        var brushes = new List<SourceBrush>(carvedTris.Count);
        foreach (var tri in carvedTris)
            AddTriangleBrush(host, brushes, tri);

        carved = brushes;
        foreach (var opening in openings)
            carvedHosts.Add(new PortalCarvedHost(opening.PortalId, host.EntityId, opening.Frame));
        return true;
    }

    private static bool TryGetWorldHole(
        PortalCarveOpening opening,
        in PortalCarveHostContext host,
        Vector3 boxMin,
        Vector3 boxMax,
        out PortalHoleWorld hole)
    {
        hole = default;
        var frame = opening.Frame;
        Vector3 normal = frame.Normal;
        Vector3 right = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, frame.Rotation));
        Vector3 up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, frame.Rotation));
        if (normal.LengthSquared() < 0.5f) return false;
        normal = Vector3.Normalize(normal);

        float carve = SourceHoleCarveHu * 2f * SourcePlayer.UnitPerHu;
        float bottomCarve = SourceAabbCarveHu * SourcePlayer.UnitPerHu;
        float rightExtent = frame.HalfSize.X + carve;
        float topExtent = frame.HalfSize.Y + carve;
        float bottomExtent = -(frame.HalfSize.Y + carve + bottomCarve);

        Vector3 origin = frame.Position;
        bool through = MathF.Abs(normal.Y) > HorizontalThroughThreshold;
        float front, back;
        if (through)
        {
            float minDepth = float.PositiveInfinity, maxDepth = float.NegativeInfinity;
            for (int cx = 0; cx < 2; cx++)
            for (int cy = 0; cy < 2; cy++)
            for (int cz = 0; cz < 2; cz++)
            {
                Vector3 local = new(
                    cx == 0 ? boxMin.X : boxMax.X,
                    cy == 0 ? boxMin.Y : boxMax.Y,
                    cz == 0 ? boxMin.Z : boxMax.Z);
                float depth = Vector3.Dot(ToWorld(host, local) - origin, normal);
                minDepth = MathF.Min(minDepth, depth);
                maxDepth = MathF.Max(maxDepth, depth);
            }
            if (float.IsInfinity(minDepth)) return false;
            front = maxDepth;
            back = minDepth;
            if (front - back < 0.001f) { front = 0.001f; back = -0.001f; }
        }
        else
        {
            front = 0f;
            back = -PortalHostBrushCarve.RecessDepthWorld(frame);
        }

        hole = new PortalHoleWorld(
            opening.PortalId, origin, right, up, normal,
            rightExtent, topExtent, bottomExtent, front, back, through);
        return true;
    }

    private static List<CarveTriangle> BuildSourceTriangles(
        in PortalCarveHostContext host, Vector3 boxMin, Vector3 boxMax)
    {
        var tris = new List<CarveTriangle>();
        if (host.Kind == ShapeKind.Mesh &&
            host.MeshVerticesLocal is { Length: >= 3 } verts &&
            host.MeshIndices is { Length: >= 3 } indices)
        {
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                int i0 = (int)indices[t], i1 = (int)indices[t + 1], i2 = (int)indices[t + 2];
                if (i0 >= verts.Length || i1 >= verts.Length || i2 >= verts.Length) continue;
                Vector3 a = ToWorld(host, host.ColliderLocalCenter + verts[i0] * host.Scale);
                Vector3 b = ToWorld(host, host.ColliderLocalCenter + verts[i1] * host.Scale);
                Vector3 c = ToWorld(host, host.ColliderLocalCenter + verts[i2] * host.Scale);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() <= Epsilon) continue;
                tris.Add(new CarveTriangle(a, b, c, Vector3.Normalize(n), 0));
            }
            return tris;
        }

        Vector3[] local =
        [
            new(boxMin.X, boxMin.Y, boxMin.Z), new(boxMax.X, boxMin.Y, boxMin.Z),
            new(boxMax.X, boxMax.Y, boxMin.Z), new(boxMin.X, boxMax.Y, boxMin.Z),
            new(boxMin.X, boxMin.Y, boxMax.Z), new(boxMax.X, boxMin.Y, boxMax.Z),
            new(boxMax.X, boxMax.Y, boxMax.Z), new(boxMin.X, boxMax.Y, boxMax.Z)
        ];
        var world = new Vector3[local.Length];
        for (int i = 0; i < local.Length; i++) world[i] = ToWorld(host, local[i]);
        Vector3 center = (world[0] + world[6]) * 0.5f;
        int[][] faces =
        [
            [0, 1, 2, 3], [5, 4, 7, 6],
            [4, 0, 3, 7], [1, 5, 6, 2],
            [4, 5, 1, 0], [3, 2, 6, 7]
        ];
        foreach (var face in faces)
        {
            int[] f = (int[])face.Clone();
            Vector3 fn = Vector3.Cross(world[f[1]] - world[f[0]], world[f[2]] - world[f[0]]);
            if (fn.LengthSquared() <= Epsilon) continue;
            Vector3 fc = (world[f[0]] + world[f[1]] + world[f[2]] + world[f[3]]) * 0.25f;
            if (Vector3.Dot(fn, fc - center) < 0f)
            {
                (f[1], f[3]) = (f[3], f[1]);
                fn = -fn;
            }
            fn = Vector3.Normalize(fn);
            tris.Add(new CarveTriangle(world[f[0]], world[f[1]], world[f[2]], fn, 0));
            tris.Add(new CarveTriangle(world[f[0]], world[f[2]], world[f[3]], fn, 0));
        }
        return tris;
    }

    private static List<CarveTriangle> CarveTrianglesWorld(
        List<CarveTriangle> source, List<PortalHoleWorld> holes)
    {
        var result = new List<CarveTriangle>();
        foreach (var triangle in source)
        {
            var pieces = new List<List<Vector3>> { new() { triangle.A, triangle.B, triangle.C } };
            foreach (var hole in holes)
            {
                if (triangle.OwnerPortalId != 0 && triangle.OwnerPortalId == hole.PortalId) continue;
                var planePoints = new[]
                {
                    HoleWorldPoint(hole, hole.RightExtent, 0f, 0f),
                    HoleWorldPoint(hole, -hole.RightExtent, 0f, 0f),
                    HoleWorldPoint(hole, 0f, hole.TopExtent, 0f),
                    HoleWorldPoint(hole, 0f, hole.BottomExtent, 0f),
                    HoleWorldPoint(hole, 0f, 0f, hole.Front),
                    HoleWorldPoint(hole, 0f, 0f, hole.Back)
                };
                var outward = new[] { hole.Right, -hole.Right, hole.Up, -hole.Up, hole.Normal, -hole.Normal };
                var surviving = new List<List<Vector3>>();
                foreach (var piece in pieces)
                {
                    var outsidePieces = new List<List<Vector3>>();
                    var pending = new List<List<Vector3>> { piece };
                    for (int plane = 0; plane < outward.Length && pending.Count > 0; plane++)
                    {
                        var stillInside = new List<List<Vector3>>();
                        foreach (var poly in pending)
                        {
                            bool coplanar = true;
                            foreach (var v in poly)
                            {
                                if (MathF.Abs(Vector3.Dot(v - planePoints[plane], outward[plane])) > 1e-6f)
                                {
                                    coplanar = false;
                                    break;
                                }
                            }
                            if (coplanar) { stillInside.Add(poly); continue; }
                            var outsidePart = ClipPolygonToPlaneWorld(poly, planePoints[plane], outward[plane], true);
                            var insidePart = ClipPolygonToPlaneWorld(poly, planePoints[plane], outward[plane], false);
                            if (outsidePart.Count >= 3) outsidePieces.Add(outsidePart);
                            if (insidePart.Count >= 3) stillInside.Add(insidePart);
                        }
                        pending = stillInside;
                    }
                    surviving.AddRange(outsidePieces);
                }
                pieces = surviving;
            }

            foreach (var poly in pieces)
            for (int i = 1; i + 1 < poly.Count; i++)
                result.Add(new CarveTriangle(
                    poly[0], poly[i], poly[i + 1], triangle.Normal, triangle.OwnerPortalId, triangle.IsBackCap));
        }
        return result;
    }

    private static bool TryBuildWorldHoleUnionCaps(
        List<PortalHoleWorld> worldHoles, out List<CarveTriangle> worldCaps)
    {
        worldCaps = [];
        if (worldHoles.Count == 0) return false;

        PortalHoleWorld first = worldHoles[0];
        Vector3 basisOrigin = first.Origin;
        Vector3 basisRight = Vector3.Normalize(first.Right);
        Vector3 basisUp = Vector3.Normalize(first.Up);
        Vector3 basisNormal = Vector3.Normalize(first.Normal);
        if (MathF.Abs(Vector3.Dot(basisRight, basisUp)) > 0.001f ||
            MathF.Abs(Vector3.Dot(basisRight, basisNormal)) > 0.001f ||
            MathF.Abs(Vector3.Dot(basisUp, basisNormal)) > 0.001f)
            return false;

        var localHoles = new List<PortalHostBoxCarve.PortalHoleLocal>(worldHoles.Count);
        foreach (var source in worldHoles)
        {
            if (MathF.Abs(Vector3.Dot(basisRight, Vector3.Normalize(source.Right))) < AlignmentTolerance ||
                MathF.Abs(Vector3.Dot(basisUp, Vector3.Normalize(source.Up))) < AlignmentTolerance ||
                MathF.Abs(Vector3.Dot(basisNormal, Vector3.Normalize(source.Normal))) < AlignmentTolerance)
                return false;

            Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
            float[] rightValues = [-source.RightExtent, source.RightExtent];
            float[] upValues = [source.BottomExtent, source.TopExtent];
            float[] depthValues = [source.Front, source.Back];
            foreach (float r in rightValues)
            foreach (float u in upValues)
            foreach (float d in depthValues)
            {
                Vector3 point = HoleWorldPoint(source, r, u, d);
                Vector3 relative = point - basisOrigin;
                Vector3 local = new(
                    Vector3.Dot(relative, basisRight),
                    Vector3.Dot(relative, basisUp),
                    Vector3.Dot(relative, basisNormal));
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }

            float frontAxis = Vector3.Dot(source.Origin - basisOrigin, basisNormal);
            int frontSign = Vector3.Dot(Vector3.Normalize(source.Normal), basisNormal) >= 0f ? 1 : -1;
            localHoles.Add(new PortalHostBoxCarve.PortalHoleLocal(
                source.PortalId, 2, 0, 1, min, max, source.Through, frontAxis, frontSign));
        }

        foreach (var cap in PortalHostBoxCarve.BuildLocalHoleUnionCaps(localHoles))
        {
            worldCaps.Add(new CarveTriangle(
                basisOrigin + basisRight * cap.A.X + basisUp * cap.A.Y + basisNormal * cap.A.Z,
                basisOrigin + basisRight * cap.B.X + basisUp * cap.B.Y + basisNormal * cap.B.Z,
                basisOrigin + basisRight * cap.C.X + basisUp * cap.C.Y + basisNormal * cap.C.Z,
                Vector3.Normalize(basisRight * cap.Normal.X + basisUp * cap.Normal.Y + basisNormal * cap.Normal.Z),
                0));
        }
        return worldCaps.Count > 0;
    }

    private static void AppendWorldHoleCaps(List<CarveTriangle> output, PortalHoleWorld hole)
    {
        float r = hole.RightExtent, top = hole.TopExtent, bottom = hole.BottomExtent;
        float front = hole.Front, back = hole.Back;
        AppendWorldQuad(output, HoleWorldPoint(hole, r, bottom, front), HoleWorldPoint(hole, r, top, front),
            HoleWorldPoint(hole, r, top, back), HoleWorldPoint(hole, r, bottom, back), -hole.Right, hole.PortalId);
        AppendWorldQuad(output, HoleWorldPoint(hole, -r, top, front), HoleWorldPoint(hole, -r, bottom, front),
            HoleWorldPoint(hole, -r, bottom, back), HoleWorldPoint(hole, -r, top, back), hole.Right, hole.PortalId);
        AppendWorldQuad(output, HoleWorldPoint(hole, -r, top, front), HoleWorldPoint(hole, r, top, front),
            HoleWorldPoint(hole, r, top, back), HoleWorldPoint(hole, -r, top, back), -hole.Up, hole.PortalId);
        AppendWorldQuad(output, HoleWorldPoint(hole, r, bottom, front), HoleWorldPoint(hole, -r, bottom, front),
            HoleWorldPoint(hole, -r, bottom, back), HoleWorldPoint(hole, r, bottom, back), hole.Up, hole.PortalId);
        if (!hole.Through)
            AppendWorldQuad(output, HoleWorldPoint(hole, -r, bottom, back), HoleWorldPoint(hole, r, bottom, back),
                HoleWorldPoint(hole, r, top, back), HoleWorldPoint(hole, -r, top, back), hole.Normal, hole.PortalId);
    }

    private static void AppendWorldQuad(List<CarveTriangle> output,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, uint portalId)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, d) = (d, b);
        output.Add(new CarveTriangle(a, b, c, normal, portalId));
        output.Add(new CarveTriangle(a, c, d, normal, portalId));
    }

    private static List<Vector3> ClipPolygonToPlaneWorld(
        List<Vector3> polygon, Vector3 planePoint, Vector3 planeNormal, bool keepPositive)
    {
        var output = new List<Vector3>();
        if (polygon.Count < 3) return output;
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector3 current = polygon[i];
            Vector3 next = polygon[(i + 1) % polygon.Count];
            float currentDistance = Vector3.Dot(current - planePoint, planeNormal);
            float nextDistance = Vector3.Dot(next - planePoint, planeNormal);
            if (!keepPositive) { currentDistance = -currentDistance; nextDistance = -nextDistance; }
            bool currentInside = currentDistance >= -1e-6f;
            bool nextInside = nextDistance >= -1e-6f;
            if (currentInside) output.Add(current);
            if (currentInside != nextInside)
            {
                float denom = currentDistance - nextDistance;
                float t = MathF.Abs(denom) > 1e-6f ? currentDistance / denom : 0f;
                output.Add(Vector3.Lerp(current, next, t));
            }
        }
        return output;
    }

    private static Vector3 HoleWorldPoint(PortalHoleWorld hole, float right, float up, float depth) =>
        hole.Origin + hole.Right * right + hole.Up * up + hole.Normal * depth;

    private static Vector3 ToWorld(in PortalCarveHostContext host, Vector3 local) =>
        host.Position + Vector3.Transform(local, host.Rotation);

    private static void AddTriangleBrush(in PortalCarveHostContext host, List<SourceBrush> brushes, CarveTriangle tri)
    {
        Vector3 n = tri.Normal;
        Vector3 cross = Vector3.Cross(tri.B - tri.A, tri.C - tri.A);
        Vector3 a = tri.A, b = tri.B, c = tri.C;
        if (cross.LengthSquared() > 1e-6f && Vector3.Dot(cross, n) < 0f) (b, c) = (c, b);
        foreach (var brush in SourceBrushWorld.CreateTrianglePrismBrushes(
                     host.EntityId, host.Body, host.Layer, a, b, c, n))
            brushes.Add(brush);
    }
}