#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class LuoPlaneCapture
{
    [Serializable] public class Vertex { public Vector3 position, normal; public Vector2 uv; }
    [Serializable] public class Record
    {
        public string unityVersion, unityMeshName;
        public Vertex[] vertices;
        public int[] indices;
    }

    public static void Run()
    {
        try { Capture(); Debug.Log("LUO plane capture completed."); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("A separate edit-mode batch editor is required.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        string path = Path.Combine(root, "LuoPlaneOutput-2026-12-20-r01.json");
        if (File.Exists(path)) throw new IOException("Preserve the existing capture.");
        var obj = GameObject.CreatePrimitive(PrimitiveType.Plane);
        obj.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Mesh mesh = obj.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles)
                throw new InvalidDataException("Expected a readable triangle plane.");
            Vector3[] p = mesh.vertices, n = mesh.normals;
            Vector2[] uv = mesh.uv;
            if (p.Length == 0 || n.Length != p.Length || uv.Length != p.Length)
                throw new InvalidDataException("Incomplete plane vertex data.");
            var vertices = new Vertex[p.Length];
            for (int i = 0; i < vertices.Length; ++i)
                vertices[i] = new Vertex { position = p[i], normal = n[i], uv = uv[i] };
            var record = new Record { unityVersion = Application.unityVersion, unityMeshName = mesh.name,
                vertices = vertices, indices = mesh.GetIndices(0) };
            File.WriteAllText(path, JsonUtility.ToJson(record, true), new UTF8Encoding(false));
        }
        finally { UnityEngine.Object.DestroyImmediate(obj); }
    }
}
#endif
