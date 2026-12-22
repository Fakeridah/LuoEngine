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
using UnityEngine.Video;

// Run only in the marked, isolated reference copy. No scene is saved.
public static class LuoTestSceneAudit
{
    const string ScenePath = "Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity";
    const string ExpectedHash = "b82c1be700c3244ca59a313011a9c5976d6d8cc6fd38480f7465dac610cd291f";
    [Serializable] public class Feature { public string name, type; public bool active; }
    [Serializable] public class RendererData { public string path, type; public Feature[] features; }
    [Serializable] public class MaterialEntry
    {
        public string objectName, material, materialPath, shader, shaderPath;
        public bool active, rendererEnabled;
    }
    [Serializable] public class ComponentCount { public string type; public int count; }
    [Serializable] public class VolumeEntry { public string name, profile; public bool global, enabled; public string[] components; }
    [Serializable] public class Record
    {
        public string scenePath, sceneSha256, unityVersion, quality, pipeline, pipelinePath, cameraRenderer;
        public string cameraPosition, cameraRotation, antialiasing, graphicsDevice;
        public int width = 960, height = 540, defaultRendererIndex, cameraRendererIndex;
        public bool orthographic, postProcessing, shadows;
        public float orthographicSize, near, far;
        public RendererData[] rendererData;
        public MaterialEntry[] materials;
        public ComponentCount[] components;
        public VolumeEntry[] volumes;
        public string[] videos;
        public string limitation = "Edit-mode camera requests. Video playback and runtime script changes are not evaluated.";
    }

    public static void Run()
    {
        try { Capture(); Debug.Log("LUO Test1 audit completed."); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode
            || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || QualitySettings.activeColorSpace != ColorSpace.Linear)
            throw new InvalidOperationException("A linear, graphics-enabled batch editor in edit mode is required.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        if (Sha(Path.Combine(root, ScenePath)) != ExpectedHash)
            throw new InvalidDataException("The Test1 scene source changed.");
        string output = Path.Combine(root, "LuoTestSceneAuditOutput");
        if (Directory.Exists(output)) throw new IOException("Preserve existing audit output and use a fresh sandbox.");
        Directory.CreateDirectory(output);

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var materials = new List<MaterialEntry>();
        var volumes = new List<VolumeEntry>();
        var videos = new List<string>();
        var cameras = new List<Camera>();
        foreach (var rootObject in scene.GetRootGameObjects())
        {
            foreach (var component in rootObject.GetComponentsInChildren<Component>(true))
            {
                if (component == null) continue;
                string type = component.GetType().FullName;
                counts[type] = counts.TryGetValue(type, out int count) ? count + 1 : 1;
                if (component is Camera camera) cameras.Add(camera);
                if (component is VideoPlayer video)
                    videos.Add(video.gameObject.name + ": " + (video.clip != null ? AssetDatabase.GetAssetPath(video.clip) : "no clip")
                        + "; playOnAwake=" + video.playOnAwake + "; looping=" + video.isLooping);
                if (component is Volume volume)
                {
                    var types = new List<string>();
                    if (volume.sharedProfile != null)
                        foreach (var item in volume.sharedProfile.components)
                            if (item != null) types.Add(item.GetType().FullName + "; active=" + item.active);
                    volumes.Add(new VolumeEntry { name = volume.gameObject.name, global = volume.isGlobal,
                        enabled = volume.enabled, profile = volume.sharedProfile != null ? AssetDatabase.GetAssetPath(volume.sharedProfile) : "",
                        components = types.ToArray() });
                }
            }
            foreach (var renderer in rootObject.GetComponentsInChildren<UnityEngine.Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null) materials.Add(new MaterialEntry {
                        objectName = renderer.gameObject.name, active = renderer.gameObject.activeInHierarchy,
                        rendererEnabled = renderer.enabled, material = material.name,
                        materialPath = AssetDatabase.GetAssetPath(material), shader = material.shader != null ? material.shader.name : "",
                        shaderPath = material.shader != null ? AssetDatabase.GetAssetPath(material.shader) : "" });
        }
        if (cameras.Count != 1) throw new InvalidDataException("Expected exactly one scene camera.");
        Camera cam = cameras[0];
        var data = cam.GetComponent<UniversalAdditionalCameraData>();
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (data == null || pipeline == null) throw new InvalidDataException("URP camera and pipeline required.");
        var serializedPipeline = new SerializedObject(pipeline);
        int defaultIndex = serializedPipeline.FindProperty("m_DefaultRendererIndex").intValue;
        var serializedCamera = new SerializedObject(data);
        int cameraIndex = serializedCamera.FindProperty("m_RendererIndex").intValue;
        var dataRecords = new List<RendererData>();
        foreach (var rendererData in pipeline.rendererDataList)
        {
            if (rendererData == null) { dataRecords.Add(new RendererData { features = new Feature[0] }); continue; }
            var features = new List<Feature>();
            foreach (var feature in rendererData.rendererFeatures)
                if (feature != null) features.Add(new Feature { name = feature.name, type = feature.GetType().FullName, active = feature.isActive });
            dataRecords.Add(new RendererData { path = AssetDatabase.GetAssetPath(rendererData),
                type = rendererData.GetType().FullName, features = features.ToArray() });
        }
        var componentRecords = new List<ComponentCount>();
        foreach (var pair in counts) componentRecords.Add(new ComponentCount { type = pair.Key, count = pair.Value });
        var record = new Record {
            scenePath = ScenePath, sceneSha256 = ExpectedHash, unityVersion = Application.unityVersion,
            quality = QualitySettings.names[QualitySettings.GetQualityLevel()], pipeline = pipeline.name,
            pipelinePath = AssetDatabase.GetAssetPath(pipeline), cameraRenderer = data.scriptableRenderer.GetType().FullName,
            cameraPosition = cam.transform.position.ToString("F5"), cameraRotation = cam.transform.rotation.ToString("F5"),
            antialiasing = data.antialiasing.ToString(), graphicsDevice = SystemInfo.graphicsDeviceName,
            defaultRendererIndex = defaultIndex, cameraRendererIndex = cameraIndex, orthographic = cam.orthographic,
            orthographicSize = cam.orthographicSize, near = cam.nearClipPlane, far = cam.farClipPlane,
            postProcessing = data.renderPostProcessing, shadows = data.renderShadows,
            rendererData = dataRecords.ToArray(), materials = materials.ToArray(), components = componentRecords.ToArray(),
            volumes = volumes.ToArray(), videos = videos.ToArray()
        };
        File.WriteAllText(Path.Combine(output, "audit.json"), JsonUtility.ToJson(record, true), new UTF8Encoding(false));
        RenderTexture previous = RenderTexture.active;
        var target = new RenderTexture(record.width, record.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var pixels = new Texture2D(record.width, record.height, TextureFormat.RGBA32, false, false);
        bool post = data.renderPostProcessing;
        try
        {
            if (!target.Create()) throw new InvalidOperationException("Cannot create target.");
            cam.aspect = (float)record.width / record.height;
            data.volumeTrigger = cam.transform;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(cam, request)) throw new NotSupportedException("Camera request unsupported.");
            var manager = VolumeManager.instance;
            if (manager.isInitialized)
            {
                manager.ResetMainStack();
                manager.CheckDefaultVolumeState();
                if (manager.stack != null) manager.CheckStack(manager.stack);
            }
            data.renderPostProcessing = false;
            RenderPipeline.SubmitRenderRequest(cam, request);
            Save(target, pixels, Path.Combine(output, "Test1-no-post.png"));
            data.renderPostProcessing = post;
            RenderPipeline.SubmitRenderRequest(cam, request);
            Save(target, pixels, Path.Combine(output, "Test1.png"));
        }
        finally
        {
            data.renderPostProcessing = post;
            RenderTexture.active = previous;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    static void Save(RenderTexture target, Texture2D pixels, string path)
    {
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        File.WriteAllBytes(path, pixels.EncodeToPNG());
    }

    static string Sha(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
#endif
