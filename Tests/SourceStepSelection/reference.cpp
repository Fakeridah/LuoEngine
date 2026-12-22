// The Source StepMove function is extracted verbatim by Run.py.
#include <algorithm>
#include "clip_constants.inc"

struct Vector {
    float x, y, z;
    float operator[](int i) const { return i == 0 ? x : i == 1 ? y : z; }
};
static void VectorCopy(const Vector& from, Vector& to) { to = from; }
struct trace_t {
    struct { Vector normal; } plane{};
    bool startsolid = false, allsolid = false;
    Vector endpos{};
};
struct MoveData {
    Vector origin{}, m_vecVelocity{};
    float m_outStepHeight = 0;
    Vector GetAbsOrigin() const { return origin; }
    void SetAbsOrigin(Vector value) { origin = value; }
};
struct Player {
    struct { bool m_bAllowAutoMovement = true; float m_flStepSize = 18; } m_Local;
};
constexpr int COLLISION_GROUP_PLAYER_MOVEMENT = 0;
class CGameMovement {
    MoveData data;
    Player owner;
    int moves = 0, traces = 0;
    float downX, upX;
public:
    MoveData* mv = &data;
    Player* player = &owner;
    CGameMovement(float ordinary, float raised) : downX(ordinary), upX(raised) {
        data.m_vecVelocity = {3, 0, 0};
    }
    int PlayerSolidMask() { return 0; }
    void TryPlayerMove(Vector* = nullptr, trace_t* = nullptr) {
        if (moves++ == 0) {
            data.origin = {downX, 0, 0};
            data.m_vecVelocity = {1, 0, -0.4f};
        } else {
            data.origin.x = upX;
            data.m_vecVelocity = {3, 0, 0};
        }
    }
    void TracePlayerBBox(const Vector& start, const Vector& end, int, int, trace_t& trace) {
        float fraction = traces++ == 0 ? 1.0f : 0.5f;
        trace.endpos = {start.x + (end.x - start.x) * fraction,
                        start.y + (end.y - start.y) * fraction,
                        start.z + (end.z - start.z) * fraction};
        trace.plane.normal = {0, 0, 1};
    }
    void StepMove(Vector& destination, trace_t& trace);
};
#include "step_reference.inc"

extern "C" __declspec(dllexport) int __cdecl RunStep(float ordinaryX, float raisedX) {
    CGameMovement movement(ordinaryX, raisedX);
    Vector destination{};
    trace_t trace{};
    movement.StepMove(destination, trace);
    return movement.mv->m_vecVelocity.x == 3.0f ? 1 : 0;
}
