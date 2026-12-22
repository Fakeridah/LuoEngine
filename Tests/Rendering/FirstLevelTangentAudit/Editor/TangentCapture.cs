#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class TangentCapture
{
    [Serializable] public class Vertex
    {
        public Vector3 position, normal;
        public Vector2 uv;
        public Vector4 tangent;
    }
    [Serializable] public class MeshRecord
    {
        public string name, unityMeshName;
        public Vertex[] vertices;
        public int[] indices;
    }
    [Serializable] public class Record
    {
        public string unityVersion;
        public MeshRecord[] meshes;
    }

    public static void Run()
    {
        try
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("An edit-mode batch process is required.");
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar), @"D:\Unity\LUO", StringComparison.OrdinalIgnoreCase)
                || File.ReadAllText(Path.Combine(root, ".luo-tangent-sandbox")).Trim() != "LUO_TANGENT_SANDBOX_V1")
                throw new InvalidOperationException("The isolated tangent project is required.");
            if (Application.unityVersion != "6000.6.8f1")
                throw new InvalidOperationException("Unexpected Unity version.");
            var record = new Record
            {
                unityVersion = Application.unityVersion,
                meshes = new[] { Capture(PrimitiveType.Cube, "cube"), Capture(PrimitiveType.Plane, "plane") }
            };
            using (var stream = new FileStream(Path.Combine(root, "tangent-capture.json"), FileMode.CreateNew))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(record, true));
            Debug.Log("LUO tangent capture completed.");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static MeshRecord Capture(PrimitiveType type, string name)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Mesh mesh = obj.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles)
                throw new InvalidDataException("Expected a readable triangle mesh.");
            Vector3[] p = mesh.vertices, n = mesh.normals;
            Vector2[] uv = mesh.uv;
            Vector4[] t = mesh.tangents;
            if (p.Length == 0 || n.Length != p.Length || uv.Length != p.Length || t.Length != p.Length)
                throw new InvalidDataException("Incomplete vertex data.");
            var vertices = new Vertex[p.Length];
            for (int i = 0; i < p.Length; ++i)
                vertices[i] = new Vertex { position = p[i], normal = n[i], uv = uv[i], tangent = t[i] };
            return new MeshRecord { name = name, unityMeshName = mesh.name, vertices = vertices, indices = mesh.GetIndices(0) };
        }
        finally { UnityEngine.Object.DestroyImmediate(obj); }
    }
}
#endif
