using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

/// <summary>
/// Unity <c>Portal.cs:3194-3568</c> box-axis carve: wall-local voxel grid with portal-aligned
/// hole bounds (<c>TryGetPortalHoleBounds</c>) plus union side caps (<c>BuildLocalHoleUnionCaps</c>).
/// </summary>
internal static class PortalHostBoxCarve
{
    private const float SourceHoleCarveHu = 0.1f;
    private const float SourceAabbCarveHu = (0.1f + 1f / 16f) * 4f;
    private const float HorizontalThroughThreshold = 0.7f;
    private const float Epsilon = 1e-5f;

    internal readonly record struct PortalHoleLocal(
        uint PortalId,
        int Axis,
        int A,
        int B,
        Vector3 Min,
        Vector3 Max,
        bool Through,
        float FrontAxis = 0f,
        int FrontSign = 1);

    internal static bool TryCarve(
        in PortalCarveHostContext host,
        IReadOnlyList<PortalCarveOpening> openings,
        out List<SourceBrush> carved,
        out List<PortalCarvedHost> carvedHosts)
    {
        carved = [];
        carvedHosts = [];
        if (host.Kind != ShapeKind.Box || openings.Count == 0) return false;

        Vector3 boxMin = host.ColliderLocalCenter - host.ColliderLocalHalfExtents;
        Vector3 boxMax = host.ColliderLocalCenter + host.ColliderLocalHalfExtents;
        foreach (var opening in openings)
            ThickenBoxForPortal(ref boxMin, ref boxMax, opening.Frame, host);

        var holes = new List<PortalHoleLocal>(openings.Count);
        foreach (var opening in openings)
        {
            if (!TryGetPortalHoleBounds(opening.Frame, host.Position, host.Rotation, host.Scale,
                    boxMin, boxMax, out var hole))
                return false;
            holes.Add(hole with { PortalId = opening.PortalId });
        }

        if (!BuildBoxCarvedBrushes(host, boxMin, boxMax, holes, out carved)) return false;
        foreach (var opening in openings)
            carvedHosts.Add(new PortalCarvedHost(opening.PortalId, host.EntityId, opening.Frame));
        return true;
    }

    // Unity Portal.cs:1920-1969 thicken thin box along portal wall axis before carving.
    internal static void ThickenBoxForPortalPublic(
        ref Vector3 boxMin, ref Vector3 boxMax, PortalFrame frame, in PortalCarveHostContext host) =>
        ThickenBoxForPortal(ref boxMin, ref boxMax, frame, host);

    private static void ThickenBoxForPortal(
        ref Vector3 boxMin, ref Vector3 boxMax, PortalFrame frame, in PortalCarveHostContext host)
    {
        if (!TryGetPortalWallAxis(frame, host.Rotation, out int wallAxis)) return;
        // ColliderLocalCenter / ColliderLocalHalfExtents are already multiplied
        // by obj.Scale in SourceBrushWorld.ApplyPortalCarves, so boxMin/boxMax
        // live in the world-scaled local frame (matching Unity's world recess
        // directly). Dividing by host.Scale again double-scaled thin ramps
        // (scale.y=0.3) into a 2.86 m slab and a 2.66 m recess.
        float requiredLocal = PortalHostBrushCarve.RecessDepthWorld(frame) + 0.06f;
        float current = boxMax[wallAxis] - boxMin[wallAxis];
        if (current >= requiredLocal) return;

        Vector3 planeNormalLocal = InverseTransformDirection(host.Rotation, frame.Normal);
        float frontSign = Vector3.Dot(planeNormalLocal, AxisDirection(wallAxis)) >= 0f ? 1f : -1f;
        if (frontSign > 0f)
            boxMin[wallAxis] = boxMax[wallAxis] - requiredLocal;
        else
            boxMax[wallAxis] = boxMin[wallAxis] + requiredLocal;
    }

    internal static bool TryGetPortalWallAxis(PortalFrame frame, Quaternion wallRotation, out int wallAxis)
    {
        wallAxis = 0;
        Vector3 forwardLocal = InverseTransformDirection(wallRotation, frame.Normal);
        if (MathF.Abs(forwardLocal.Y) > MathF.Abs(forwardLocal[wallAxis])) wallAxis = 1;
        if (MathF.Abs(forwardLocal.Z) > MathF.Abs(forwardLocal[wallAxis])) wallAxis = 2;
        return MathF.Abs(forwardLocal[wallAxis]) >= 0.9f;
    }

    // Unity Portal.cs:2340-2497 TryGetPortalHoleBounds (host face |dot| >= 0.9).
    internal static bool TryGetPortalHoleBounds(
        PortalFrame frame,
        Vector3 wallPosition,
        Quaternion wallRotation,
        Vector3 wallScale,
        Vector3 boxMin,
        Vector3 boxMax,
        out PortalHoleLocal hole)
    {
        hole = default;
        Vector3 planeNormal = frame.Normal;
        if (planeNormal.LengthSquared() < 1e-12f) return false;
        planeNormal = Vector3.Normalize(planeNormal);

        if (!TryGetPortalWallAxis(frame, wallRotation, out int axis)) return false;

        int a = axis == 0 ? 1 : 0;
        int b = axis == 2 ? 1 : 2;
        if (axis == 1) b = 2;

        float carveWorld = SourceHoleCarveHu * 2f * SourcePlayer.UnitPerHu;
        float bottomCarveWorld = SourceAabbCarveHu * SourcePlayer.UnitPerHu;
        float halfWidth = frame.HalfSize.X + carveWorld;
        float topExtent = frame.HalfSize.Y + carveWorld;
        float bottomExtent = frame.HalfSize.Y + carveWorld + bottomCarveWorld;

        Vector3 center = frame.Position;
        Vector3 right = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, frame.Rotation));
        Vector3 up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, frame.Rotation));

        float minA = float.PositiveInfinity, maxA = float.NegativeInfinity;
        float minB = float.PositiveInfinity, maxB = float.NegativeInfinity;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sy = -1; sy <= 1; sy += 2)
        {
            float vertical = sy > 0 ? topExtent : bottomExtent;
            Vector3 corner = center + right * (halfWidth * sx) + up * (vertical * sy);
            Vector3 local = InverseTransformPoint(wallRotation, wallPosition, corner);
            minA = MathF.Min(minA, local[a]);
            maxA = MathF.Max(maxA, local[a]);
            minB = MathF.Min(minB, local[b]);
            maxB = MathF.Max(maxB, local[b]);
        }

        Vector3 min = boxMin - Vector3.One * Epsilon;
        Vector3 max = boxMax + Vector3.One * Epsilon;
        min[a] = Math.Clamp(minA, boxMin[a] - Epsilon, boxMax[a] + Epsilon);
        max[a] = Math.Clamp(maxA, boxMin[a] - Epsilon, boxMax[a] + Epsilon);
        min[b] = Math.Clamp(minB, boxMin[b] - Epsilon, boxMax[b] + Epsilon);
        max[b] = Math.Clamp(maxB, boxMin[b] - Epsilon, boxMax[b] + Epsilon);

        float planeNormalAxis = Vector3.Dot(
            InverseTransformDirection(wallRotation, planeNormal),
            AxisDirection(axis));
        float frontSign = planeNormalAxis >= 0f ? 1f : -1f;
        float frontFace = frontSign > 0f ? boxMax[axis] : boxMin[axis];

        // boxMin/boxMax are already in the world-scaled local frame (see
        // ThickenBoxForPortal), so the world recess applies directly without
        // dividing by wallScale[axis].
        float localRecess = PortalHostBrushCarve.RecessDepthWorld(frame);
        bool horizontal = MathF.Abs(planeNormal.Y) > HorizontalThroughThreshold;

        if (horizontal)
        {
            min[axis] = boxMin[axis] - Epsilon;
            max[axis] = boxMax[axis] + Epsilon;
        }
        else if (frontSign > 0f)
        {
            min[axis] = frontFace - localRecess;
            max[axis] = frontFace + Epsilon;
        }
        else
        {
            min[axis] = frontFace - Epsilon;
            max[axis] = frontFace + localRecess;
        }

        hole = new PortalHoleLocal(0, axis, a, b, min, max, horizontal, frontFace, frontSign > 0f ? 1 : -1);
        return (max[a] - min[a]) > Epsilon && (max[b] - min[b]) > Epsilon;
    }

    private static bool BuildBoxCarvedBrushes(
        in PortalCarveHostContext host,
        Vector3 boxMin,
        Vector3 boxMax,
        List<PortalHoleLocal> holes,
        out List<SourceBrush> brushes)
    {
        brushes = [];
        List<float>[] cuts =
        [
            [boxMin.X, boxMax.X],
            [boxMin.Y, boxMax.Y],
            [boxMin.Z, boxMax.Z]
        ];

        for (int i = 0; i < holes.Count; i++)
        {
            Vector3 holeMin = holes[i].Min;
            Vector3 holeMax = holes[i].Max;
            for (int axis = 0; axis < 3; axis++)
            {
                if (MathF.Abs(holeMin[axis] - boxMin[axis]) <= Epsilon &&
                    MathF.Abs(holeMax[axis] - boxMax[axis]) <= Epsilon)
                    continue;
                cuts[axis].Add(Math.Clamp(holeMin[axis], boxMin[axis], boxMax[axis]));
                cuts[axis].Add(Math.Clamp(holeMax[axis], boxMin[axis], boxMax[axis]));
            }
        }

        for (int axis = 0; axis < 3; axis++)
        {
            cuts[axis].Sort();
            for (int i = cuts[axis].Count - 1; i > 0; i--)
            {
                if (cuts[axis][i] - cuts[axis][i - 1] <= Epsilon)
                    cuts[axis].RemoveAt(i);
            }
        }

        int nx = cuts[0].Count - 1, ny = cuts[1].Count - 1, nz = cuts[2].Count - 1;
        if (nx <= 0 || ny <= 0 || nz <= 0) return false;

        bool[,,] solid = new bool[nx, ny, nz];
        for (int ix = 0; ix < nx; ix++)
        for (int iy = 0; iy < ny; iy++)
        for (int iz = 0; iz < nz; iz++)
        {
            Vector3 cellMin = new(cuts[0][ix], cuts[1][iy], cuts[2][iz]);
            Vector3 cellMax = new(cuts[0][ix + 1], cuts[1][iy + 1], cuts[2][iz + 1]);
            Vector3 cellCenter = (cellMin + cellMax) * 0.5f;
            bool insideHole = false;
            for (int i = 0; i < holes.Count; i++)
            {
                Vector3 hMin = holes[i].Min, hMax = holes[i].Max;
                if (cellCenter.X > hMin.X + Epsilon && cellCenter.X < hMax.X - Epsilon &&
                    cellCenter.Y > hMin.Y + Epsilon && cellCenter.Y < hMax.Y - Epsilon &&
                    cellCenter.Z > hMin.Z + Epsilon && cellCenter.Z < hMax.Z - Epsilon)
                {
                    insideHole = true;
                    break;
                }
            }
            solid[ix, iy, iz] = !insideHole;
        }

        // Merge solid X-runs so two nearby holes do not emit hundreds of 1-cell brushes
        // (each extra brush slows every subsequent OverlapBox / re-carve on this entity).
        for (int iy = 0; iy < ny; iy++)
        for (int iz = 0; iz < nz; iz++)
        {
            int ix = 0;
            while (ix < nx)
            {
                if (!solid[ix, iy, iz])
                {
                    ix++;
                    continue;
                }
                int run = 1;
                while (ix + run < nx && solid[ix + run, iy, iz]) run++;
                Vector3 cmin = new(cuts[0][ix], cuts[1][iy], cuts[2][iz]);
                Vector3 cmax = new(cuts[0][ix + run], cuts[1][iy + 1], cuts[2][iz + 1]);
                Vector3 localCenter = (cmin + cmax) * 0.5f;
                Vector3 localHalf = (cmax - cmin) * 0.5f;
                Vector3 worldOrigin = host.Position + Vector3.Transform(localCenter, host.Rotation);
                brushes.Add(SourceBrushWorld.CreateBoxBrush(host.Body, host.EntityId, host.Layer,
                    worldOrigin, host.Rotation, localHalf));
                ix += run;
            }
        }

        return brushes.Count > 0;
    }

    internal static List<SourceBrush> BuildLocalHoleUnionCapBrushes(
        uint body, uint entity, uint layer,
        Vector3 wallPosition, Quaternion wallRotation,
        List<PortalHoleLocal> holes)
    {
        var brushes = new List<SourceBrush>();
        if (holes.Count == 0) return brushes;

        List<float>[] cuts = [[], [], []];
        for (int h = 0; h < holes.Count; h++)
        for (int axis = 0; axis < 3; axis++)
        {
            cuts[axis].Add(holes[h].Min[axis]);
            cuts[axis].Add(holes[h].Max[axis]);
        }

        for (int axis = 0; axis < 3; axis++)
        {
            cuts[axis].Sort();
            for (int i = cuts[axis].Count - 1; i > 0; i--)
            {
                if (cuts[axis][i] - cuts[axis][i - 1] <= Epsilon)
                    cuts[axis].RemoveAt(i);
            }
        }

        int nx = cuts[0].Count - 1, ny = cuts[1].Count - 1, nz = cuts[2].Count - 1;
        if (nx <= 0 || ny <= 0 || nz <= 0) return brushes;

        bool[,,] insideUnion = new bool[nx, ny, nz];
        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
        {
            Vector3 center = new(
                (cuts[0][x] + cuts[0][x + 1]) * 0.5f,
                (cuts[1][y] + cuts[1][y + 1]) * 0.5f,
                (cuts[2][z] + cuts[2][z + 1]) * 0.5f);
            for (int h = 0; h < holes.Count; h++)
            {
                if (center.X >= holes[h].Min.X && center.X <= holes[h].Max.X &&
                    center.Y >= holes[h].Min.Y && center.Y <= holes[h].Max.Y &&
                    center.Z >= holes[h].Min.Z && center.Z <= holes[h].Max.Z)
                {
                    insideUnion[x, y, z] = true;
                    break;
                }
            }
        }

        const float capThickness = 0.02f;
        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
        {
            if (!insideUnion[x, y, z]) continue;
            Vector3 cellMin = new(cuts[0][x], cuts[1][y], cuts[2][z]);
            Vector3 cellMax = new(cuts[0][x + 1], cuts[1][y + 1], cuts[2][z + 1]);
            Vector3 cellCenter = (cellMin + cellMax) * 0.5f;

            void TryCapBox(int axis, int dir)
            {
                bool neighborInside = axis switch
                {
                    0 => x + dir >= 0 && x + dir < nx && insideUnion[x + dir, y, z],
                    1 => y + dir >= 0 && y + dir < ny && insideUnion[x, y + dir, z],
                    _ => z + dir >= 0 && z + dir < nz && insideUnion[x, y, z + dir]
                };
                if (neighborInside) return;

                Vector3 n = Vector3.Zero;
                n[axis] = dir > 0 ? -1f : 1f;
                float faceValue = dir > 0 ? cellMax[axis] : cellMin[axis];
                if (!ShouldEmitLocalHoleUnionFace(holes, cellCenter, axis, faceValue, n)) return;

                // Extrude 2 cm into the solid wall (along dir, away from the hole) as a
                // 6-plane box brush — never split into diagonal triangle prisms whose
                // interior diagonal edge planes expand into invisible ramps under AABB sweep.
                Vector3 bmin = cellMin;
                Vector3 bmax = cellMax;
                if (dir > 0)
                {
                    bmin[axis] = faceValue;
                    bmax[axis] = faceValue + capThickness;
                }
                else
                {
                    bmin[axis] = faceValue - capThickness;
                    bmax[axis] = faceValue;
                }
                Vector3 localCenter = (bmin + bmax) * 0.5f;
                Vector3 localHalf = (bmax - bmin) * 0.5f;
                Vector3 worldOrigin = wallPosition + Vector3.Transform(localCenter, wallRotation);
                brushes.Add(SourceBrushWorld.CreateBoxBrush(body, entity, layer,
                    worldOrigin, wallRotation, localHalf));
            }

            TryCapBox(0, -1);
            TryCapBox(0, 1);
            TryCapBox(1, -1);
            TryCapBox(1, 1);
            TryCapBox(2, -1);
            TryCapBox(2, 1);
        }
        return brushes;
    }

    // Unity Portal.cs:3825+ BuildLocalHoleUnionCaps (boundary of hole union).
    internal static List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal)> BuildLocalHoleUnionCaps(
        List<PortalHoleLocal> holes)
    {
        var caps = new List<(Vector3, Vector3, Vector3, Vector3)>();
        if (holes.Count == 0) return caps;

        List<float>[] cuts = [[], [], []];
        for (int h = 0; h < holes.Count; h++)
        for (int axis = 0; axis < 3; axis++)
        {
            cuts[axis].Add(holes[h].Min[axis]);
            cuts[axis].Add(holes[h].Max[axis]);
        }

        for (int axis = 0; axis < 3; axis++)
        {
            cuts[axis].Sort();
            for (int i = cuts[axis].Count - 1; i > 0; i--)
            {
                if (cuts[axis][i] - cuts[axis][i - 1] <= Epsilon)
                    cuts[axis].RemoveAt(i);
            }
        }

        int nx = cuts[0].Count - 1, ny = cuts[1].Count - 1, nz = cuts[2].Count - 1;
        if (nx <= 0 || ny <= 0 || nz <= 0) return caps;

        bool[,,] insideUnion = new bool[nx, ny, nz];
        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
        {
            Vector3 center = new(
                (cuts[0][x] + cuts[0][x + 1]) * 0.5f,
                (cuts[1][y] + cuts[1][y + 1]) * 0.5f,
                (cuts[2][z] + cuts[2][z + 1]) * 0.5f);
            for (int h = 0; h < holes.Count; h++)
            {
                if (center.X >= holes[h].Min.X && center.X <= holes[h].Max.X &&
                    center.Y >= holes[h].Min.Y && center.Y <= holes[h].Max.Y &&
                    center.Z >= holes[h].Min.Z && center.Z <= holes[h].Max.Z)
                {
                    insideUnion[x, y, z] = true;
                    break;
                }
            }
        }

        static Vector3 Corner(List<float>[] c, int x, int y, int z) =>
            new(c[0][x], c[1][y], c[2][z]);

        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
        {
            if (!insideUnion[x, y, z]) continue;
            Vector3 cellCenter = new(
                (cuts[0][x] + cuts[0][x + 1]) * 0.5f,
                (cuts[1][y] + cuts[1][y + 1]) * 0.5f,
                (cuts[2][z] + cuts[2][z + 1]) * 0.5f);
            void TryCap(int axis, int dir, int u, int v, int w, int iu, int iv, int iw)
            {
                int nxu = nx, nyu = ny, nzu = nz;
                int ox = x, oy = y, oz = z;
                bool neighborInside = false;
                if (axis == 0)
                {
                    int nxIdx = x + dir;
                    neighborInside = nxIdx >= 0 && nxIdx < nx && insideUnion[nxIdx, y, z];
                }
                else if (axis == 1)
                {
                    int nyIdx = y + dir;
                    neighborInside = nyIdx >= 0 && nyIdx < ny && insideUnion[x, nyIdx, z];
                }
                else
                {
                    int nzIdx = z + dir;
                    neighborInside = nzIdx >= 0 && nzIdx < nz && insideUnion[x, y, nzIdx];
                }
                if (neighborInside) return;

                // Cap normals face into the removed hole, matching Unity's
                // AxisDirection(axis) * -direction. The prism builder extrudes
                // opposite its face normal, so this keeps the 2 cm thickness in
                // the host wall instead of protruding into the aperture.
                Vector3 n = Vector3.Zero;
                n[axis] = dir > 0 ? -1f : 1f;
                float faceValue = axis switch
                {
                    0 => cuts[0][dir > 0 ? x + 1 : x],
                    1 => cuts[1][dir > 0 ? y + 1 : y],
                    _ => cuts[2][dir > 0 ? z + 1 : z]
                };
                if (!ShouldEmitLocalHoleUnionFace(holes, cellCenter, axis, faceValue, n)) return;
                Vector3 p0, p1, p2, p3;
                if (axis == 0)
                {
                    int xi = dir > 0 ? x + 1 : x;
                    p0 = Corner(cuts, xi, y, z);
                    p1 = Corner(cuts, xi, y + 1, z);
                    p2 = Corner(cuts, xi, y + 1, z + 1);
                    p3 = Corner(cuts, xi, y, z + 1);
                }
                else if (axis == 1)
                {
                    int yi = dir > 0 ? y + 1 : y;
                    p0 = Corner(cuts, x, yi, z);
                    p1 = Corner(cuts, x + 1, yi, z);
                    p2 = Corner(cuts, x + 1, yi, z + 1);
                    p3 = Corner(cuts, x, yi, z + 1);
                }
                else
                {
                    int zi = dir > 0 ? z + 1 : z;
                    p0 = Corner(cuts, x, y, zi);
                    p1 = Corner(cuts, x + 1, y, zi);
                    p2 = Corner(cuts, x + 1, y + 1, zi);
                    p3 = Corner(cuts, x, y + 1, zi);
                }
                caps.Add((p0, p1, p2, n));
                caps.Add((p0, p2, p3, n));
            }

            TryCap(0, -1, 0, 0, 0, 0, 0, 0);
            TryCap(0, 1, 0, 0, 0, 0, 0, 0);
            TryCap(1, -1, 0, 0, 0, 0, 0, 0);
            TryCap(1, 1, 0, 0, 0, 0, 0, 0);
            TryCap(2, -1, 0, 0, 0, 0, 0, 0);
            TryCap(2, 1, 0, 0, 0, 0, 0, 0);
        }

        return caps;
    }

    // Unity Portal.cs:3971-4018 ShouldEmitLocalHoleUnionFace. The aperture's
    // traversable/front plane is deliberately omitted; only its side walls and
    // blind-recess back cap are collision geometry. Emitting the front plane
    // seals the portal, while emitting it for through-holes creates a false floor.
    private static bool ShouldEmitLocalHoleUnionFace(
        List<PortalHoleLocal> holes, Vector3 cellCenter, int faceAxis, float faceValue, Vector3 normal)
    {
        bool insideAtLeastOneHole = false;
        bool sideBoundary = false;
        bool blindBackBoundary = false;
        foreach (var hole in holes)
        {
            if (cellCenter.X < hole.Min.X || cellCenter.X > hole.Max.X ||
                cellCenter.Y < hole.Min.Y || cellCenter.Y > hole.Max.Y ||
                cellCenter.Z < hole.Min.Z || cellCenter.Z > hole.Max.Z)
                continue;

            insideAtLeastOneHole = true;
            if (hole.Axis != faceAxis)
            {
                if (MathF.Abs(faceValue - hole.Min[faceAxis]) <= Epsilon ||
                    MathF.Abs(faceValue - hole.Max[faceAxis]) <= Epsilon)
                    sideBoundary = true;
                continue;
            }

            if (hole.Through || MathF.Abs(faceValue - hole.FrontAxis) <= Epsilon)
                continue;

            float backFace = hole.FrontSign > 0 ? hole.Min[faceAxis] : hole.Max[faceAxis];
            if (MathF.Abs(faceValue - backFace) <= Epsilon &&
                Vector3.Dot(normal, AxisDirection(faceAxis) * hole.FrontSign) > 0.9f)
                blindBackBoundary = true;
        }
        return insideAtLeastOneHole && (sideBoundary || blindBackBoundary);
    }

    private static Vector3 InverseTransformPoint(Quaternion rot, Vector3 origin, Vector3 world) =>
        Vector3.Transform(world - origin, Quaternion.Conjugate(rot));

    private static Vector3 InverseTransformDirection(Quaternion rot, Vector3 world) =>
        Vector3.Transform(world, Quaternion.Conjugate(rot));

    private static Vector3 AxisDirection(int axis) => axis switch
    {
        1 => Vector3.UnitY,
        2 => Vector3.UnitZ,
        _ => Vector3.UnitX
    };

}