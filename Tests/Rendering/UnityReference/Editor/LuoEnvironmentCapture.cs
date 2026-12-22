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

// Captures the saved scene sky into linear floating-point cubemap faces.
public static class LuoEnvironmentCapture
{
    const int Size = 512;
    [Serializable] public class Face
    {
        public string name, sha256;
        public Vector3 forward, right, up;
    }
    [Serializable] public class ProbeSample { public Vector3 direction; public Color value; }
    [Serializable] public class Metadata
    {
        public int formatVersion = 1, faceSize = Size;
        public string scene, unitySceneSha256, unityVersion, graphicsDevice, skyMaterial, skyShader, ambientMode;
        public string pixelFormat = "little-endian RGB float32, bottom row first, linear";
        public float[] ambientProbeRgb = new float[27];
        public ProbeSample[] ambientSamples;
        public Face[] faces = new Face[6];
    }
    [Serializable] public class ExportScene { public string source, sha256; }
    [Serializable] public class ExportManifest { public ExportScene[] scenes; }

    public static void Run()
    {
        try { Capture(); Debug.Log("LUO environment capture completed."); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            QualitySettings.activeColorSpace != ColorSpace.Linear ||
            !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat))
            throw new InvalidOperationException("A linear-color batch editor with a floating-point graphics target is required.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1" ||
            string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A marked isolated project copy is required.");
        string sceneName = Argument("-luoEnvironmentScene");
        if (sceneName != "Test_A" && sceneName != "Test_B" && sceneName != "Test_C")
            throw new ArgumentException("Unexpected scene.");
        var export = JsonUtility.FromJson<ExportManifest>(File.ReadAllText(Argument("-luoExportReport")));
        var entry = Array.Find(export.scenes, s => s.source == "Assets/Ridah/GameFramework/Scenes/" + sceneName + ".unity");
        if (entry == null) throw new InvalidDataException("Scene missing from export report.");
        string source = Path.Combine(root, entry.source);
        if (Sha(source) != entry.sha256) throw new InvalidDataException("Scene hash changed.");
        string output = Path.Combine(root, "LuoEnvironmentOutput-" + sceneName);
        if (Directory.Exists(output) && Directory.GetFileSystemEntries(output).Length != 0)
            throw new IOException("Environment output already contains files.");
        Directory.CreateDirectory(output);
        EditorSceneManager.OpenScene(entry.source, OpenSceneMode.Single);
        if (RenderSettings.skybox == null || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
            throw new InvalidOperationException("A skybox and URP are required.");

        var metadata = new Metadata
        {
            scene = sceneName, unitySceneSha256 = entry.sha256, unityVersion = Application.unityVersion,
            graphicsDevice = SystemInfo.graphicsDeviceName, skyMaterial = RenderSettings.skybox.name,
            skyShader = RenderSettings.skybox.shader.name, ambientMode = RenderSettings.ambientMode.ToString()
        };
        string[] names = { "posX", "negX", "posY", "negY", "posZ", "negZ" };
        Vector3[] directions = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        Vector3[] ups = { Vector3.up, Vector3.up, Vector3.back, Vector3.forward, Vector3.up, Vector3.up };
        var cameraObject = new GameObject("LUO Sky Capture") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture target = null;
        Texture2D pixels = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            var camera = cameraObject.AddComponent<Camera>();
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.cullingMask = 0;
            camera.orthographic = false;
            camera.fieldOfView = 90;
            camera.aspect = 1;
            camera.nearClipPlane = .01f;
            camera.farClipPlane = 1000;
            camera.allowHDR = true;
            camera.allowMSAA = false;
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = false;
            data.renderShadows = false;
            target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            if (!target.Create()) throw new InvalidOperationException("Floating-point target creation failed.");
            pixels = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
                throw new NotSupportedException("URP single camera request is unavailable.");
            for (int i = 0; i < names.Length; i++)
            {
                camera.transform.rotation = Quaternion.LookRotation(directions[i], ups[i]);
                if (i == 0) RenderPipeline.SubmitRenderRequest(camera, request);
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                pixels.Apply();
                Color[] colors = pixels.GetPixels();
                string path = Path.Combine(output, names[i] + ".f32");
                using (var stream = File.Create(path))
                using (var writer = new BinaryWriter(stream))
                    foreach (Color color in colors)
                    {
                        if (float.IsNaN(color.r) || float.IsInfinity(color.r) ||
                            float.IsNaN(color.g) || float.IsInfinity(color.g) ||
                            float.IsNaN(color.b) || float.IsInfinity(color.b))
                            throw new InvalidDataException("Non-finite sky sample.");
                        writer.Write(color.r); writer.Write(color.g); writer.Write(color.b);
                    }
                metadata.faces[i] = new Face
                {
                    name = names[i], sha256 = Sha(path), forward = camera.transform.forward,
                    right = camera.transform.right, up = camera.transform.up
                };
            }
            var probe = RenderSettings.ambientProbe;
            for (int channel = 0; channel < 3; channel++)
            for (int coefficient = 0; coefficient < 9; coefficient++)
                metadata.ambientProbeRgb[channel * 9 + coefficient] = probe[channel, coefficient];
            var directionsForProbe = new System.Collections.Generic.List<Vector3>();
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
                if (x != 0 || y != 0 || z != 0) directionsForProbe.Add(new Vector3(x, y, z).normalized);
            Vector3[] probeDirections = directionsForProbe.ToArray();
            Color[] probeValues = new Color[probeDirections.Length];
            probe.Evaluate(probeDirections, probeValues);
            metadata.ambientSamples = new ProbeSample[probeDirections.Length];
            for (int i = 0; i < probeDirections.Length; i++)
                metadata.ambientSamples[i] = new ProbeSample { direction = probeDirections[i], value = probeValues[i] };
            File.WriteAllText(Path.Combine(output, "environment.json"), JsonUtility.ToJson(metadata, true), new UTF8Encoding(false));
        }
        finally
        {
            RenderTexture.active = previous;
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            UnityEngine.Object.DestroyImmediate(cameraObject);
        }
    }

    static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing " + name);
        return args[index + 1];
    }
    static string Sha(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
#endif