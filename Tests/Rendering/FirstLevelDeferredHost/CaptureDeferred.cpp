// Compile against the frozen renderer through its existing capture library.
#include "CaptureNative.cpp"

extern "C" LUO_API int32_t LUO_CALL LuoCaptureGetMainGBuffer(
    void* renderer, int32_t* width, int32_t* height, int32_t* samples,
    int32_t* precise, int32_t* draws)
{
    return Safe<int32_t>(0, [&] {
        auto& r = Get(renderer); r.Idle();
        if (!width || !height || !samples || !precise || !draws || r.frame.target != 0)
            Fail("Invalid main GBuffer query");
        auto it = r.gbuffers.find(0);
        if (it == r.gbuffers.end()) Fail("Main GBuffer was not created");
        const auto& set = it->second;
        for (int i = 0; i < 3; ++i)
            if (!set.buffers[i].texture || !set.buffers[i].rtv || !set.buffers[i].srv ||
                set.buffers[i].width != set.buffers[0].width || set.buffers[i].height != set.buffers[0].height)
                Fail("Incomplete main GBuffer");
        *width = static_cast<int32_t>(set.buffers[0].width);
        *height = static_cast<int32_t>(set.buffers[0].height);
        *samples = static_cast<int32_t>(set.samples);
        *precise = set.fullPrecision ? 1 : 0;
        *draws = static_cast<int32_t>(r.draws.size());
        return 1;
    });
}
