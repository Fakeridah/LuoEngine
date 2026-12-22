# 时域抗锯齿

D3D11 后端提供 TAA，使用 8 帧亚像素投影抖动。稳定对象 ID 关联上一帧变换及蒙皮姿态，生成运动矢量与上一帧深度。解析阶段进行深度拒绝、3×3 YCoCg 邻域裁剪及速度相关混合。透明物体、贴花、叠加视图和粒子写入反应遮罩，屏幕相机背景直接采用当前颜色。屏幕 UI 在时域解析与升频后合成。

每个渲染目标独立保存历史。实际绘制非 TAA 帧、调整采样或尺寸、销毁目标时使对应历史失效。场景身份改变时托管层重置历史。同场景相机切换或瞬移前可调用 \`Renderer.ResetTemporalHistory(target)\`。ID 为 0 的对象没有可重用的运动历史。变形仅覆盖现有蒙皮路径。

[GPU 与宿主证据](Evidence-2026-12-20-r01/manifest.json)记录 RTX 4070 Ti SUPER 上的原生回归及隔离宿主。移动刚体 UV 为 -0.06415，蒙皮 UV 为 -0.05975，有效标志均为 1。宿主首帧与稳定帧有 3,062 个像素的最大通道差超过 8，移动后有 5,118 个。显式重置、场景切换、不同视图模式和非 TAA 帧失效均通过。原生测试另覆盖深度拒绝、动态屏幕背景、透明、MSAA 和目标销毁。

复跑需要 Windows x64、.NET 8、Visual Studio 2022 C++ 工具及支持 D3D11 的显卡。

~~~powershell
& Tests/Rendering/TemporalHost/RunTemporalBridge.ps1 -OutputRoot Out/TemporalBridge-new
python -B Tests/Rendering/TemporalHost/VerifyTemporalEvidence.py --check-current
~~~

[共享契约建议](../CombinedParity/ProposedTaaContract.patch)增加 TAA 模式，并将过滤前的场景身份传入渲染器。集成对话负责合并。游戏在公共模式合并后负责设置与持久化。原版动态画面与时间采样的一致性仍待验证。该实现未验证为 Unity STP。
