using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

/// <summary>Unity <c>Portal.cs:3393-3568</c> mesh host: clip source triangles to axis-aligned recess pockets + union caps.</summary>
internal static class PortalHostMeshCarve
{
    private const float Epsilon = 1e-5f;

    internal static bool TryCarve(
        in PortalCarveHostContext host,
        IReadOnlyList<PortalCarveOpening> openings,
        out List<SourceBrush> carved,
        out List<PortalCarvedHost> carvedHosts)
    {
        carved = [];
        carvedHosts = [];
        if (host.Kind != ShapeKind.Mesh ||
            host.MeshVerticesLocal is not { Length: >= 3 } verts ||
            host.MeshIndices is not { Length: >= 3 } indices ||
            openings.Count == 0)
            return false;

        Vector3 boxMin = host.ColliderLocalCenter - host.ColliderLocalHalfExtents;
        Vector3 boxMax = host.ColliderLocalCenter + host.ColliderLocalHalfExtents;
        var holes = new List<PortalHostBoxCarve.PortalHoleLocal>(openings.Count);
        foreach (var opening in openings)
        {
            if (!PortalHostBoxCarve.TryGetPortalHoleBounds(opening.Frame, host.Position, host.Rotation, host.Scale,
                    boxMin, boxMax, out var hole))
                return false;
            holes.Add(hole with { PortalId = opening.PortalId });
        }

        var brushes = new List<SourceBrush>();
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            int i0 = (int)indices[t], i1 = (int)indices[t + 1], i2 = (int)indices[t + 2];
            if (i0 >= verts.Length || i1 >= verts.Length || i2 >= verts.Length) continue;

            Vector3 v0 = LocalVertex(host, verts[i0]);
            Vector3 v1 = LocalVertex(host, verts[i1]);
            Vector3 v2 = LocalVertex(host, verts[i2]);
            Vector3 faceNormal = Vector3.Cross(v1 - v0, v2 - v0);
            if (faceNormal.LengthSquared() <= Epsilon) continue;
            faceNormal = Vector3.Normalize(faceNormal);

            var pieces = new List<List<Vector3>> { new() { v0, v1, v2 } };
            for (int h = 0; h < holes.Count && pieces.Count > 0; h++)
                pieces = ClipPiecesToHole(pieces, holes[h]);

            foreach (var poly in pieces)
            {
                if (poly.Count < 3) continue;
                for (int i = 1; i + 1 < poly.Count; i++)
                    AddWorldTriangleBrushes(host, brushes, poly[0], poly[i], poly[i + 1], faceNormal);
            }
        }

        brushes.AddRange(PortalHostBoxCarve.BuildLocalHoleUnionCapBrushes(
            host.Body, host.EntityId, host.Layer, host.Position, host.Rotation, holes));

        if (brushes.Count == 0) return false;
        carved = brushes;
        foreach (var opening in openings)
            carvedHosts.Add(new PortalCarvedHost(opening.PortalId, host.EntityId, opening.Frame));
        return true;
    }

    private static Vector3 LocalVertex(in PortalCarveHostContext host, Vector3 v) =>
        host.ColliderLocalCenter + v * host.Scale;

    private static List<List<Vector3>> ClipPiecesToHole(
        List<List<Vector3>> pieces, PortalHostBoxCarve.PortalHoleLocal hole)
    {
        int[] coords = [hole.A, hole.A, hole.B, hole.B, hole.Axis, hole.Axis];
        float[] values =
        [
            hole.Min[hole.A], hole.Max[hole.A],
            hole.Min[hole.B], hole.Max[hole.B],
            hole.Min[hole.Axis], hole.Max[hole.Axis]
        ];
        bool[] keepGreater = [false, true, false, true, false, true];

        var nextPieces = new List<List<Vector3>>();
        for (int p = 0; p < pieces.Count; p++)
        {
            var pending = new List<List<Vector3>> { pieces[p] };
            var outsidePieces = new List<List<Vector3>>();
            for (int plane = 0; plane < coords.Length && pending.Count > 0; plane++)
            {
                var nextPending = new List<List<Vector3>>();
                foreach (var poly in pending)
                {
                    bool coplanar = true;
                    foreach (var pt in poly)
                    {
                        if (MathF.Abs(pt[coords[plane]] - values[plane]) > 1e-6f)
                        {
                            coplanar = false;
                            break;
                        }
                    }
                    if (coplanar)
                    {
                        nextPending.Add(poly);
                        continue;
                    }
                    var outside = PortalCarvePolygonClip.ClipToHalfPlane(
                        poly, coords[plane], values[plane], keepGreater[plane]);
                    var inside = PortalCarvePolygonClip.ClipToHalfPlane(
                        poly, coords[plane], values[plane], !keepGreater[plane]);
                    if (outside.Count >= 3) outsidePieces.Add(outside);
                    if (inside.Count >= 3) nextPending.Add(inside);
                }
                pending = nextPending;
            }
            nextPieces.AddRange(outsidePieces);
        }
        return nextPieces;
    }

    private static void AddWorldTriangleBrushes(
        in PortalCarveHostContext host, List<SourceBrush> brushes,
        Vector3 a, Vector3 b, Vector3 c, Vector3 localFaceNormal)
    {
        static Vector3 ToWorld(in PortalCarveHostContext h, Vector3 local) =>
            h.Position + Vector3.Transform(local, h.Rotation);
        Vector3 wa = ToWorld(host, a), wb = ToWorld(host, b), wc = ToWorld(host, c);
        Vector3 wn = Vector3.Transform(localFaceNormal, host.Rotation);
        if (wn.LengthSquared() > 1e-12f) wn = Vector3.Normalize(wn);
        foreach (var brush in SourceBrushWorld.CreateTrianglePrismBrushes(
                     host.EntityId, host.Body, host.Layer, wa, wb, wc, wn))
            brushes.Add(brush);
    }
}