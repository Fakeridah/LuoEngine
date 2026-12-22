# 辉光滤波与来源

## 原项目证据

原项目 Assets/Ridah/RidahRendering/PostProcessing/RidahVolumeProfile.asset 的主对象引用 15 个组件。被引用的 BloomAndFlare 和 Bloom 都保存为 active = 0。文件内另有 active = 1 的 BloomAndFlare 子对象，主对象没有引用它们。

该资产的 GUID 为 47a95b931efb6cb418b2f8989ca61d70。对原项目 Assets 中非 .meta 文件的文本搜索未发现此 GUID 的直接引用。动态加载及运行时 Volume 混合尚未验证。

LuoRuntimeGraphicsOverrides.cs 的 UpdateBloom 只覆盖 URP Bloom 的 intensity。关闭时为 0，开启时使用有效基线，缺少有效基线时为 1。该脚本通过相机 Volume 层查询基线。URP 包 Runtime/Overrides/Bloom.cs 的默认 threshold 为 gamma 空间 0.9，scatter 为 0.7，filter 为 Gaussian，maxIterations 为 6。实际阈值仍可能被 Volume 覆盖。

## 独立渲染

PostSettings 的 Filter 默认为 SourceAlpha，保留原有源 alpha 滤波行为。指定 UrpGaussian 时，BloomThreshold 使用 gamma 空间数值，着色器转换到线性空间后按最大颜色通道做软阈值。滤波从半分辨率开始，最多六层，采用高斯降采样和双线性升采样，使用默认 scatter 0.7。此路径按普通不输出透明度的相机处理，忽略源 alpha。

该实现覆盖默认 Gaussian 滤波与白色 tint。自定义 scatter、滤波模式、高清过滤、镜头污渍和动态 Volume 混合尚未实现。原版同机位画面及运行时参数仍待采样。

GPU 回读检查软阈值、gamma 阈值、源 alpha 行为和空间扩散。托管测试检查模式选择及非法值。运行方式见 [README.md](README.md)。
