#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Install only in the Editor folder of a separate, marked project copy.
public static class LuoReferenceCapture
{
    const string Marker = "LUO_REFERENCE_SANDBOX_V1";
    const string CameraPrefab = "Assets/Ridah/RidahPlayer/RidahFPS.prefab";
    const string OutputDirectory = "LuoReferenceOutput";

    [Serializable] public class CameraRecord
    {
        public Vector3 position;
        public Quaternion rotation;
        public float verticalFov, near, far;
    }
    [Serializable] public class SceneRecord
    {
        public string scene, sourceSha256, unitySceneSha256;
        public CameraRecord camera, detailCamera;
    }
    [Serializable] public class CaptureManifest
    {
        public int width, height;
        public SceneRecord[] scenes;
    }
    [Serializable] public class ExportScene
    {
        public string source, sha256;
    }
    [Serializable] public class ExportManifest
    {
        public ExportScene[] scenes;
    }
    [Serializable] public class ReferenceManifest
    {
        public string renderer = "Unity", colorSpace = "sRGB";
        public string captureMethod, renderSettings, cameraPrefabSha256;
        public int width, height;
        public SceneRecord[] scenes;
    }


    [Serializable] public class MaterialDiagnostic
    {
        public string objectName, materialName, shader;
        public bool hasBaseColor;
        public Color baseColor, baseColorLinear;
    }
    [Serializable] public class LightDiagnostic
    {
        public string objectName, type, shadows;
        public Color color;
        public float intensity;
    }
    [Serializable] public class SceneDiagnostic
    {
        public string scene, ambientMode, skybox, toneMapping;
        public Color ambientLight, colorFilter;
        public float ambientIntensity, postExposure, contrast, saturation, bloomIntensity, bloomThreshold;
        public MaterialDiagnostic[] materials;
        public LightDiagnostic[] lights;
    }

    static void WriteDiagnostics(Scene scene, string name, string directory)
    {
        var materials = new System.Collections.Generic.List<MaterialDiagnostic>();
        var lights = new System.Collections.Generic.List<LightDiagnostic>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var renderer in root.GetComponentsInChildren<UnityEngine.Renderer>(false))
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                bool hasColor = material.HasProperty("_BaseColor");
                Color color = hasColor ? material.GetColor("_BaseColor") : Color.white;
                materials.Add(new MaterialDiagnostic
                {
                    objectName = renderer.gameObject.name, materialName = material.name,
                    shader = material.shader != null ? material.shader.name : "missing",
                    hasBaseColor = hasColor, baseColor = color, baseColorLinear = color.linear
                });
            }
            foreach (var light in root.GetComponentsInChildren<Light>(false))
                lights.Add(new LightDiagnostic
                {
                    objectName = light.gameObject.name, type = light.type.ToString(),
                    shadows = light.shadows.ToString(), color = light.color, intensity = light.intensity
                });
        }
        var stack = VolumeManager.instance.stack;
        var colorAdjustments = stack.GetComponent<ColorAdjustments>();
        var tonemapping = stack.GetComponent<Tonemapping>();
        var bloom = stack.GetComponent<Bloom>();
        var diagnostic = new SceneDiagnostic
        {
            scene = name, ambientMode = RenderSettings.ambientMode.ToString(),
            ambientLight = RenderSettings.ambientLight, ambientIntensity = RenderSettings.ambientIntensity,
            skybox = RenderSettings.skybox != null ? RenderSettings.skybox.name : "none",
            colorFilter = colorAdjustments.colorFilter.value,
            postExposure = colorAdjustments.postExposure.value, contrast = colorAdjustments.contrast.value,
            saturation = colorAdjustments.saturation.value, toneMapping = tonemapping.mode.value.ToString(),
            bloomIntensity = bloom.intensity.value, bloomThreshold = bloom.threshold.value,
            materials = materials.ToArray(), lights = lights.ToArray()
        };
        File.WriteAllText(Path.Combine(directory, name + ".json"), JsonUtility.ToJson(diagnostic, true), new UTF8Encoding(false));
    }
    public static void Run()
    {
        try
        {
            Capture();
            Debug.Log("LUO reference capture completed.");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use a separate batch-mode editor in edit mode.");
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("A graphics device is required. Do not use -nographics.");
        if (QualitySettings.activeColorSpace != ColorSpace.Linear)
            throw new InvalidOperationException("The reference requires the project's linear color space.");

        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != Marker)
            throw new InvalidOperationException("A marked isolated project copy is required.");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The original Unity project is read-only.");

        string candidateFile = RequiredArgument("-luoCaptureManifest");
        string exportFile = RequiredArgument("-luoExportReport");
        string levels = RequiredArgument("-luoLevels");
        var candidate = JsonUtility.FromJson<CaptureManifest>(File.ReadAllText(candidateFile));
        var export = JsonUtility.FromJson<ExportManifest>(File.ReadAllText(exportFile));
        if (candidate == null || candidate.width < 1 || candidate.height < 1 ||
            candidate.width > 8192 || candidate.height > 8192 ||
            candidate.scenes == null || candidate.scenes.Length != 3 ||
            export == null || export.scenes == null)
            throw new InvalidDataException("Invalid capture or export manifest.");

        bool ambientOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-luoAmbientOnly") >= 0;
        string outputName = ambientOnly ? "LuoReferenceAmbientOnlyOutput" : OutputDirectory;
        string[] commandArgs = Environment.GetCommandLineArgs();
        int nameIndex = Array.IndexOf(commandArgs, "-luoOutputName");
        if (nameIndex >= 0)
        {
            if (ambientOnly || nameIndex + 1 >= commandArgs.Length ||
                !System.Text.RegularExpressions.Regex.IsMatch(commandArgs[nameIndex + 1],
                    @"\ALuoReferenceOutput-[A-Za-z0-9_-]{1,64}\z"))
                throw new ArgumentException("Invalid reference output name.");
            outputName = commandArgs[nameIndex + 1];
        }
        string output = Path.Combine(root, outputName);
        if (Directory.Exists(output) && Directory.GetFileSystemEntries(output).Length != 0)
            throw new IOException("Output already contains files. Preserve it and use a fresh sandbox.");
        Directory.CreateDirectory(output);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraPrefab);
        if (prefab == null) throw new FileNotFoundException(CameraPrefab);
        var cameras = prefab.GetComponentsInChildren<Camera>(true);
        Camera template = Array.Find(cameras, camera => camera.name == "Main Camera");
        if (template == null) throw new InvalidDataException("Main Camera is missing from the prefab.");
        var templateData = template.GetComponent<UniversalAdditionalCameraData>();
        if (templateData == null) throw new InvalidDataException("URP camera data is missing.");

        var result = new ReferenceManifest
        {
            width = candidate.width, height = candidate.height,
            cameraPrefabSha256 = Sha(InsideRoot(root, CameraPrefab)),
            captureMethod = "Unity Editor batch edit-mode URP SingleCameraRequest, " +
                DateTime.UtcNow.ToString("O") + "; saved scenes and prefab camera settings, fixed pose and projection. " +
                "Gameplay runtime overrides are not executed." + (ambientOnly ? " Diagnostic override: all lights disabled and reflection intensity zero." : ""),
            scenes = new SceneRecord[candidate.scenes.Length]
        };
        var settings = new StringBuilder();
        settings.Append("Unity ").Append(Application.unityVersion)
            .Append("; quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()])
            .Append("; color space Linear; graphics ").Append(SystemInfo.graphicsDeviceName);
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) throw new InvalidOperationException("The active pipeline is not URP.");
        settings.Append("; URP ").Append(pipeline.name).Append("; MSAA ").Append(pipeline.msaaSampleCount)
            .Append("; SRP batcher ").Append(pipeline.useSRPBatcher);
        bool diagnostics = Array.IndexOf(Environment.GetCommandLineArgs(), "-luoDiagnostics") >= 0;
        string diagnosticDirectory = Path.Combine(output, "Diagnostics");
        if (diagnostics) Directory.CreateDirectory(diagnosticDirectory);
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < candidate.scenes.Length; index++)
        {
            SceneRecord item = candidate.scenes[index];
            if (item == null || (item.scene != "Test_A" && item.scene != "Test_B" && item.scene != "Test_C") ||
                !seen.Add(item.scene) || item.camera == null || item.detailCamera == null)
                throw new InvalidDataException("Invalid or duplicate scene.");
            ExportScene entry = Array.Find(export.scenes, scene =>
                scene != null && Path.GetFileNameWithoutExtension(scene.source) == item.scene);
            if (entry == null || entry.source != "Assets/Ridah/GameFramework/Scenes/" + item.scene + ".unity")
                throw new InvalidDataException("Unexpected exported scene path for " + item.scene);
            string sceneFile = InsideRoot(root, entry.source);
            string sceneHash = Sha(sceneFile);
            string levelHash = Sha(Path.Combine(levels, item.scene + ".json"));
            if (sceneHash != entry.sha256 || levelHash != item.sourceSha256)
                throw new InvalidDataException("Source hash mismatch for " + item.scene);

            Scene scene = EditorSceneManager.OpenScene(entry.source, OpenSceneMode.Single);
            if (ambientOnly)
            {
                foreach (var rootObject in scene.GetRootGameObjects())
                    foreach (var light in rootObject.GetComponentsInChildren<Light>(true)) light.enabled = false;
                RenderSettings.reflectionIntensity = 0;
            }
            try
            {
                var actual = new SceneRecord
                {
                    scene = item.scene, sourceSha256 = levelHash, unitySceneSha256 = sceneHash
                };
                actual.camera = CaptureView(template, templateData, item.camera, candidate.width, candidate.height,
                    Path.Combine(output, item.scene + "-spawn.png"), diagnostics ? Path.Combine(diagnosticDirectory, item.scene + "-spawn-no-post.png") : null);
                actual.detailCamera = CaptureView(template, templateData, item.detailCamera, candidate.width, candidate.height,
                    Path.Combine(output, item.scene + "-detail.png"), diagnostics ? Path.Combine(diagnosticDirectory, item.scene + "-detail-no-post.png") : null);
                if (diagnostics) WriteDiagnostics(scene, item.scene, diagnosticDirectory);
                result.scenes[index] = actual;
                settings.Append("; ").Append(item.scene)
                    .Append(" post=").Append(templateData.renderPostProcessing)
                    .Append(", AA=").Append(templateData.antialiasing)
                    .Append(", dithering=").Append(templateData.dithering)
                    .Append(", shadows=").Append(templateData.renderShadows)
                    .Append(", volume mask=").Append(templateData.volumeLayerMask.value);
            }
            finally
            {
                // Nothing is saved to the scene. Avoid save prompts when changing scenes.
                if (scene.IsValid() && scene.isLoaded)
                {
                    Scene empty = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    SceneManager.SetActiveScene(empty);
                    if (!EditorSceneManager.CloseScene(scene, true))
                        throw new InvalidOperationException("Could not close the reference scene without saving.");
                }
            }
        }
        result.renderSettings = settings.ToString();
        File.WriteAllText(Path.Combine(output, "reference.json"), JsonUtility.ToJson(result, true), new UTF8Encoding(false));
    }

    static CameraRecord CaptureView(Camera template, UniversalAdditionalCameraData templateData,
        CameraRecord pose, int width, int height, string output, string noPostOutput)
    {
        if (pose.verticalFov <= 0 || pose.verticalFov >= 180 || pose.near <= 0 || pose.far <= pose.near)
            throw new InvalidDataException("Invalid camera projection.");
        var cameraObject = new GameObject("LUO Reference Camera") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture target = null;
        Texture2D pixels = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            var camera = cameraObject.AddComponent<Camera>();
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            EditorUtility.CopySerialized(template, camera);
            EditorUtility.CopySerialized(templateData, data);
            camera.enabled = false;
            camera.targetTexture = null;
            camera.orthographic = false;
            camera.usePhysicalProperties = false;
            camera.fieldOfView = pose.verticalFov;
            camera.nearClipPlane = pose.near;
            camera.farClipPlane = pose.far;
            camera.aspect = (float)width / height;
            camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            camera.ResetProjectionMatrix();
            camera.ResetWorldToCameraMatrix();
            data.renderType = CameraRenderType.Base;
            data.volumeTrigger = camera.transform;

            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Could not create the render target.");
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
                throw new NotSupportedException("The active pipeline does not support a single camera request.");
            // A batch execute method can run before the first normal editor render.
            // Initialize URP with post-processing disabled before using its volume stack.
            // Opening another scene can invalidate editor-created volume components.
            // Use the public editor checks before the next render.
            var manager = VolumeManager.instance;
            if (manager.isInitialized)
            {
                manager.ResetMainStack();
                manager.CheckDefaultVolumeState();
                if (manager.stack != null) manager.CheckStack(manager.stack);
            }
            bool postProcessing = data.renderPostProcessing;
            data.renderPostProcessing = false;
            RenderPipeline.SubmitRenderRequest(camera, request);
            if (noPostOutput != null)
            {
                RenderTexture.active = target;
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(noPostOutput, pixels.EncodeToPNG());
            }
            data.renderPostProcessing = postProcessing;
            var volumes = VolumeManager.instance;
            if (postProcessing && (!volumes.isInitialized || volumes.stack == null ||
                volumes.stack.GetComponent<ColorAdjustments>() == null))
            {
                string pipelineType = GraphicsSettings.currentRenderPipelineAssetType?.FullName ?? "null";
                string count = volumes.isInitialized ? volumes.baseComponentTypeArray.Length.ToString() : "uninitialized";
                throw new InvalidOperationException("URP volume stack is missing ColorAdjustments. Pipeline type " +
                    pipelineType + ", component count " + count + ".");
            }
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = target;
            if (pixels == null) pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            pixels.Apply();
            Color32[] samples = pixels.GetPixels32();
            bool varied = false;
            for (int i = 1; i < samples.Length; i++)
                if (!samples[i].Equals(samples[0])) { varied = true; break; }
            if (!varied) throw new InvalidDataException("The camera produced a uniform image.");
            File.WriteAllBytes(output, pixels.EncodeToPNG());
            return new CameraRecord
            {
                position = camera.transform.position, rotation = camera.transform.rotation,
                verticalFov = camera.fieldOfView, near = camera.nearClipPlane, far = camera.farClipPlane
            };
        }
        finally
        {
            RenderTexture.active = previous;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            UnityEngine.Object.DestroyImmediate(cameraObject);
        }
    }

    static string RequiredArgument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("Missing argument " + name);
        return Path.GetFullPath(args[index + 1]);
    }

    static string InsideRoot(string root, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Path is outside the sandbox.");
        return path;
    }

    static string Sha(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
#endif