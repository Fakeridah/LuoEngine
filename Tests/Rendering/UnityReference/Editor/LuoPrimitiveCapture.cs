#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Export the built-in primitive mesh data from a marked reference copy.
public static class LuoPrimitiveCapture
{
    [Serializable] public class Vertex
    {
        public Vector3 position, normal;
        public Vector2 uv;
    }
    [Serializable] public class Primitive
    {
        public string name, unityMeshName;
        public Vertex[] vertices;
        public int[] indices;
    }
    [Serializable] public class Record
    {
        public string unityVersion;
        public Primitive[] primitives;
    }

    public static void Run()
    {
        try { Capture(); Debug.Log("LUO primitive capture completed."); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use a separate batch editor in edit mode.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string marker = Path.Combine(root, ".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(marker) || File.ReadAllText(marker).Trim() != "LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        string path = Path.Combine(root, "LuoPrimitiveOutput.json");
        if (File.Exists(path)) throw new IOException("Preserve the existing capture.");
        var record = new Record { unityVersion = Application.unityVersion, primitives = new[] {
            CapturePrimitive(PrimitiveType.Cube, "cube"), CapturePrimitive(PrimitiveType.Cylinder, "cylinder") } };
        File.WriteAllText(path, JsonUtility.ToJson(record, true), new UTF8Encoding(false));
    }

    static Primitive CapturePrimitive(PrimitiveType type, string name)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Mesh mesh = obj.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles)
                throw new InvalidDataException("A readable, single-submesh triangle mesh is required for " + name);
            Vector3[] positions = mesh.vertices, normals = mesh.normals;
            Vector2[] uv = mesh.uv;
            if (positions.Length == 0 || normals.Length != positions.Length || uv.Length != positions.Length)
                throw new InvalidDataException("Incomplete primitive vertex data for " + name);
            var vertices = new Vertex[positions.Length];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new Vertex { position = positions[i], normal = normals[i], uv = uv[i] };
            return new Primitive { name = name, unityMeshName = mesh.name, vertices = vertices, indices = mesh.GetIndices(0) };
        }
        finally { UnityEngine.Object.DestroyImmediate(obj); }
    }
}
#endif
