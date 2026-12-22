# 多重采样能力

Renderer.GetSupportedSamples 返回当前设备可用的采样数，按 1、2、4、8 排序。1 表示关闭多重采样。原生 LuoRendererGetSupportedSamples 返回位掩码，位值直接使用采样数 1、2、4、8。返回 0 表示查询失败，错误可通过 LuoLastError 获取。

查询使用颜色格式、深度格式和颜色解析支持检查，与 SetSamples 共用判断。查询在渲染器所属线程执行，可在帧内调用，不改变当前设置。SetSamples 对不支持的值返回错误并保留原设置。

SampleCounts.SelectSupported 从给定能力集合中选择不大于请求的最大采样数。例如请求 8 且设备支持 1、2 时得到 2。设置界面若使用 0 表示关闭，传给渲染器前换算为 1。宿主可在创建渲染器后缓存能力列表，并记录实际采用的值。

GPU 测试核对查询与设置结果一致，帧内查询保持原状态。托管测试覆盖模拟能力与无效请求。测试构建中的渲染器源依赖由 Tests/Rendering/CMakeLists.txt 显式声明。Ninja 在源文件变更后会重新编译测试和截图 DLL。
