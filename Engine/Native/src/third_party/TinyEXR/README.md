# TinyEXR 依赖

来源为 [TinyEXR v1.0.8](https://github.com/syoyo/tinyexr/tree/6c8742cc8145c8f629698cd8248900990946d6b1)，提交 6c8742cc8145c8f629698cd8248900990946d6b1。源文件为 tinyexr.h 和该提交内 deps/miniz 下的 miniz.h、miniz.c、LICENSE。

TinyEXR 与其包含的 OpenEXR 代码的版权和许可保留在 tinyexr.h 开头。miniz 许可见 LICENSE。发布二进制时须随包包含 NOTICE.txt 与 LICENSE。

本地有两处编译兼容性调整。miniz.c 将 s_tdefl_num_probes 的初始化移至首次声明处，以便随 C++ 渲染单元编译。tinyexr.h 删除 switch 全分支返回之后的不可达 return。其余源码保持固定提交内容。

exr_texture.h 将依赖编译进原生渲染单元。解码入口限制为单部分扫描线 RGB(A)，并检查尺寸和非负有限像素。