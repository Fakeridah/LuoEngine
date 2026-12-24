using System.Text.Json;
using Luo.Engine;
using Luo.ProcMesh;
using Luo.ProcMesh.Compat;
using Luo.Runtime;

namespace Luo.WebHost;

public sealed class WebGameHost : IDisposable
{
    private ProjectFile? project;
    private GameSession? session;
    private InputState pendingInput = new();

    public void LoadProjectFromJson(string projectJson, string projectRoot, string? initialLevel = null)
    {
        DisposeSession();
        var data = JsonSerializer.Deserialize<ProjectData>(projectJson, LuoJson.Options)
            ?? throw new InvalidDataException("Empty project JSON.");
        project = ProjectFile.OpenFromData(projectRoot, data);
        session = new GameSession(project, initialLevel, new MemorySaveStore(), Console.WriteLine, null, WebGameHostServices.Instance);
    }

    public void InjectInput(InputState input) => pendingInput = input;

    public void FixedTick(int steps = 1)
    {
        if (session is null) throw new InvalidOperationException("No project loaded.");
        float dt = 1f / session.Project.Data.TickRate;
        for (var i = 0; i < steps; i++)
        {
            session.FixedUpdate(pendingInput, dt);
            session.Update(dt);
            session.ApplyPendingLevel();
        }
        pendingInput = new InputState();
    }

    public string GetRenderPlanJson()
    {
        if (session is null) return "{}";
        return SceneRenderPlanExporter.ExportJson(session.Context, ResolveProcMesh);
    }

    public CameraStateDto? GetCameraDto()
    {
        if (session is null) return null;
        return SceneRenderPlanExporter.Export(session.Context, ResolveProcMesh).Camera;
    }

    public void Reset() => DisposeSession();

    public void Dispose() => DisposeSession();

    private void DisposeSession()
    {
        session?.Dispose();
        session = null;
        project = null;
    }

    private ProcMeshBufferDto? ResolveProcMesh(SceneObject obj)
    {
        if (project != null && obj.Mesh.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
        {
            string path = Path.GetFullPath(Path.Combine(project.Root, obj.Mesh));
            if (File.Exists(path)) return ObjMeshLoader.Load(path);
        }
        if (!LegacyPrimitiveMap.TryCreateRequest(obj.Mesh, obj.Proc, obj.Name, out var request)) return null;
        var result = global::Luo.ProcMesh.ProcMesh.Generate(request);
        return new ProcMeshBufferDto
        {
            Positions = result.Visual.Positions,
            Normals = result.Visual.Normals,
            Uvs = result.Visual.Uvs,
            Indices = result.Visual.Indices,
            CacheKey = result.CacheKey
        };
    }
}

internal sealed class MemorySaveStore : ISaveStore
{
    private readonly Dictionary<string, string> values = new();
    public T? Read<T>(string key) =>
        values.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}