// Generates a small, known H.264 fixture using Windows Media Foundation.
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <cstdio>
#include <filesystem>
#include <stdexcept>
using Microsoft::WRL::ComPtr;
static void Check(HRESULT hr,const char* op) {
    if (FAILED(hr)) { char msg[128]; std::snprintf(msg,sizeof(msg),"%s: 0x%08lX",op,(unsigned long)hr); throw std::runtime_error(msg); }
}
int wmain(int argc,wchar_t** argv) {
    if (argc!=2 || std::filesystem::exists(argv[1])) {
        std::fprintf(stderr,"Usage: LuoVideoFixture <new output.mp4>\n"); return 2;
    }
    HRESULT co=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if (FAILED(co)) return 1;
    bool started=false;
    int result=1;
    try {
        Check(MFStartup(MF_VERSION),"MFStartup"); started=true;
        {
            constexpr UINT32 W=96,H=64;
            ComPtr<IMFSinkWriter> writer;
            Check(MFCreateSinkWriterFromURL(argv[1],nullptr,nullptr,&writer),"Create writer");
            ComPtr<IMFMediaType> output,input;
            Check(MFCreateMediaType(&output),"Create output type");
            Check(output->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video),"Output major type");
            Check(output->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_H264),"Output codec");
            Check(output->SetUINT32(MF_MT_AVG_BITRATE,1000000),"Output bitrate");
            Check(output->SetUINT32(MF_MT_INTERLACE_MODE,MFVideoInterlace_Progressive),"Output interlace");
            Check(MFSetAttributeSize(output.Get(),MF_MT_FRAME_SIZE,W,H),"Output size");
            Check(MFSetAttributeRatio(output.Get(),MF_MT_FRAME_RATE,10,1),"Output rate");
            Check(MFSetAttributeRatio(output.Get(),MF_MT_PIXEL_ASPECT_RATIO,1,1),"Output aspect");
            DWORD stream=0; Check(writer->AddStream(output.Get(),&stream),"Add video stream");
            Check(MFCreateMediaType(&input),"Create input type");
            Check(input->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video),"Input major type");
            Check(input->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_NV12),"Input format");
            Check(input->SetUINT32(MF_MT_INTERLACE_MODE,MFVideoInterlace_Progressive),"Input interlace");
            Check(MFSetAttributeSize(input.Get(),MF_MT_FRAME_SIZE,W,H),"Input size");
            Check(MFSetAttributeRatio(input.Get(),MF_MT_FRAME_RATE,10,1),"Input rate");
            Check(MFSetAttributeRatio(input.Get(),MF_MT_PIXEL_ASPECT_RATIO,1,1),"Input aspect");
            Check(input->SetUINT32(MF_MT_YUV_MATRIX,MFVideoTransferMatrix_BT601),"Input matrix");
            Check(input->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE,MFNominalRange_16_235),"Input range");
            Check(writer->SetInputMediaType(stream,input.Get(),nullptr),"Set input type");
            Check(writer->BeginWriting(),"Begin writing");
            const BYTE yuv[4][3]={{81,90,240},{145,54,34},{41,240,110},{235,128,128}};
            for (int frame=0;frame<8;++frame) {
                ComPtr<IMFMediaBuffer> buffer; Check(MFCreateMemoryBuffer(W*H*3/2,&buffer),"Allocate frame");
                BYTE* data=nullptr; Check(buffer->Lock(&data,nullptr,nullptr),"Lock frame");
                for (UINT32 y=0;y<H;++y) for(UINT32 x=0;x<W;++x) {
                    int quadrant=(y>=H/2?2:0)+(x>=W/2?1:0);
                    data[y*W+x]=yuv[(quadrant+frame)%4][0];
                }
                BYTE* uv=data+W*H;
                for (UINT32 y=0;y<H/2;++y) for(UINT32 x=0;x<W;x+=2) {
                    int quadrant=(y>=H/4?2:0)+(x>=W/2?1:0);
                    uv[y*W+x]=yuv[(quadrant+frame)%4][1]; uv[y*W+x+1]=yuv[(quadrant+frame)%4][2];
                }
                Check(buffer->Unlock(),"Unlock frame"); Check(buffer->SetCurrentLength(W*H*3/2),"Set frame length");
                ComPtr<IMFSample> sample; Check(MFCreateSample(&sample),"Create sample");
                Check(sample->AddBuffer(buffer.Get()),"Attach frame");
                Check(sample->SetSampleTime(int64_t(frame)*1000000),"Set time");
                Check(sample->SetSampleDuration(1000000),"Set duration");
                Check(writer->WriteSample(stream,sample.Get()),"Write frame");
            }
            Check(writer->Finalize(),"Finalize video");
        }
        std::printf("Created 96x64, 10 fps, 8-frame H.264 fixture.\n"); result=0;
    } catch(const std::exception& e) { std::fprintf(stderr,"%s\n",e.what()); }
    if(started) MFShutdown();
    CoUninitialize(); return result;
}
