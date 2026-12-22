# 固定机位图像对比

CompareCaptures.py 将独立渲染截图与单独采集的 Unity 参考图比较。工具核对场景集合、导出及原场景哈希、相机位置与旋转、视场角和裁剪面。旋转四元数的正负号等价。工具会输出 JSON 指标和每个视角的灰度差异图。

## 准备参考图

将 Test_A、Test_B、Test_C 的出生与细节视角分别保存为 Test_A-spawn.png、Test_A-detail.png 等。图像必须为与独立截图相同尺寸的非交错 8 位 RGB 或 RGBA sRGB PNG。工具忽略 alpha，不执行缩放、配准或色彩转换。含 ICC 配置的图像需要先转换为 sRGB 并移除 ICC 配置。

参考目录中的 reference.json 记录实际采集值。字段示意如下，scenes 中需要包含全部三关。数值仅作格式示例。

~~~json
{
  "renderer": "Unity",
  "colorSpace": "sRGB",
  "captureMethod": "记录采集方式与日期",
  "renderSettings": "记录 URP 质量档、光照、抗锯齿、后处理及手动覆盖",
  "width": 960,
  "height": 540,
  "scenes": [{
    "scene": "Test_A",
    "sourceSha256": "对应关卡 JSON 的 SHA256",
    "unitySceneSha256": "export-report.json 中对应原场景的 SHA256",
    "camera": {
      "position": {"x": 0, "y": 1.2192, "z": 0},
      "rotation": {"x": 0, "y": 0, "z": 0, "w": 1},
      "verticalFov": 73.73979, "near": 0.01, "far": 1000
    },
    "detailCamera": {
      "position": {"x": 2.5, "y": 3, "z": 3},
      "rotation": {"x": 0.20808753, "y": -0.2691455, "z": 0.05967872, "w": 0.9384555},
      "verticalFov": 73.73979, "near": 0.01, "far": 1000
    }
  }]
}
~~~

capture.json 给出目标机位。参考记录中的位置使用独立引擎世界单位，旋转使用 x、y、z、w 四元数。采集时应独立记录实际相机值、光照与设置。元数据由采集者提供，工具无法证明图像确实来自 Unity。

## 运行

先用 VerifyCaptures.py 校验独立截图。然后运行

~~~powershell
python Tests/Rendering/Capture/CompareCaptures.py --candidate Tests/Rendering/Captures/2026-12-20 --reference <Unity参考目录> --export-report Games/LUO/Content/export-report.json --levels Games/LUO/Levels --unity-root <原项目目录> --out <独立输出目录>
~~~

默认比较独立版的无阴影视图。可用 --variant default 比较默认阴影视图。--threshold 设置 8 位颜色通道差值门限，默认 8。差异图显示最大通道差值的四倍并截到 255。comparison.json 保存 sRGB 和线性空间的平均绝对误差、均方根误差、最大通道差值、超阈值像素数及文件哈希。

--levels 和 --unity-root 可省略，省略时报告会标记未核对对应文件。需要自动门限时可传 --fail-mae 0.01，数值由验收者根据具体场景确定。无门限运行只报告指标。

## 验证

~~~powershell
python Tests/Rendering/Capture/test_compare_captures.py
~~~

合成测试覆盖 PNG 五种行滤波、RGB/RGBA、损坏 CRC、机位和来源错误、像素指标及失败退出码。六张实际独立渲染图片的合成自比较均得到零误差。Unity 编辑模式参考图和实际差异已保存。结果、限制与环境光试验见 [UnityEnvironment](../UnityEnvironment.md)。
