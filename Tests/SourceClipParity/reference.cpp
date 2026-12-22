#include <algorithm>

// The included Source function is extracted verbatim by Run.py.
struct Vector {
    float data[3];
    float& operator[](int i) { return data[i]; }
    const float& operator[](int i) const { return data[i]; }
    Vector& operator-=(const Vector& other) {
        for (int i = 0; i < 3; ++i) data[i] -= other.data[i];
        return *this;
    }
    friend Vector operator*(const Vector& v, float scale) {
        return {{v[0] * scale, v[1] * scale, v[2] * scale}};
    }
};

static float DotProduct(const Vector& a, const Vector& b) {
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}

#define MIN(a, b) ((a) < (b) ? (a) : (b))
#include "clip_constants.inc"

class CGameMovement {
public:
    int ClipVelocity(Vector& in, Vector& normal, Vector& out, float overbounce);
};

#include "clip_reference.inc"

extern "C" __declspec(dllexport) int __cdecl RunClip(
    Vector velocity, Vector normal, float overbounce, Vector* output) {
    CGameMovement movement;
    return movement.ClipVelocity(velocity, normal, *output, overbounce);
}
