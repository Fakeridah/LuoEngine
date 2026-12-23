# Procedural sky resources

本目录存放天空/环境资源，当前桌面渲染使用从原 Unity 工程采样导出的版本：

- `UnityProcedural.hdr`：三个测试场景一致的 Unity Skybox/Procedural 采样全景。
- `UnityProcedural.json`、`UnityAmbientProbe.json`、`UnityEnvironmentEquivalence.json`：来源、重投影、线性环境光探针与对照记录。
- `DefaultProcedural.hdr`：早期自写大气近似生成器的输出，仅保留作历史对照/备用，当前不由它生成。

早期的生成/校验脚本（原 `Tests/Rendering/Tools/GenerateProceduralSky.py`、`Tests/Rendering/ProceduralSkyTests.py`）已随测试目录删除，仓库不再提供；如需重生成 Unity 采样数据，需从原参考工程 `D:\Unity\LUO` 重新导出并更新上述 JSON 记录。HDR 为 1024 × 512 线性 RGBE 全景，方向约定见各 JSON 记录。
