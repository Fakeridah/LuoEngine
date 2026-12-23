using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

/// <summary>
/// Arbitrary-angle 3D convex half-space brush carving (Unity <c>Portal.cs:2560-2579</c> world-space plane clipping).
/// Works for any static <see cref="SourceBrush"/> (Box, rotated ramp, sloped wall, or Mesh triangle prism)
/// and any portal orientation/roll.
/// </summary>
internal static class PortalHostBrushCarve
{
    private const float SourceHoleCarveHu = 0.1f;
    private const float SourceAabbCarveHu = (0.1f + 1f / 16f) * 4f;
    private const float SourcePortalHalfDepthHu = 2f;
    private const float SourcePortalBumpForgivenessHu = 2f;
    private const float SourcePlayerHalfWidthHu = 16f;
    private const float SourcePlayerHalfHeightHu = 36f;
    private const float SourcePlayerHalfDepthHu = 16f;
    private const float HorizontalThroughThreshold = 0.7f; // Unity Portal.cs:2560-2569: Mathf.Abs(normal.y) > 0.7f
    private const float FrontPlaneMargin = 0.15f;
    private const float PolyBoundRadius = 5000f;
    private const float PlaneEps = 1e-5f;
    private const float MinPolyVolume = 1e-7f;

    private readonly struct PolyFace(SourcePlane plane, List<Vector3> verts)
    {
        public readonly SourcePlane Plane = plane;
        public readonly List<Vector3> Verts = verts;
    }

    private sealed class ConvexPoly(List<PolyFace> faces)
    {
        public readonly List<PolyFace> Faces = faces;
    }

    /// <summary>
    /// Carve one or more portal openings out of a host entity's static <see cref="SourceBrush"/> list.
    /// Returns the replacement brush list if at least one brush was carved, or an empty list if none intersected.
    /// </summary>
    public static List<SourceBrush> CarveBrushes(IReadOnlyList<SourceBrush> originals, IReadOnlyList<PortalFrame> openings)
    {
        if (originals.Count == 0 || openings.Count == 0) return [];

        var holePlaneSets = new List<SourcePlane[]>(openings.Count);
        foreach (var frame in openings)
            holePlaneSets.Add(BuildHolePlanes(frame));

        bool carvedAny = false;
        var results = new List<SourceBrush>(originals.Count + openings.Count * 6);

        foreach (var brush in originals)
        {
            if (brush.Planes.Length < 4)
            {
                results.Add(brush);
                continue;
            }

            // Quick reject: if none of the hole centers/corners can possibly overlap this brush, keep as-is.
            bool maybeHits = false;
            for (int i = 0; i < openings.Count; i++)
            {
                if (MayOverlapPortal(brush, openings[i]))
                {
                    maybeHits = true;
                    break;
                }
            }
            if (!maybeHits)
            {
                results.Add(brush);
                continue;
            }

            var poly = BuildPolyFromPlanes(brush.Planes);
            if (poly is null)
            {
                results.Add(brush);
                continue;
            }

            var pieces = new List<ConvexPoly> { poly };
            bool brushCarved = false;
            foreach (var holePlanes in holePlaneSets)
            {
                var next = new List<ConvexPoly>(pieces.Count + 6);
                foreach (var piece in pieces)
                {
                    if (SubtractHole(piece, holePlanes, next))
                        brushCarved = true;
                }
                pieces = next;
                if (pieces.Count == 0) break;
            }

            if (!brushCarved)
            {
                results.Add(brush);
                continue;
            }

            carvedAny = true;
            foreach (var piece in pieces)
            {
                var planes = new SourcePlane[piece.Faces.Count];
                for (int f = 0; f < piece.Faces.Count; f++)
                    planes[f] = piece.Faces[f].Plane;
                results.Add(new SourceBrush
                {
                    Body = brush.Body,
                    Entity = brush.Entity,
                    Layer = brush.Layer,
                    Planes = planes,
                    Dynamic = brush.Dynamic,
                    Sensor = brush.Sensor
                });
            }
        }

        return carvedAny ? results : [];
    }

    private static bool MayOverlapPortal(SourceBrush brush, PortalFrame frame)
    {
        float carve = SourceHoleCarveHu * 2f * SourcePlayer.UnitPerHu;
        float bottomCarve = SourceAabbCarveHu * SourcePlayer.UnitPerHu;
        float maxPlaneExtent = MathF.Max(frame.HalfSize.X + carve, frame.HalfSize.Y + carve + bottomCarve);
        float depth = MathF.Abs(frame.Normal.Y) > HorizontalThroughThreshold
            ? RecessDepthWorld(frame) * 4f
            : RecessDepthWorld(frame);
        float radius = MathF.Sqrt(maxPlaneExtent * maxPlaneExtent * 2f + depth * depth) + FrontPlaneMargin;
        Vector3 center = frame.Position - frame.Normal * (depth * 0.5f);
        foreach (var p in brush.Planes)
        {
            if (Vector3.Dot(p.Normal, center) - p.Distance > radius)
                return false;
        }
        return true;
    }

    private static SourcePlane[] BuildHolePlanes(PortalFrame frame)
    {
        Vector3 normal = frame.Normal;
        if (normal.LengthSquared() < 1e-12f) normal = Vector3.Transform(-Vector3.UnitZ, frame.Rotation);
        normal = Vector3.Normalize(normal);
        Vector3 right = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, frame.Rotation));
        Vector3 up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, frame.Rotation));

        float carve = SourceHoleCarveHu * 2f * SourcePlayer.UnitPerHu;
        float bottomCarve = SourceAabbCarveHu * SourcePlayer.UnitPerHu;
        float halfWidth = frame.HalfSize.X + carve;
        float topExtent = frame.HalfSize.Y + carve;
        float bottomExtent = frame.HalfSize.Y + carve + bottomCarve;

        Vector3 pos = frame.Position;
        var pRight = new SourcePlane(right, Vector3.Dot(right, pos) + halfWidth);
        var pLeft = new SourcePlane(-right, Vector3.Dot(-right, pos) + halfWidth);
        var pTop = new SourcePlane(up, Vector3.Dot(up, pos) + topExtent);
        var pBottom = new SourcePlane(-up, Vector3.Dot(-up, pos) + bottomExtent);
        var pFront = new SourcePlane(normal, Vector3.Dot(normal, pos) + FrontPlaneMargin);

        // Unity Portal.cs:2560-2569: horizontal/shallow portals (|normal.y| > 0.7) punch all the way through.
        if (MathF.Abs(normal.Y) > HorizontalThroughThreshold)
            return [pRight, pLeft, pTop, pBottom, pFront];

        float recess = RecessDepthWorld(frame);
        var pBack = new SourcePlane(-normal, Vector3.Dot(-normal, pos) + recess);
        return [pRight, pLeft, pTop, pBottom, pFront, pBack];
    }

    private static bool SubtractHole(ConvexPoly brush, SourcePlane[] holePlanes, List<ConvexPoly> output)
    {
        var rem = brush;
        var outsidePieces = new List<ConvexPoly>(holePlanes.Length);
        for (int i = 0; i < holePlanes.Length; i++)
        {
            var hp = holePlanes[i];
            var outside = ClipByHalfSpace(rem, new SourcePlane(-hp.Normal, -hp.Distance));
            if (outside is not null)
                outsidePieces.Add(outside);

            rem = ClipByHalfSpace(rem, hp);
            if (rem is null)
            {
                // Brush does not intersect this hole at all; keep original brush unsplit.
                output.Add(brush);
                return false;
            }
        }

        // Discard `rem` (interior of hole) and keep all outside fragments.
        output.AddRange(outsidePieces);
        return true;
    }

    private static ConvexPoly? BuildPolyFromPlanes(SourcePlane[] planes)
    {
        // Start from a large world-aligned bounding cube and clip by every brush plane.
        float r = PolyBoundRadius;
        var p000 = new Vector3(-r, -r, -r);
        var p100 = new Vector3(r, -r, -r);
        var p010 = new Vector3(-r, r, -r);
        var p110 = new Vector3(r, r, -r);
        var p001 = new Vector3(-r, -r, r);
        var p101 = new Vector3(r, -r, r);
        var p011 = new Vector3(-r, r, r);
        var p111 = new Vector3(r, r, r);

        var poly = new ConvexPoly(
        [
            new PolyFace(new SourcePlane(Vector3.UnitX, r), [p100, p110, p111, p101]),
            new PolyFace(new SourcePlane(-Vector3.UnitX, r), [p001, p011, p010, p000]),
            new PolyFace(new SourcePlane(Vector3.UnitY, r), [p010, p011, p111, p110]),
            new PolyFace(new SourcePlane(-Vector3.UnitY, r), [p001, p000, p100, p101]),
            new PolyFace(new SourcePlane(Vector3.UnitZ, r), [p101, p111, p011, p001]),
            new PolyFace(new SourcePlane(-Vector3.UnitZ, r), [p000, p010, p110, p100]),
        ]);

        for (int i = 0; i < planes.Length; i++)
        {
            poly = ClipByHalfSpace(poly, planes[i]);
            if (poly is null) return null;
        }
        return poly;
    }

    private static ConvexPoly? ClipByHalfSpace(ConvexPoly poly, SourcePlane clip)
    {
        var keptFaces = new List<PolyFace>(poly.Faces.Count + 1);
        var capPoints = new List<Vector3>(16);
        bool hasSamePlane = false;

        for (int f = 0; f < poly.Faces.Count; f++)
        {
            var face = poly.Faces[f];
            var verts = face.Verts;
            int count = verts.Count;
            if (count < 3) continue;

            var clipped = new List<Vector3>(count + 1);
            for (int i = 0; i < count; i++)
            {
                Vector3 a = verts[i];
                Vector3 b = verts[(i + 1) % count];
                float da = Vector3.Dot(clip.Normal, a) - clip.Distance;
                float db = Vector3.Dot(clip.Normal, b) - clip.Distance;
                bool aIn = da <= PlaneEps;
                bool bIn = db <= PlaneEps;

                if (aIn)
                {
                    clipped.Add(a);
                    if (MathF.Abs(da) <= PlaneEps)
                        AddUniquePoint(capPoints, a);
                }

                if (aIn != bIn)
                {
                    float denom = da - db;
                    if (MathF.Abs(denom) > 1e-12f)
                    {
                        float t = Math.Clamp(da / denom, 0f, 1f);
                        Vector3 hit = a + (b - a) * t;
                        clipped.Add(hit);
                        AddUniquePoint(capPoints, hit);
                    }
                }
            }

            if (clipped.Count >= 3)
            {
                keptFaces.Add(new PolyFace(face.Plane, clipped));
                if (Vector3.Dot(face.Plane.Normal, clip.Normal) > 0.9999f &&
                    MathF.Abs(face.Plane.Distance - clip.Distance) < 1e-4f)
                {
                    hasSamePlane = true;
                }
            }
        }

        if (!hasSamePlane && capPoints.Count >= 3)
        {
            var ordered = OrderPolygonOnPlane(capPoints, clip.Normal);
            if (ordered.Count >= 3)
                keptFaces.Add(new PolyFace(clip, ordered));
        }

        if (keptFaces.Count < 4) return null;
        if (ComputeVolume(keptFaces) < MinPolyVolume) return null;
        return new ConvexPoly(keptFaces);
    }

    private static void AddUniquePoint(List<Vector3> pts, Vector3 p)
    {
        for (int i = 0; i < pts.Count; i++)
        {
            if (Vector3.DistanceSquared(pts[i], p) < 1e-8f)
                return;
        }
        pts.Add(p);
    }

    private static List<Vector3> OrderPolygonOnPlane(List<Vector3> pts, Vector3 normal)
    {
        Vector3 centroid = Vector3.Zero;
        for (int i = 0; i < pts.Count; i++) centroid += pts[i];
        centroid /= pts.Count;

        Vector3 refAxis = MathF.Abs(normal.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
        Vector3 u = Vector3.Normalize(Vector3.Cross(normal, refAxis));
        Vector3 v = Vector3.Cross(normal, u);

        var keyed = new List<(float Angle, Vector3 Pt)>(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 d = pts[i] - centroid;
            keyed.Add((MathF.Atan2(Vector3.Dot(d, v), Vector3.Dot(d, u)), pts[i]));
        }
        keyed.Sort((a, b) => a.Angle.CompareTo(b.Angle));

        var ordered = new List<Vector3>(keyed.Count);
        for (int i = 0; i < keyed.Count; i++) ordered.Add(keyed[i].Pt);
        return ordered;
    }

    private static float ComputeVolume(List<PolyFace> faces)
    {
        Vector3 center = Vector3.Zero;
        int totalVerts = 0;
        for (int f = 0; f < faces.Count; f++)
        {
            var verts = faces[f].Verts;
            for (int i = 0; i < verts.Count; i++) center += verts[i];
            totalVerts += verts.Count;
        }
        if (totalVerts == 0) return 0f;
        center /= totalVerts;

        float vol6 = 0f;
        for (int f = 0; f < faces.Count; f++)
        {
            var verts = faces[f].Verts;
            if (verts.Count < 3) continue;
            Vector3 v0 = verts[0] - center;
            for (int i = 1; i + 1 < verts.Count; i++)
            {
                Vector3 v1 = verts[i] - center;
                Vector3 v2 = verts[i + 1] - center;
                vol6 += MathF.Abs(Vector3.Dot(v0, Vector3.Cross(v1, v2)));
            }
        }
        return vol6 / 6f;
    }

    private static float RecessDepthWorld(PortalFrame frame)
    {
        var n = frame.Normal;
        if (n.LengthSquared() < 1e-12f) n = Vector3.Transform(-Vector3.UnitZ, frame.Rotation);
        n = Vector3.Normalize(n);
        float sinkHu = MathF.Abs(n.X) * SourcePlayerHalfWidthHu +
            MathF.Abs(n.Y) * SourcePlayerHalfHeightHu +
            MathF.Abs(n.Z) * SourcePlayerHalfDepthHu;
        float recessHu = sinkHu + SourcePortalHalfDepthHu + SourcePortalBumpForgivenessHu;
        return recessHu * SourcePlayer.UnitPerHu;
    }
}
