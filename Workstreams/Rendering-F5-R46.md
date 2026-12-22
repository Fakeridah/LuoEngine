# r46 F5 渲染交接

源码清单 `8732E5A501ECE760267DCA6298E2757DFDE58E732593EACAD644204F3ED8074C`，包清单 `F7E0B78BCAB6F4CF5EFD0F46FB4E5058FD425F2662A9F150CD94B8A96EEE4D7F`。

- [发布画面](../Out/ReleaseR46Rendering-20261221-01/run.json)的第一关、固定机位、AA、Deferred 四组通过。[来源对照](../Out/ReleaseR46Rendering-20261221-01/source-comparison.json)中 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源均与 r45 一致。
- [第一关](../Out/ReleaseR46Rendering-20261221-01/first-level/run.json)与 r18 的 RGBA 一致。Unity 编辑参考的 sRGB MAE 为 0.008607，15,758 像素最大通道差超过 8，峰值为 103。
- [六机位](../Out/ReleaseR46Rendering-20261221-01/fixed/run.json)与 r18 一致。r45 的[受控采样](../Out/ControlledSamplesR45-20261221-02/run.json)证明将三关设为 2× 后六张图与 r17 逐字节一致。默认 A/B/C 为 2/1/1，B/C 四张默认图对旧基线的最大通道差为 55 至 91，超过 1 的像素为 3,589 至 4,713。默认旧基线仍未通过。
- [r46 天空专项](../Out/TemporalSkyR46-20261221-01/run.json)使用包内原生库、托管程序集和着色器。TAA、时域升频的平均 RGB 字节差分别为 0.000734、0.001289，峰值均为 1。设置变化与显式历史重置逐像素一致，重复设置保留历史。
- [第一关缓冲直接检查](../Out/FirstLevelGBufferR45-20261221-04/run.json)测得 r45 的 640×360、单样本、高精度和 9 次网格提交。r46 源码中的渲染部分未变，r46 发布帧已复核。真实 Unity 同输入动态画面对照仍待验证。

检查命令见 [天空核验说明](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)和 [固定机位采样说明](../Tests/Rendering/DeferredSceneHost/README.md)。本批未修改生产源码或发布包。演示说明需保留默认旧基线差异，并链接受控采样结果。
