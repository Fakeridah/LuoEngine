#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Inspect the actual light colors submitted by URP in the marked reference copy.
public static class LuoLightingCapture
{
    [Serializable] public class LightRecord
    {
        public string name, type;
        public Color color, colorLinear, finalColor;
        public float intensity, colorTemperature;
        public bool useColorTemperature;
    }
    [Serializable] public class SceneRecord
    {
        public string scene, sceneSha256;
        public LightRecord[] lights;
    }
    [Serializable] public class Record
    {
        public string unityVersion, colorSpace, pipeline, captureMethod;
        public SceneRecord[] scenes;
    }

    public static void Run()
    {
        try { Capture(); Debug.Log("LUO visible light capture completed."); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || QualitySettings.activeColorSpace != ColorSpace.Linear)
            throw new InvalidOperationException("Use a graphics-enabled linear edit-mode batch editor.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        string output = Path.Combine(root, "LuoLightingOutput.json");
        if (File.Exists(output)) throw new IOException("Preserve existing output.");
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-luoLightingReference");
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing reference manifest.");
        var reference = JsonUtility.FromJson<LuoReferenceCapture.ReferenceManifest>(File.ReadAllText(args[index + 1]));
        if (reference == null || reference.scenes == null || reference.scenes.Length != 3)
            throw new InvalidDataException("Expected three reference scenes.");
        var records = new List<SceneRecord>();
        var pipeline = GraphicsSettings.currentRenderPipeline;
        if (!(pipeline is UniversalRenderPipelineAsset)) throw new InvalidDataException("URP is required.");
        foreach (var entry in reference.scenes)
        {
            if (entry.scene != "Test_A" && entry.scene != "Test_B" && entry.scene != "Test_C")
                throw new InvalidDataException("Unexpected scene.");
            string path = "Assets/Ridah/GameFramework/Scenes/" + entry.scene + ".unity";
            if (Sha(Path.Combine(root, path)) != entry.unitySceneSha256) throw new InvalidDataException("Scene hash mismatch.");
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var obj = new GameObject("LUO Light Probe Camera") { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(32, 32, 24, RenderTextureFormat.ARGB32);
            var lights = new List<LightRecord>();
            Camera camera = obj.AddComponent<Camera>();
            var data = obj.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            camera.enabled = false;
            camera.fieldOfView = entry.camera.verticalFov;
            camera.nearClipPlane = entry.camera.near;
            camera.farClipPlane = entry.camera.far;
            camera.transform.SetPositionAndRotation(entry.camera.position, entry.camera.rotation);
            Action<ScriptableRenderContext, Camera> onCamera = (context, rendered) =>
            {
                if (rendered != camera) return;
                if (!camera.TryGetCullingParameters(out ScriptableCullingParameters parameters))
                    throw new InvalidOperationException("Cannot obtain culling parameters.");
                CullingResults result = context.Cull(ref parameters);
                foreach (var visible in result.visibleLights)
                {
                    Light light = visible.light;
                    if (light == null || visible.lightType != LightType.Directional) continue;
                    lights.Add(new LightRecord { name = light.name, type = visible.lightType.ToString(),
                        color = light.color, colorLinear = light.color.linear, finalColor = visible.finalColor,
                        intensity = light.intensity, colorTemperature = light.colorTemperature,
                        useColorTemperature = light.useColorTemperature });
                }
            };
            try
            {
                if (!target.Create()) throw new InvalidOperationException("Cannot create target.");
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request)) throw new NotSupportedException();
                RenderPipelineManager.beginCameraRendering += onCamera;
                RenderPipeline.SubmitRenderRequest(camera, request);
                if (lights.Count != 1) throw new InvalidDataException("Expected one directional light in " + entry.scene);
                records.Add(new SceneRecord { scene = entry.scene, sceneSha256 = entry.unitySceneSha256, lights = lights.ToArray() });
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= onCamera;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
        File.WriteAllText(output, JsonUtility.ToJson(new Record { unityVersion = Application.unityVersion,
            colorSpace = QualitySettings.activeColorSpace.ToString(), pipeline = pipeline.name,
            captureMethod = "URP beginCameraRendering culling results VisibleLight.finalColor, edit-mode single camera request",
            scenes = records.ToArray() }, true), new UTF8Encoding(false));
    }

    static string Sha(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
#endif
