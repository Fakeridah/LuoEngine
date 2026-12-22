// Multi-hit box casts use one nearest contact per body.
extern "C" int32_t LUO_CALL LuoPhysicsSweepBoxAll(void* p, LuoVec3 center, LuoVec3 half, LuoQuat rot, LuoVec3 delta,
    uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hits, int32_t capacity) {
    auto* w = static_cast<World*>(p);
    if (!w || !Valid(center) || !Positive(half) || !Valid(rot) || !Valid(delta) ||
        V(delta).LengthSq() < 1e-12f || capacity < 0 || (capacity > 0 && !hits))
        return InvalidQuery(nullptr);
    RefConst<Shape> shape = new BoxShape(V(half), 0.0f);
    RShapeCast cast = RShapeCast::sFromWorldTransform(shape, Vec3::sOne(), RMat44::sRotationTranslation(Q(rot), RV(center)), V(delta));
    ShapeCastSettings settings;
    settings.mReturnDeepestPoint = true;
    settings.SetBackFaceMode(EBackFaceMode::CollideWithBackFaces);
    AllHitCollisionCollector<CastShapeCollector> collector;
    QueryFilter filter(mask, ignore, sensors);
    w->system.GetNarrowPhaseQuery().CastShape(cast, settings, RVec3::sZero(), collector, {}, {}, filter);
    std::unordered_map<uint32_t, const ShapeCastResult*> unique;
    for (const auto& r : collector.mHits) {
        uint32_t h = r.mBodyID2.GetIndexAndSequenceNumber() + 1;
        auto it = unique.find(h);
        if (it == unique.end() || r.GetEarlyOutFraction() < it->second->GetEarlyOutFraction()) unique[h] = &r;
    }
    int32_t count = 0;
    for (auto [h, ptr] : unique) {
        const auto& r = *ptr;
        if (count < capacity) hits[count] = Hit(*w, r.mBodyID2, r.mFraction, r.mPenetrationDepth, -r.mPenetrationAxis, r.mContactPointOn2);
        ++count;
    }
    return count;
}
