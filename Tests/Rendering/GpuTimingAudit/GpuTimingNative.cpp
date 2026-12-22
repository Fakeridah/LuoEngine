// Test-only wrapper around the frozen capture renderer. Timestamp commands bracket End's GPU work.
#define LuoRendererEnd LuoRendererEndUntimed
#include "CaptureNative.cpp"
#undef LuoRendererEnd

struct GpuTimingPair {
    ComPtr<ID3D11Query> start, end;
};
struct GpuTimingBatch {
    void* owner = nullptr;
    ComPtr<ID3D11Query> disjoint;
    std::vector<GpuTimingPair> pairs;
    size_t index = 0;
};
static thread_local std::unique_ptr<GpuTimingBatch> gpuTiming;

extern "C" LUO_API int32_t LUO_CALL LuoGpuTimingBegin(void* renderer, uint32_t count)
{
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (gpuTiming || count==0 || count>512) Fail("Invalid GPU timing batch");
        auto batch=std::make_unique<GpuTimingBatch>(); batch->owner=renderer;
        auto query=[&](D3D11_QUERY type) {
            D3D11_QUERY_DESC desc{type,0}; ComPtr<ID3D11Query> q;
            Check(r.device->CreateQuery(&desc,&q),"Create GPU timing query"); return q;
        };
        batch->disjoint=query(D3D11_QUERY_TIMESTAMP_DISJOINT);
        batch->pairs.resize(count);
        for(auto& pair:batch->pairs) { pair.start=query(D3D11_QUERY_TIMESTAMP); pair.end=query(D3D11_QUERY_TIMESTAMP); }
        r.context->Begin(batch->disjoint.Get()); gpuTiming=std::move(batch); return 1;
    });
}

extern "C" LUO_API void LUO_CALL LuoRendererEnd(void* renderer)
{
    if(!gpuTiming || gpuTiming->owner!=renderer || gpuTiming->index>=gpuTiming->pairs.size()) {
        LuoRendererEndUntimed(renderer); return;
    }
    auto& r=Get(renderer); auto& pair=gpuTiming->pairs[gpuTiming->index++];
    r.context->End(pair.start.Get());
    LuoRendererEndUntimed(renderer);
    r.context->End(pair.end.Get());
}

extern "C" LUO_API int32_t LUO_CALL LuoGpuTimingFinish(void* renderer, double* milliseconds, uint32_t count)
{
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if(!gpuTiming || gpuTiming->owner!=renderer) Fail("No GPU timing batch");
        auto batch=std::move(gpuTiming);
        r.context->End(batch->disjoint.Get()); r.context->Flush();
        if(!milliseconds || count!=batch->pairs.size() || batch->index!=count) Fail("Incomplete GPU timing batch");
        const ULONGLONG deadline=GetTickCount64()+60000;
        auto read=[&](ID3D11Query* query,void* data,UINT size) {
            for(;;) {
                HRESULT hr=r.context->GetData(query,data,size,D3D11_ASYNC_GETDATA_DONOTFLUSH);
                if(hr==S_OK) return;
                if(hr!=S_FALSE) Check(hr,"Read GPU timing query");
                if(GetTickCount64()>=deadline) Fail("GPU timing query timed out");
                Sleep(1);
            }
        };
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT clock{}; read(batch->disjoint.Get(),&clock,sizeof(clock));
        if(clock.Disjoint || !clock.Frequency) Fail("GPU timestamp clock was disjoint");
        for(size_t i=0;i<count;++i) {
            UINT64 start=0,end=0;
            read(batch->pairs[i].start.Get(),&start,sizeof(start)); read(batch->pairs[i].end.Get(),&end,sizeof(end));
            if(end<start) Fail("Invalid GPU timestamp order");
            milliseconds[i]=double(end-start)*1000.0/double(clock.Frequency);
        }
        return 1;
    });
}
