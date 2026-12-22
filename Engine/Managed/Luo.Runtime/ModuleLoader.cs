using System.Reflection;
using System.Runtime.Loader;
using Luo.Engine;

namespace Luo.Runtime;

internal static class ModuleLoader
{
    private sealed class ProjectLoadContext : AssemblyLoadContext
    {
        private static readonly HashSet<string> hostAssemblies =
            ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        private readonly AssemblyDependencyResolver resolver;
        private readonly string directory;
        internal ProjectLoadContext(string modulePath) : base(isCollectible: false)
        {
            resolver = new AssemblyDependencyResolver(modulePath);
            directory = Path.GetDirectoryName(modulePath)!;
        }
        protected override Assembly? Load(AssemblyName name)
        {
            var shared = typeof(IGameModule).Assembly;
            if (string.Equals(name.Name, shared.GetName().Name, StringComparison.OrdinalIgnoreCase)) return shared;
            // Let the default context resolve host and framework assemblies, including in self-contained builds.
            if (name.Name is { } hostName && hostAssemblies.Contains(hostName)) return null;
            string? file = resolver.ResolveAssemblyToPath(name);
            if (file == null && name.Name is { } simple && Path.GetFileName(simple) == simple)
            {
                string local = Path.Combine(directory, simple + ".dll");
                if (File.Exists(local)) file = local;
            }
            return file == null ? null : LoadFromAssemblyPath(file);
        }
        protected override IntPtr LoadUnmanagedDll(string name)
        {
            string? file = resolver.ResolveUnmanagedDllToPath(name);
            return file == null ? IntPtr.Zero : LoadUnmanagedDllFromPath(file);
        }
    }
    internal static Type Load(string qualifiedType, string root)
    {
        // A project may ship a different module with the same assembly name as
        // the host. Resolve that file first, even if the host already loaded it.
        string[] localParts = qualifiedType.Split(',', 2, StringSplitOptions.TrimEntries);
        if (localParts.Length == 2)
        {
            string? localName = new AssemblyName(localParts[1]).Name;
            if (string.IsNullOrEmpty(localName) || Path.GetFileName(localName) != localName ||
                localName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid module assembly name.");
            string localFile = Path.GetFullPath(Path.Combine(root, localName + ".dll"));
            if (File.Exists(localFile))
            {
                var assembly = new ProjectLoadContext(localFile).LoadFromAssemblyPath(localFile);
                return Validate(assembly.GetType(localParts[0], throwOnError: false), qualifiedType);
            }
        }

        Type? type = null;
        try { type = Type.GetType(qualifiedType, throwOnError: false); }
        catch (FileNotFoundException) { }
        catch (FileLoadException) { }
        if (type == null)
        {
            string[] parts = qualifiedType.Split(',', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2) throw new InvalidDataException("Module type must be assembly-qualified.");
            string? name = new AssemblyName(parts[1]).Name;
            if (string.IsNullOrEmpty(name) || Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid module assembly name.");
            foreach (string dir in new[] { root, AppContext.BaseDirectory })
            {
                string file = Path.GetFullPath(Path.Combine(dir, name + ".dll"));
                if (!File.Exists(file)) continue;
                var assembly = new ProjectLoadContext(file).LoadFromAssemblyPath(file);
                type = assembly.GetType(parts[0], throwOnError: false);
                if (type != null) break;
            }
        }
        return Validate(type, qualifiedType);
    }

    private static Type Validate(Type? type, string qualifiedType)
    {
        if (type == null || !typeof(IGameModule).IsAssignableFrom(type) || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null)
            throw new InvalidDataException("Game module cannot be loaded: " + qualifiedType);
        return type;
    }
}
