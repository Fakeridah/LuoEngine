using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

internal static class ResourceAudit
{
    internal static int Run(string assemblyPath, string projectPath, string reportPath)
    {
        string project = Path.GetFullPath(projectPath);
        string root = Path.GetDirectoryName(project)!;
        string prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var pe = new PEReader(File.OpenRead(assemblyPath));
        var metadata = pe.GetMetadataReader();
        var directory = pe.PEHeaders.CorHeader?.ResourcesDirectory
            ?? throw new InvalidDataException("Missing managed resources.");
        var data = pe.GetSectionData(directory.RelativeVirtualAddress).GetContent(0, directory.Size).ToArray();
        var embedded = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var handle in metadata.ManifestResources)
        {
            var resource = metadata.GetManifestResource(handle);
            if (resource.Implementation.IsNil)
                embedded.Add(metadata.GetString(resource.Name), resource.Offset);
        }
        var declared = XDocument.Load(project).Descendants()
            .Where(e => e.Name.LocalName == "EmbeddedResource").ToArray();
        int matched = 0;
        var problems = new List<object>();
        foreach (var item in declared)
        {
            string include = (string?)item.Attribute("Include") ?? "";
            string logical = (string?)item.Attribute("LogicalName") ??
                item.Elements().FirstOrDefault(e => e.Name.LocalName == "LogicalName")?.Value ?? "";
            string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(include.ToLowerInvariant())));
            if (include.Length == 0 || logical.Length == 0 || include.IndexOfAny(['*', '?', '$']) >= 0)
            { problems.Add(new { pathId = id, reason = "unsupported-declaration" }); continue; }
            string path = Path.GetFullPath(Path.Combine(root, include.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ||
                !embedded.TryGetValue(logical, out long offset))
            { problems.Add(new { pathId = id, reason = "missing-or-outside" }); continue; }
            int start = checked((int)offset);
            if (start < 0 || start > data.Length - 4) throw new InvalidDataException("Invalid resource offset.");
            int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(start, 4));
            if (length < 0 || length > data.Length - start - 4) throw new InvalidDataException("Invalid resource length.");
            if (!SHA256.HashData(data.AsSpan(start + 4, length)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))))
            { problems.Add(new { pathId = id, reason = "checksum-mismatch" }); continue; }
            matched++;
        }
        string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        bool passed = declared.Length > 0 && matched == declared.Length && embedded.Count == declared.Length;
        var report = new { status = passed ? "embedded-resources-match" : "failed",
            assemblySha256 = Hash(assemblyPath), projectSha256 = Hash(project),
            declaredResources = declared.Length, embeddedResources = embedded.Count, matched, problems,
            limits = "Explicit named embedded resources only. Does not evaluate MSBuild conditions or prove runtime behavior." };
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"{report.status}: {matched}/{declared.Length} declared resources, {embedded.Count} embedded");
        return passed ? 0 : 1;
    }
}

