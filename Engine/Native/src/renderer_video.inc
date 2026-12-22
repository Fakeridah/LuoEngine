// Media Foundation decoding and video texture extensions.
#include "media_foundation.h"
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <propvarutil.h>
#include <emmintrin.h>

namespace {
struct VideoReader {
    DWORD thread=GetCurrentThreadId();
    bool comOwned=false, mfStarted=false;
    ComPtr<IMFSourceReader> reader;
    LuoVideoInfo info{};
    LONG stride=0;
    UINT codedWidth=0,codedHeight=0,cropX=0,cropY=0;
    void Configure(IMFMediaType* type,bool initial) {
        UINT32 w=0,h=0,rawStride=0,used=0; GUID subtype{};
        Check(MFGetAttributeSize(type,MF_MT_FRAME_SIZE,&w,&h),"Get video dimensions");
        Check(type->GetGUID(MF_MT_SUBTYPE,&subtype),"Get video subtype");
        if (!IsEqualGUID(subtype,MFVideoFormat_RGB32) || !w || !h || w>8192 || h>8192)
            Fail("Unsupported video output format");
        UINT32 x=0,y=0,visibleW=w,visibleH=h; MFVideoArea area{};
        HRESULT ap=type->GetBlob(MF_MT_MINIMUM_DISPLAY_APERTURE,(UINT8*)&area,sizeof(area),&used);
        if (FAILED(ap)) ap=type->GetBlob(MF_MT_GEOMETRIC_APERTURE,(UINT8*)&area,sizeof(area),&used);
        if (SUCCEEDED(ap)) {
            if (used!=sizeof(area) || area.OffsetX.value<0 || area.OffsetY.value<0 || area.OffsetX.fract || area.OffsetY.fract ||
                area.Area.cx<=0 || area.Area.cy<=0) Fail("Unsupported video display aperture");
            x=UINT32(area.OffsetX.value); y=UINT32(area.OffsetY.value);
            visibleW=UINT32(area.Area.cx); visibleH=UINT32(area.Area.cy);
            if (x>w || y>h || visibleW>w-x || visibleH>h-y) Fail("Invalid video display aperture");
        }
        if (uint64_t(visibleW)*visibleH>16777216ull) Fail("Unsupported video dimensions");
        if (initial) { info.width=int32_t(visibleW); info.height=int32_t(visibleH); }
        else if (visibleW!=UINT32(info.width) || visibleH!=UINT32(info.height))
            Fail("Video display dimensions changed during playback");
        codedWidth=w; codedHeight=h; cropX=x; cropY=y;
        if (SUCCEEDED(type->GetUINT32(MF_MT_DEFAULT_STRIDE,&rawStride))) stride=LONG(rawStride);
        else Check(LuoMediaFoundation().GetStrideForBitmapInfoHeader(MFVideoFormat_RGB32.Data1,w,&stride),"Get video stride");
    }
    void Thread() const { if (thread!=GetCurrentThreadId()) Fail("Video reader called from a different thread"); }
    ~VideoReader() {
        reader.Reset();
        if (mfStarted) LuoMediaFoundation().Shutdown();
        if (comOwned) CoUninitialize();
    }
    void Open(const wchar_t* path) {
        if (!path || !*path) Fail("Invalid video path");
        if (!LuoMediaFoundation().Available()) Fail("Windows Media Foundation is unavailable");
        HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
        if (SUCCEEDED(hr)) comOwned=true;
        else if (hr!=RPC_E_CHANGED_MODE) Check(hr,"Initialize video COM");
        Check(LuoMediaFoundation().Startup(MF_VERSION,MFSTARTUP_FULL),"Start Media Foundation"); mfStarted=true;
        ComPtr<IMFAttributes> attributes;
        Check(LuoMediaFoundation().CreateAttributes(&attributes,1),"Create video attributes");
        Check(attributes->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING,TRUE),"Enable video processing");
        Check(LuoMediaFoundation().CreateSourceReaderFromURL(path,attributes.Get(),&reader),"Open video");
        Check(reader->SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS,FALSE),"Deselect video streams");
        Check(reader->SetStreamSelection(MF_SOURCE_READER_FIRST_VIDEO_STREAM,TRUE),"Select video stream");
        ComPtr<IMFMediaType> requested, actual;
        Check(LuoMediaFoundation().CreateMediaType(&requested),"Create video type");
        Check(requested->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video),"Set video type");
        Check(requested->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_RGB32),"Set video format");
        Check(reader->SetCurrentMediaType(MF_SOURCE_READER_FIRST_VIDEO_STREAM,nullptr,requested.Get()),"Decode RGB video");
        Check(reader->GetCurrentMediaType(MF_SOURCE_READER_FIRST_VIDEO_STREAM,&actual),"Get video format");
        Configure(actual.Get(),true);
        PROPVARIANT duration; PropVariantInit(&duration);
        hr=reader->GetPresentationAttribute(MF_SOURCE_READER_MEDIASOURCE,MF_PD_DURATION,&duration);
        if (SUCCEEDED(hr)) {
            if (duration.vt==VT_UI8) info.duration100ns=int64_t(duration.uhVal.QuadPart);
            else if (duration.vt==VT_I8) info.duration100ns=duration.hVal.QuadPart;
        }
        PropVariantClear(&duration);
        if (info.duration100ns<0) info.duration100ns=0;
    }
    void CopyRows(const BYTE* scan,LONG pitch,uint8_t* dst) const {
        int64_t rowBytes=int64_t(info.width)*4;
        if (!scan || std::abs(int64_t(pitch))<int64_t(codedWidth)*4) Fail("Invalid video row pitch");
        for (int y=0;y<info.height;++y) {
            const BYTE* src=scan+(int64_t(y)+cropY)*pitch+size_t(cropX)*4;
            uint8_t* out=dst+size_t(y)*size_t(rowBytes);
            // SSE2 is available on the supported Windows x64 target.
            const __m128i blue=_mm_set1_epi32(0x000000ff), green=_mm_set1_epi32(0x0000ff00);
            const __m128i red=_mm_set1_epi32(0x00ff0000), alpha=_mm_set1_epi32(-16777216);
            int x=0;
            for (;x+4<=info.width;x+=4,src+=16,out+=16) {
                __m128i p=_mm_loadu_si128(reinterpret_cast<const __m128i*>(src));
                __m128i r=_mm_srli_epi32(_mm_and_si128(p,red),16);
                __m128i b=_mm_slli_epi32(_mm_and_si128(p,blue),16);
                __m128i g=_mm_and_si128(p,green);
                __m128i rgba=_mm_or_si128(_mm_or_si128(r,b),_mm_or_si128(g,alpha));
                _mm_storeu_si128(reinterpret_cast<__m128i*>(out),rgba);
            }
            for (;x<info.width;++x,src+=4,out+=4) {
                out[0]=src[2]; out[1]=src[1]; out[2]=src[0]; out[3]=255;
            }
        }
    }
    int Read(uint8_t* dst,size_t capacity,int64_t* timestamp) {
        Thread();
        size_t required=size_t(info.width)*size_t(info.height)*4;
        if (!dst || !timestamp || capacity<required) Fail("Invalid video output buffer");
        for (int attempts=0;attempts<1000;++attempts) {
            DWORD flags=0; LONGLONG time=0; ComPtr<IMFSample> sample;
            Check(reader->ReadSample(MF_SOURCE_READER_FIRST_VIDEO_STREAM,0,nullptr,&flags,&time,&sample),"Read video frame");
            if (flags & MF_SOURCE_READERF_ERROR) Fail("Video stream reported an error");
            if (flags & (MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED|MF_SOURCE_READERF_NATIVEMEDIATYPECHANGED)) {
                ComPtr<IMFMediaType> actual;
                Check(reader->GetCurrentMediaType(MF_SOURCE_READER_FIRST_VIDEO_STREAM,&actual),"Get changed video format");
                Configure(actual.Get(),false);
            }
            if (sample) {
                ComPtr<IMFMediaBuffer> buffer;
                Check(sample->ConvertToContiguousBuffer(&buffer),"Get video buffer");
                ComPtr<IMF2DBuffer> twoD;
                if (SUCCEEDED(buffer.As(&twoD))) {
                    BYTE* scan=nullptr; LONG pitch=0;
                    Check(twoD->Lock2D(&scan,&pitch),"Lock video rows");
                    try { CopyRows(scan,pitch,dst); } catch (...) { twoD->Unlock2D(); throw; }
                    Check(twoD->Unlock2D(),"Unlock video rows");
                } else {
                    BYTE* data=nullptr; DWORD length=0;
                    Check(buffer->Lock(&data,nullptr,&length),"Lock video buffer");
                    try {
                        int64_t pitch=std::abs(int64_t(stride));
                        int64_t needed=pitch*(codedHeight-1)+int64_t(codedWidth)*4;
                        if (!data || !pitch || needed>length) Fail("Invalid video buffer length");
                        const BYTE* scan=stride<0 ? data+pitch*(codedHeight-1) : data;
                        CopyRows(scan,stride,dst);
                    } catch (...) { buffer->Unlock(); throw; }
                    Check(buffer->Unlock(),"Unlock video buffer");
                }
                *timestamp=std::max<int64_t>(0,time); return 1;
            }
            if (flags & MF_SOURCE_READERF_ENDOFSTREAM) return 0;
        }
        Fail("Video reader produced too many empty samples");
    }
    void Seek(int64_t position) {
        Thread(); if (position<0) Fail("Invalid video position");
        PROPVARIANT p; PropVariantInit(&p); p.vt=VT_I8; p.hVal.QuadPart=position;
        Check(reader->SetCurrentPosition(GUID_NULL,p),"Seek video");
    }
};
VideoReader& Video(void* p) { if (!p) Fail("Null video reader"); return *static_cast<VideoReader*>(p); }
}
extern "C" {
void* LUO_CALL LuoVideoOpen(const wchar_t* path,LuoVideoInfo* info) {
    return Safe<void*>(nullptr,[&]() -> void* {
        if (!info) Fail("Null video information");
        auto v=std::make_unique<VideoReader>(); v->Open(path); *info=v->info; return v.release();
    });
}
int32_t LUO_CALL LuoVideoRead(void* video,uint8_t* rgba,size_t capacity,int64_t* time) {
    return Safe<int32_t>(-1,[&] { return Video(video).Read(rgba,capacity,time); });
}
int32_t LUO_CALL LuoVideoSeek(void* video,int64_t position) {
    return Safe<int32_t>(0,[&] { Video(video).Seek(position); return 1; });
}
void LUO_CALL LuoVideoClose(void* video) {
    Safe<int>(0,[&] { if (video) { auto& v=Video(video); v.Thread(); delete &v; } return 1; });
}
}
