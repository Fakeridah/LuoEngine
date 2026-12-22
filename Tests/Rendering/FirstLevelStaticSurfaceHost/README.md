# 首关静态表面隔离对照

仅对场景中通过 Unity 内置立方体和平面拓扑检查的九个静态表面进行采样。隔离编辑器将材质的 GPU 采样结果转换为 Luo Lit 所需通道，输出到新的 `Out` 批次。原工程和生产文件保持只读。源贴图身份不写入输出。

~~~powershell
python -B Tests/Rendering/FirstLevelStaticSurfaceHost/Run.py --output Out/FirstLevelStaticSurface-new
python -B Tests/Rendering/FirstLevelStaticSurfaceHost/Verify.py --batch Out/FirstLevelStaticSurface-new --check-current
python -B Tests/Rendering/FirstLevelStaticSurfaceHost/Analyze.py --batch Out/FirstLevelStaticSurface-new
~~~

需要 Windows x64、.NET 8、D3D11、指定 Unity 版本和已标记的隔离副本。运行使用 r05 冻结生产快照，比较 640 × 360 同机位原生画面与 Unity 编辑模式参考。运行时脚本未执行。

[r05 批次](../../../Out/FirstLevelStaticSurface-20261220-r05/batch.json)中，转换前后 RGB 平均绝对差由 10.40 / 9.23 / 6.54 降至 2.10 / 2.17 / 2.44，最大通道差超过 8 的像素由 47,593 降至 15,810。[转换数据](../../../Out/FirstLevelStaticSurface-20261220-r05/maps/maps.json)包含表面名和生成贴图文件名。基础色按 sRGB 编码，金属光滑与遮蔽按线性数据输出。

[切线统计](../../../Out/FirstLevelStaticSurface-20261220-r05/maps/maps.json)显示原生切线与 Unity 切线点积为 1，副切线为 −1。转换据此翻转法线 Y。不同方向的实测误差分布仍有差异，详见[分析](../../../Out/FirstLevelStaticSurface-20261220-r05/normal-analysis.json)。保留源切线基对应的方向。贴图过滤、法线解码时点和着色器差异仍待核对。F5 尚未签收。
