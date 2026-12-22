#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class LuoTest1TextCapture
{
    const string ScenePath = "Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity";
    [Serializable] public class Vertex
    {
        public Vector3 position, normal;
        public Vector2 uv, uv2;
        public Color32 color;
    }
    [Serializable] public class Property
    {
        public string name;
        public float value;
        public Color color;
        public bool isColor;
    }
    [Serializable] public class Record
    {
        public string unityVersion, scenePath, text, component, fontAsset, material, shader, atlas;
        public int atlasWidth, atlasHeight, submeshCount;
        public bool atlasSrgb, intersectsCameraFrustum;
        public Vector3 worldMin, worldMax, viewportMin, viewportMax, cameraPosition;
        public Vector3 rendererBoundsMin, rendererBoundsMax, meshBoundsMin, meshBoundsMax;
        public float cameraNear, cameraFar;
        public bool cameraOrthographic, rendererEnabled, rendererMeshMatches;
        public string parentCanvasMode;
        public float[] localToWorld;
        public Vertex[] vertices;
        public int[] indices;
        public Property[] properties;
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO Test1 text capture completed."); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("A graphics-enabled edit-mode batch editor is required.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        string output = Path.Combine(root, "LuoTest1TextOutput-2026-12-20-r03");
        if (Directory.Exists(output)) throw new IOException("Preserve the existing capture.");
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var texts = new List<TMP_Text>();
        foreach (GameObject go in scene.GetRootGameObjects())
            foreach (TMP_Text text in go.GetComponentsInChildren<TMP_Text>(true))
                if (text.isActiveAndEnabled) texts.Add(text);
        if (texts.Count != 1) throw new InvalidDataException("Expected one active TMP text.");
        TMP_Text tmp = texts[0];
        tmp.ForceMeshUpdate(true, true);
        if (tmp.textInfo.meshInfo.Length == 0 || tmp.textInfo.meshInfo[0].vertexCount == 0)
            throw new InvalidDataException("Text has no generated mesh.");
        int count = tmp.textInfo.meshInfo[0].vertexCount;
        Mesh mesh = tmp.mesh;
        Vector3[] p = mesh.vertices, n = mesh.normals;
        Vector2[] uv = mesh.uv, uv2 = mesh.uv2;
        Color32[] colors = mesh.colors32;
        if (p.Length < count || n.Length < count || uv.Length < count || uv2.Length < count || colors.Length < count)
            throw new InvalidDataException("Incomplete text mesh.");
        var vertices = new Vertex[count];
        for (int i = 0; i < count; ++i)
            vertices[i] = new Vertex { position = p[i], normal = n[i], uv = uv[i], uv2 = uv2[i], color = colors[i] };
        var indices = new List<int>();
        int[] triangles = mesh.triangles;
        for (int i = 0; i + 2 < triangles.Length; i += 3)
            if (triangles[i] < count && triangles[i+1] < count && triangles[i+2] < count &&
                triangles[i] != triangles[i+1] && triangles[i+1] != triangles[i+2] && triangles[i] != triangles[i+2])
                indices.AddRange(new[] { triangles[i], triangles[i+1], triangles[i+2] });
        Camera camera = null;
        foreach (GameObject go in scene.GetRootGameObjects())
            foreach (Camera candidate in go.GetComponentsInChildren<Camera>(true))
                if (candidate.isActiveAndEnabled)
                {
                    if (camera != null) throw new InvalidDataException("Expected one active camera.");
                    camera = candidate;
                }
        if (camera == null) throw new InvalidDataException("Missing active camera.");
        camera.aspect = 960f / 540f;
        Vector3 worldMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 worldMax = -worldMin, viewportMin = worldMin, viewportMax = worldMax;
        foreach (Vertex vertex in vertices)
        {
            Vector3 world = tmp.transform.TransformPoint(vertex.position);
            Vector3 viewport = camera.WorldToViewportPoint(world);
            worldMin = Vector3.Min(worldMin, world); worldMax = Vector3.Max(worldMax, world);
            viewportMin = Vector3.Min(viewportMin, viewport); viewportMax = Vector3.Max(viewportMax, viewport);
        }
        Renderer renderer = tmp.GetComponent<Renderer>();
        Bounds rendererBounds = renderer.bounds, meshBounds = mesh.bounds;
        bool visible = GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), rendererBounds);
        Canvas canvas = tmp.GetComponentInParent<Canvas>();
        Material material = tmp.fontSharedMaterial;
        if (material == null || material.mainTexture == null) throw new InvalidDataException("Missing text material.");
        var properties = new List<Property>();
        foreach (string name in new[] { "_GradientScale", "_ScaleRatioA", "_FaceDilate", "_OutlineWidth", "_OutlineSoftness",
            "_WeightNormal", "_WeightBold", "_Sharpness", "_PerspectiveFilter", "_ScaleX", "_ScaleY" })
            if (material.HasProperty(name)) properties.Add(new Property { name = name, value = material.GetFloat(name) });
        foreach (string name in new[] { "_FaceColor", "_OutlineColor", "_UnderlayColor" })
            if (material.HasProperty(name)) properties.Add(new Property { name = name, color = material.GetColor(name), isColor = true });
        Matrix4x4 matrix = tmp.transform.localToWorldMatrix;
        var transform = new float[16];
        for (int r = 0; r < 4; ++r) for (int c = 0; c < 4; ++c) transform[r*4+c] = matrix[r,c];
        Texture atlas = material.mainTexture;
        var record = new Record { unityVersion = Application.unityVersion, scenePath = ScenePath, text = tmp.text,
            component = tmp.GetType().FullName, fontAsset = AssetDatabase.GetAssetPath(tmp.font), material = material.name,
            shader = material.shader.name, atlas = AssetDatabase.GetAssetPath(atlas), atlasWidth = atlas.width,
            atlasHeight = atlas.height, atlasSrgb = atlas.isDataSRGB, submeshCount = tmp.textInfo.meshInfo.Length,
            localToWorld = transform, vertices = vertices, indices = indices.ToArray(), properties = properties.ToArray(),
            worldMin = worldMin, worldMax = worldMax, viewportMin = viewportMin, viewportMax = viewportMax,
            cameraPosition = camera.transform.position, intersectsCameraFrustum = visible,
            rendererBoundsMin = rendererBounds.min, rendererBoundsMax = rendererBounds.max,
            meshBoundsMin = meshBounds.min, meshBoundsMax = meshBounds.max,
            cameraNear = camera.nearClipPlane, cameraFar = camera.farClipPlane, cameraOrthographic = camera.orthographic,
            rendererEnabled = renderer.enabled, rendererMeshMatches = tmp.GetComponent<MeshFilter>().sharedMesh == mesh,
            parentCanvasMode = canvas == null ? "none" : canvas.renderMode.ToString() };
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "text.json"), JsonUtility.ToJson(record, true), new UTF8Encoding(false));
        RenderTexture rt = RenderTexture.GetTemporary(atlas.width, atlas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture old = RenderTexture.active;
        Texture2D copy = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
        try
        {
            Graphics.Blit(atlas, rt);
            RenderTexture.active = rt;
            copy.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0);
            copy.Apply(false, false);
            File.WriteAllBytes(Path.Combine(output, "atlas.png"), copy.EncodeToPNG());
        }
        finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(copy); }
    }
}
#endif
