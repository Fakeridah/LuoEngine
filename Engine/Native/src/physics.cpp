#include <Jolt/Jolt.h>
#include <Jolt/RegisterTypes.h>
#include <Jolt/Core/Factory.h>
#include <Jolt/Core/TempAllocator.h>
#include <Jolt/Core/JobSystemSingleThreaded.h>
#include <Jolt/Physics/PhysicsSystem.h>
#include <Jolt/Physics/Body/BodyCreationSettings.h>
#include <Jolt/Physics/Body/BodyFilter.h>
#include <Jolt/Physics/Collision/Shape/BoxShape.h>
#include <Jolt/Physics/Collision/Shape/SphereShape.h>
#include <Jolt/Physics/Collision/Shape/CapsuleShape.h>
#include <Jolt/Physics/Collision/Shape/MeshShape.h>
#include <Jolt/Physics/Collision/CollisionCollectorImpl.h>
#include <Jolt/Physics/Collision/ShapeCast.h>
#include <Jolt/Physics/Collision/RayCast.h>
#include <Jolt/Physics/Collision/CastResult.h>
#include <Jolt/Physics/Body/BodyLock.h>
#include "luo_api.h"
#include "luo_error.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <limits>
#include <mutex>
#include <string>
#include <unordered_map>

using namespace JPH;
static thread_local std::string lastError;
void LuoSetError(const char* message) { lastError = message ? message : ""; }
extern "C" uint32_t LUO_CALL LuoApiVersion() { return 1; }
extern "C" const char* LUO_CALL LuoLastError() { return lastError.c_str(); }

namespace {
std::once_flag initFlag;
void InitJolt() {
    std::call_once(initFlag, [] {
        RegisterDefaultAllocator();
        Factory::sInstance = new Factory();
        RegisterTypes();
    });
}
class BroadLayers final : public BroadPhaseLayerInterface {
public:
    uint GetNumBroadPhaseLayers() const override { return 2; }
    BroadPhaseLayer GetBroadPhaseLayer(ObjectLayer layer) const override { return BroadPhaseLayer(layer & 1); }
#if defined(JPH_EXTERNAL_PROFILE) || defined(JPH_PROFILE_ENABLED)
    const char* GetBroadPhaseLayerName(BroadPhaseLayer layer) const override { return layer == BroadPhaseLayer(0) ? "static" : "moving"; }
#endif
};
class PairFilter final : public ObjectLayerPairFilter {
    std::array<uint32_t, 32> masks;
public:
    PairFilter() { masks.fill(0xFFFFFFFFu); }
    bool ShouldCollide(ObjectLayer a, ObjectLayer b) const override {
        uint32_t layerA = uint32_t(a) >> 1;
        uint32_t layerB = uint32_t(b) >> 1;
        return layerA < masks.size() && layerB < masks.size() &&
            (masks[layerA] & (uint32_t(1) << layerB)) != 0;
    }
    uint32_t SetMask(uint32_t layer, uint32_t mask) {
        uint32_t changed = masks[layer] ^ mask;
        masks[layer] = mask;
        return changed;
    }
};
class BroadFilter final : public ObjectVsBroadPhaseLayerFilter {
public:
    bool ShouldCollide(ObjectLayer a, BroadPhaseLayer b) const override {
        return (a & 1) != 0 || b != BroadPhaseLayer(0);
    }
};
struct World {
    BroadLayers broad;
    PairFilter pairs;
    BroadFilter filter;
    TempAllocatorImpl temp{16 * 1024 * 1024};
    JobSystemSingleThreaded jobs{cMaxPhysicsJobs};
    PhysicsSystem system;
    std::unordered_map<uint32_t, int> bodies;
    World() { system.Init(65536, 0, 65536, 16384, broad, filter, pairs); }
    ~World() {
        auto& api = system.GetBodyInterface();
        for (auto [h, motion] : bodies) {
            BodyID id(h - 1);
            api.RemoveBody(id);
            api.DestroyBody(id);
        }
    }
    bool Has(uint32_t h) const { return h != 0 && bodies.find(h) != bodies.end(); }
    uint32_t Entity(BodyID id) const { return uint32_t(system.GetBodyInterface().GetUserData(id)); }
};
Vec3 V(LuoVec3 v) { return Vec3(v.x, v.y, v.z); }
RVec3 RV(LuoVec3 v) { return RVec3(v.x, v.y, v.z); }
Quat Q(LuoQuat q) { return Quat(q.x, q.y, q.z, q.w).Normalized(); }
LuoVec3 Out(Vec3 v) { return {v.GetX(), v.GetY(), v.GetZ()}; }
bool Fin(float f) { return std::isfinite(f); }
bool Valid(LuoVec3 v) { return Fin(v.x) && Fin(v.y) && Fin(v.z); }
bool Valid(LuoQuat q) {
    return Fin(q.x) && Fin(q.y) && Fin(q.z) && Fin(q.w) &&
        (q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w > 1e-10f);
}
bool Positive(LuoVec3 v) { return Valid(v) && v.x > 0 && v.y > 0 && v.z > 0; }
uint32_t Fail(const char* msg) { LuoSetError(msg); return 0; }
uint32_t Add(World* w, const Shape* shape, LuoVec3 p, LuoQuat q, int motion,
             uint32_t layer, int sensor, float friction, float restitution, float mass, uint32_t entity,
             const MassProperties* massOverride = nullptr) {
    if (!w || !shape || !Valid(p) || !Valid(q) || motion < 0 || motion > 2 || layer > 31 ||
        !Fin(friction) || friction < 0 || !Fin(restitution) || restitution < 0 || restitution > 1 ||
        !Fin(mass) || mass <= 0) return Fail("Invalid body parameters");
    auto type = motion == 0 ? EMotionType::Static : motion == 1 ? EMotionType::Kinematic : EMotionType::Dynamic;
    ObjectLayer objectLayer = ObjectLayer(layer * 2u + (motion == 0 ? 0u : 1u));
    BodyCreationSettings settings(shape, RV(p), Q(q), type, objectLayer);
    settings.mIsSensor = sensor != 0;
    settings.mFriction = friction;
    settings.mRestitution = restitution;
    settings.mUserData = (uint64_t(layer) << 32) | entity;
    if (motion == 2) {
        if (massOverride != nullptr) {
            settings.mOverrideMassProperties = EOverrideMassProperties::MassAndInertiaProvided;
            settings.mMassPropertiesOverride = *massOverride;
        } else {
            settings.mOverrideMassProperties = EOverrideMassProperties::CalculateInertia;
            settings.mMassPropertiesOverride.mMass = mass;
        }
    }
    BodyID id = w->system.GetBodyInterface().CreateAndAddBody(settings, motion == 0 ? EActivation::DontActivate : EActivation::Activate);
    if (id.IsInvalid()) return Fail("Jolt could not create body");
    uint32_t h = id.GetIndexAndSequenceNumber() + 1;
    w->bodies.emplace(h, motion);
    return h;
}
uint32_t AddMesh(World* w, const LuoVec3* vertices, int32_t vertexCount, const uint32_t* indices, int32_t indexCount,
                 LuoVec3 pos, LuoQuat rot, int motion, uint32_t layer, int sensor,
                 float friction, float restitution, float mass, uint32_t entity) {
    if (!w || !vertices || !indices || vertexCount < 3 || indexCount < 3 || indexCount % 3 != 0)
        return Fail("Invalid mesh data");
    if (!Valid(pos) || !Valid(rot) || motion < 0 || motion > 2 || layer > 31 ||
        !Fin(friction) || friction < 0 || !Fin(restitution) || restitution < 0 || restitution > 1 ||
        !Fin(mass) || mass <= 0) return Fail("Invalid body parameters");
    TriangleList triangles;
    const float big = std::numeric_limits<float>::max();
    Vec3 lo(big, big, big), hi(-big, -big, -big);
    for (int32_t i = 0; i < indexCount; i += 3) {
        uint32_t a = indices[i], b = indices[i+1], c = indices[i+2];
        if (a >= uint32_t(vertexCount) || b >= uint32_t(vertexCount) || c >= uint32_t(vertexCount) ||
            !Valid(vertices[a]) || !Valid(vertices[b]) || !Valid(vertices[c])) return Fail("Invalid mesh triangle");
        Vec3 va = V(vertices[a]), vb = V(vertices[b]), vc = V(vertices[c]);
        if ((vb - va).Cross(vc - va).LengthSq() > 1e-12f) triangles.emplace_back(va, vb, vc);
    }
    if (triangles.empty()) return Fail("Mesh has no valid triangles");
    for (int32_t i = 0; i < vertexCount; ++i) {
        if (!Valid(vertices[i])) continue;
        Vec3 v = V(vertices[i]);
        lo = Vec3::sMin(lo, v);
        hi = Vec3::sMax(hi, v);
    }
    MeshShapeSettings settings(triangles);
    auto result = settings.Create();
    if (result.HasError()) { LuoSetError(result.GetError().c_str()); return 0; }
    // MeshShape has no analytic mass properties. For moving meshes use the
    // mesh AABB as a solid-box inertia approximation scaled to the requested mass.
    MassProperties props;
    if (motion == 2) {
        Vec3 size = Vec3::sMax(hi - lo, Vec3(1e-3f, 1e-3f, 1e-3f));
        float volume = size.GetX() * size.GetY() * size.GetZ();
        props.SetMassAndInertiaOfSolidBox(size, mass / volume);
        props.mMass = mass;
    }
    return Add(w, result.Get(), pos, rot, motion, layer, sensor, friction, restitution, mass, entity,
        motion == 2 ? &props : nullptr);
}
class QueryFilter final : public BodyFilter {
    uint32_t mask, ignore;
    bool sensors;
public:
    QueryFilter(uint32_t m, uint32_t i, int s) : mask(m), ignore(i), sensors(s != 0) {}
    bool ShouldCollide(const BodyID& id) const override { return id.GetIndexAndSequenceNumber() + 1 != ignore; }
    bool ShouldCollideLocked(const Body& body) const override {
        uint32_t layer = uint32_t(body.GetUserData() >> 32);
        return layer < 32 && (mask & (uint32_t(1) << layer)) != 0 && (sensors || !body.IsSensor());
    }
};
LuoHit Hit(World& w, BodyID id, float fraction, float depth, Vec3 normal, Vec3 point) {
    return {id.GetIndexAndSequenceNumber() + 1, w.Entity(id), fraction, std::max(0.0f, depth),
        Out(normal.NormalizedOr(Vec3::sAxisY())), Out(point), 1};
}
int InvalidQuery(LuoHit* hit) {
    if (hit) *hit = {};
    LuoSetError("Invalid physics query");
    return -1;
}
}

extern "C" void* LUO_CALL LuoPhysicsCreate() {
    try { InitJolt(); return new World(); }
    catch (...) { LuoSetError("Could not create physics world"); return nullptr; }
}
extern "C" int32_t LUO_CALL LuoPhysicsSetLayerCollisionMask(void* p, uint32_t layer, uint32_t mask) {
    auto* w = static_cast<World*>(p);
    if (!w || layer >= 32) {
        LuoSetError("Invalid physics layer collision mask");
        return 0;
    }
    uint32_t changed = w->pairs.SetMask(layer, mask);
    if (changed != 0) {
        // Cached contacts and sleeping bodies must see the new filter on the next step.
        auto& api = w->system.GetBodyInterface();
        for (auto [handle, motion] : w->bodies) {
            if (motion == 0) continue;
            BodyID id(handle - 1);
            uint32_t bodyLayer = uint32_t(api.GetObjectLayer(id)) >> 1;
            if (bodyLayer == layer || (changed & (uint32_t(1) << bodyLayer)) != 0) {
                api.InvalidateContactCache(id);
                api.ActivateBody(id);
            }
        }
    }
    return 1;
}
extern "C" void LUO_CALL LuoPhysicsDestroy(void* p) { delete static_cast<World*>(p); }
extern "C" uint32_t LUO_CALL LuoPhysicsAddBox(void* p, LuoVec3 pos, LuoQuat rot, LuoVec3 half,
    int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity) {
    if (!Positive(half)) return Fail("Box half extents must be positive");
    RefConst<Shape> shape = new BoxShape(V(half), 0.0f);
    return Add(static_cast<World*>(p), shape, pos, rot, motion, layer, sensor, friction, restitution, mass, entity);
}
extern "C" uint32_t LUO_CALL LuoPhysicsAddSphere(void* p, LuoVec3 pos, LuoQuat rot, float radius,
    int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity) {
    if (!Fin(radius) || radius <= 0) return Fail("Sphere radius must be positive");
    RefConst<Shape> shape = new SphereShape(radius);
    return Add(static_cast<World*>(p), shape, pos, rot, motion, layer, sensor, friction, restitution, mass, entity);
}
extern "C" uint32_t LUO_CALL LuoPhysicsAddCapsule(void* p, LuoVec3 pos, LuoQuat rot, float radius, float halfCylinder,
    int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity) {
    if (!Fin(radius) || radius <= 0 || !Fin(halfCylinder) || halfCylinder < 0) return Fail("Invalid capsule dimensions");
    RefConst<Shape> shape = halfCylinder > 0 ? static_cast<Shape*>(new CapsuleShape(halfCylinder, radius))
                                             : static_cast<Shape*>(new SphereShape(radius));
    return Add(static_cast<World*>(p), shape, pos, rot, motion, layer, sensor, friction, restitution, mass, entity);
}
extern "C" uint32_t LUO_CALL LuoPhysicsAddMesh(void* p, const LuoVec3* vertices, int32_t vertexCount,
    const uint32_t* indices, int32_t indexCount, LuoVec3 pos, LuoQuat rot, uint32_t layer, int32_t sensor, uint32_t entity) {
    return AddMesh(static_cast<World*>(p), vertices, vertexCount, indices, indexCount, pos, rot, 0, layer, sensor, .5f, 0, 1, entity);
}
extern "C" uint32_t LUO_CALL LuoPhysicsAddMeshEx(void* p, const LuoVec3* vertices, int32_t vertexCount,
    const uint32_t* indices, int32_t indexCount, LuoVec3 pos, LuoQuat rot, int32_t motion, uint32_t layer,
    int32_t sensor, float friction, float restitution, float mass, uint32_t entity) {
    return AddMesh(static_cast<World*>(p), vertices, vertexCount, indices, indexCount, pos, rot, motion, layer, sensor,
        friction, restitution, mass, entity);
}
extern "C" void LUO_CALL LuoPhysicsRemove(void* p, uint32_t h) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h)) return;
    BodyID id(h - 1);
    auto& api = w->system.GetBodyInterface();
    api.RemoveBody(id); api.DestroyBody(id); w->bodies.erase(h);
}
extern "C" int32_t LUO_CALL LuoPhysicsSetPose(void* p, uint32_t h, LuoVec3 pos, LuoQuat rot) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || !Valid(pos) || !Valid(rot)) return int32_t(Fail("Invalid body pose"));
    w->system.GetBodyInterface().SetPositionAndRotation(BodyID(h - 1), RV(pos), Q(rot),
        w->bodies.at(h) == 0 ? EActivation::DontActivate : EActivation::Activate);
    return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsGetPose(void* p, uint32_t h, LuoVec3* pos, LuoQuat* rot) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || !pos || !rot) return int32_t(Fail("Invalid body handle"));
    RVec3 v; Quat q;
    w->system.GetBodyInterface().GetPositionAndRotation(BodyID(h - 1), v, q);
    *pos = {float(v.GetX()), float(v.GetY()), float(v.GetZ())};
    *rot = {q.GetX(), q.GetY(), q.GetZ(), q.GetW()};
    return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsSetVelocity(void* p, uint32_t h, LuoVec3 v) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || w->bodies.at(h) == 0 || !Valid(v)) return int32_t(Fail("Invalid velocity"));
    w->system.GetBodyInterface().SetLinearVelocity(BodyID(h - 1), V(v)); return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsGetVelocity(void* p, uint32_t h, LuoVec3* v) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || !v) return int32_t(Fail("Invalid body handle"));
    *v = Out(w->system.GetBodyInterface().GetLinearVelocity(BodyID(h - 1))); return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsSetAngularVelocity(void* p, uint32_t h, LuoVec3 v) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || w->bodies.at(h) == 0 || !Valid(v)) return int32_t(Fail("Invalid angular velocity"));
    w->system.GetBodyInterface().SetAngularVelocity(BodyID(h - 1), V(v)); return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsGetAngularVelocity(void* p, uint32_t h, LuoVec3* v) {
    auto* w = static_cast<World*>(p);
    if (!w || !w->Has(h) || !v) return int32_t(Fail("Invalid body handle"));
    *v = Out(w->system.GetBodyInterface().GetAngularVelocity(BodyID(h - 1))); return 1;
}
extern "C" void LUO_CALL LuoPhysicsSetGravity(void* p, LuoVec3 v) {
    auto* w = static_cast<World*>(p);
    if (w && Valid(v)) w->system.SetGravity(V(v));
}
extern "C" int32_t LUO_CALL LuoPhysicsStep(void* p, float dt) {
    auto* w = static_cast<World*>(p);
    if (!w || !Fin(dt) || dt <= 0 || dt > .25f) return int32_t(Fail("Invalid physics timestep"));
    auto result = w->system.Update(dt, 1, &w->temp, &w->jobs);
    if (result != EPhysicsUpdateError::None) return int32_t(Fail("Jolt update capacity exceeded"));
    return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsRay(void* p, LuoVec3 origin, LuoVec3 delta, uint32_t mask,
    uint32_t ignore, int32_t sensors, LuoHit* hit) {
    auto* w = static_cast<World*>(p);
    if (!w || !hit || !Valid(origin) || !Valid(delta) || V(delta).LengthSq() < 1e-12f) return InvalidQuery(hit);
    *hit = {};
    // The fast single-hit overload always includes triangle back faces. Use the
    // configurable collector so mesh queries honor the project's front-face policy.
    RayCastSettings settings;
    settings.SetBackFaceMode(EBackFaceMode::IgnoreBackFaces);
    settings.mTreatConvexAsSolid = false; // Unity rays do not hit a collider containing the origin.
    ClosestHitCollisionCollector<CastRayCollector> collector;
    QueryFilter filter(mask, ignore, sensors);
    w->system.GetNarrowPhaseQuery().CastRay(RRayCast(RV(origin), V(delta)), settings, collector, {}, {}, filter);
    if (!collector.HadHit()) return 0;
    const auto& result = collector.mHit;
    BodyLockRead lock(w->system.GetBodyLockInterface(), result.mBodyID);
    if (!lock.Succeeded()) return 0;
    RVec3 point = RV(origin) + result.mFraction * V(delta);
    Vec3 normal = lock.GetBody().GetWorldSpaceSurfaceNormal(result.mSubShapeID2, point);
    *hit = {result.mBodyID.GetIndexAndSequenceNumber() + 1, uint32_t(lock.GetBody().GetUserData()), result.mFraction, 0, Out(normal), {float(point.GetX()), float(point.GetY()), float(point.GetZ())}, 1};
    return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsSweepBox(void* p, LuoVec3 center, LuoVec3 half, LuoQuat rot, LuoVec3 delta,
    uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hit) {
    auto* w = static_cast<World*>(p);
    if (!w || !hit || !Valid(center) || !Positive(half) || !Valid(rot) || !Valid(delta) || V(delta).LengthSq() < 1e-12f)
        return InvalidQuery(hit);
    *hit = {};
    RefConst<Shape> shape = new BoxShape(V(half), 0.0f);
    RShapeCast cast = RShapeCast::sFromWorldTransform(shape, Vec3::sOne(), RMat44::sRotationTranslation(Q(rot), RV(center)), V(delta));
    ShapeCastSettings settings;
    settings.mReturnDeepestPoint = true;
    settings.SetBackFaceMode(EBackFaceMode::CollideWithBackFaces);
    ClosestHitCollisionCollector<CastShapeCollector> collector;
    QueryFilter filter(mask, ignore, sensors);
    w->system.GetNarrowPhaseQuery().CastShape(cast, settings, RVec3::sZero(), collector, {}, {}, filter);
    if (!collector.HadHit()) return 0;
    auto& r = collector.mHit;
    *hit = Hit(*w, r.mBodyID2, r.mFraction, r.mPenetrationDepth, -r.mPenetrationAxis, r.mContactPointOn2);
    return 1;
}
extern "C" int32_t LUO_CALL LuoPhysicsOverlapBox(void* p, LuoVec3 center, LuoVec3 half, LuoQuat rot,
    uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hits, int32_t capacity) {
    auto* w = static_cast<World*>(p);
    if (!w || !Valid(center) || !Positive(half) || !Valid(rot) || capacity < 0 || (capacity > 0 && !hits))
        return InvalidQuery(nullptr);
    RefConst<Shape> shape = new BoxShape(V(half), 0.0f);
    CollideShapeSettings settings;
    settings.mBackFaceMode = EBackFaceMode::CollideWithBackFaces;
    AllHitCollisionCollector<CollideShapeCollector> collector;
    QueryFilter filter(mask, ignore, sensors);
    w->system.GetNarrowPhaseQuery().CollideShape(shape, Vec3::sOne(), RMat44::sRotationTranslation(Q(rot), RV(center)),
        settings, RVec3::sZero(), collector, {}, {}, filter);
    // A mesh can yield multiple triangle hits. Return one deepest hit per body.
    std::unordered_map<uint32_t, const CollideShapeResult*> unique;
    for (const auto& r : collector.mHits) {
        uint32_t h = r.mBodyID2.GetIndexAndSequenceNumber() + 1;
        auto it = unique.find(h);
        if (it == unique.end() || r.mPenetrationDepth > it->second->mPenetrationDepth) unique[h] = &r;
    }
    int32_t count = 0;
    for (auto [h, ptr] : unique) {
        const auto& r = *ptr;
        if (count < capacity) hits[count] = Hit(*w, r.mBodyID2, 0, r.mPenetrationDepth, -r.mPenetrationAxis, r.mContactPointOn2);
        ++count;
    }
    return count;
}

#include "physics_queries.inc"
