using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

/// <summary>Portal opening on a static host for brush carving (Unity <c>RebuildCarvedWall</c>).</summary>
public readonly record struct PortalCarveOpening(uint PortalId, uint HostEntityId, PortalFrame Frame);

/// <summary>Host entity whose static brushes were replaced by portal carve output.</summary>
public readonly record struct PortalCarvedHost(uint PortalId, uint HostEntityId, PortalFrame Frame);

/// <summary>Scene collider + transform for Unity-style box/mesh/world carve dispatch.</summary>
public readonly record struct PortalCarveHostContext(
    uint EntityId,
    uint Body,
    uint Layer,
    ShapeKind Kind,
    Vector3 Position,
    Quaternion Rotation,
    Vector3 Scale,
    Vector3 ColliderLocalCenter,
    Vector3 ColliderLocalHalfExtents,
    Vector3[]? MeshVerticesLocal,
    uint[]? MeshIndices);