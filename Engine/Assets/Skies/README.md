# Procedural sky resource

DefaultProcedural.hdr is a generated linear RGBE panorama. Its sun direction is
opposite the directional light vector exported for Test_A, Test_B and Test_C.
The panorama is an atmospheric approximation intended for the built-in sky
reference in those scenes. The historical captures were compared with Unity in December 2026.

Generate or verify it from the repository root.

~~~powershell
python Tests/Rendering/Tools/GenerateProceduralSky.py Engine/Assets/Skies/DefaultProcedural.hdr
python Tests/Rendering/Tools/GenerateProceduralSky.py Engine/Assets/Skies/DefaultProcedural.hdr --check
python Tests/Rendering/ProceduralSkyTests.py
~~~

The generator uses a spherical atmosphere, Rayleigh scattering, a Henyey–Greenstein
Mie phase function, a finite sun disk and a ground-to-horizon blend. It uses 12
view samples and 6 light-path samples. The output is 1024 × 512. The direction
is toward the sun in +Z-forward, +Y-up world coordinates. Optional --sun and
--color arguments generate other fixed skies.

The Unity scenes reference built-in sky material file ID 10304 and have no
explicit sun reference. The actual material parameters, camera overrides,
runtime light selection and reference pixels remain to be verified. This image
is static. Use SetSkybox to display it and SetImageBasedLighting only when the
scene's environment lighting is confirmed to use the same sky.

The source scene references and skybox settings are described in
https://docs.unity3d.com/Manual/skyboxes.html and
https://docs.unity3d.com/Manual/LightingWindow.html .

## Unity 采样天空

UnityProcedural.hdr 由三个测试场景一致的 Unity Skybox/Procedural 采样生成。来源与重投影记录见 UnityProcedural.json 和 UnityEnvironmentEquivalence.json。UnityAmbientProbe.json 保存对应的线性环境光系数。固定机位结果和剩余差异见 Tests/Rendering/UnityEnvironment.md。DefaultProcedural.hdr 保留供历史截图和通用近似使用。