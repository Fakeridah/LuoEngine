using Luo.Engine;

namespace Luo.Runtime;

public sealed class ProjectFile
{
    public string Path { get; }
    public string Root => System.IO.Path.GetDirectoryName(Path)!;
    public ProjectData Data { get; }
    private Func<IGameModule>? moduleFactory;
    private ProjectFile(string path, ProjectData data) { Path = path; Data = data; }
    public static ProjectFile OpenFromData(string projectRoot, ProjectData data)
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetFullPath(projectRoot), "project.json");
        return OpenValidated(path, data);
    }
    public static ProjectFile Open(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var data = LuoJson.Read<ProjectData>(path);
        return OpenValidated(path, data);
    }
    private static ProjectFile OpenValidated(string path, ProjectData data)
    {
        if (data.FormatVersion != 1) throw new InvalidDataException("Unsupported project format " + data.FormatVersion);
        if (string.IsNullOrWhiteSpace(data.ProjectId) || string.IsNullOrWhiteSpace(data.ModuleType))
            throw new InvalidDataException("Project ID and module type are required.");
        if (data.TickRate < 1 || data.TickRate > 1000) throw new InvalidDataException("Invalid tick rate.");
        if (!float.IsFinite(data.MouseRadiansPerPixel.X) || !float.IsFinite(data.MouseRadiansPerPixel.Y)
            || data.MouseRadiansPerPixel.X <= 0 || data.MouseRadiansPerPixel.Y <= 0)
            throw new InvalidDataException("Mouse radians per pixel must be finite and positive.");
        if (data.LayerTags is null) throw new InvalidDataException("Project layer and tag settings are missing.");
        data.LayerTags.Validate();
        if (string.IsNullOrWhiteSpace(data.EntryLevel) || data.Levels == null || !data.Levels.ContainsKey(data.EntryLevel))
            throw new InvalidDataException("Entry level is missing.");
        if (data.Levels.Any(level => string.IsNullOrWhiteSpace(level.Key) || string.IsNullOrWhiteSpace(level.Value)))
            throw new InvalidDataException("Level IDs and paths are required.");
        return new ProjectFile(path, data);
    }

    public LevelData ReadLevel(string id)
    {
        if (!Data.Levels.TryGetValue(id, out var relative)) throw new KeyNotFoundException("Unknown level: " + id);
        if (System.IO.Path.IsPathRooted(relative)) throw new InvalidDataException("Level path must be relative.");
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Root, relative));
        string prefix = System.IO.Path.TrimEndingDirectorySeparator(Root) + System.IO.Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Level path leaves project.");
        var level = LuoJson.Read<LevelData>(path);
        if (level.Id != id) throw new InvalidDataException("Level ID mismatch: " + path);
        if (level.Objects == null || level.Objects.Any(sceneObject => sceneObject is null))
            throw new InvalidDataException("Level contains a null object list or object.");
        if (level.Objects.Select(o => o.Id).Distinct().Count() != level.Objects.Count)
            throw new InvalidDataException("Duplicate or missing objects in " + path);
        foreach (SceneObject sceneObject in level.Objects)
        {
            ColliderSpec? collider = sceneObject.Collider;
            if (collider is not null && collider.Layer >= LayerTagSettings.LayerCount)
                throw new InvalidDataException($"Object {sceneObject.Id} has invalid collider layer {collider.Layer}.");
            int layer = sceneObject.Layer ?? (int)(collider?.Layer ?? 0);
            if ((uint)layer >= LayerTagSettings.LayerCount)
                throw new InvalidDataException($"Object {sceneObject.Id} has invalid layer {layer}.");
            if (!Data.LayerTags.HasTag(sceneObject.Tag))
                throw new InvalidDataException($"Object {sceneObject.Id} uses unknown tag '{sceneObject.Tag}'.");
            sceneObject.Layer = layer;
            if (collider is not null) collider.Layer = (uint)layer;
        }
        return level;
    }
    public Func<IGameModule> LoadModule() =>
        moduleFactory ??= ModuleLoader.Resolve(Data.ModuleType);
}
