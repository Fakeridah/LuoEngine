using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if (args.Length == 4 && args[0] == "resources")
    return ResourceAudit.Run(args[1], args[2], args[3]);

if (args.Length != 6)
{
    Console.Error.WriteLine("Usage: <assembly> <portable-pdb> <source-root> <snapshot-root> <relative-subtree> <report>");
    return 2;
}
string assembly = Path.GetFullPath(args[0]), pdb = Path.GetFullPath(args[1]);
string sourceRoot = Path.GetFullPath(args[2]).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
string snapshot = Path.GetFullPath(args[3]);
string subtree = args[4].Replace('\\', '/').Trim('/');
if (subtree.Length == 0 || subtree.Split('/').Any(part => part is "." or ".."))
    throw new ArgumentException("Invalid subtree.");

using var pe = new PEReader(File.OpenRead(assembly));
var entry = pe.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.CodeView);
var codeView = pe.ReadCodeViewDebugDirectoryData(entry);
using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
var reader = provider.GetMetadataReader();
var id = new BlobContentId(reader.DebugMetadataHeader!.Id);
bool linked = codeView.Guid == id.Guid && entry.Stamp == id.Stamp;
var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var problems = new List<object>();
int scoped = 0, verified = 0, outside = 0;
foreach (var handle in reader.Documents)
{
    var doc = reader.GetDocument(handle);
    string path = reader.GetString(doc.Name);
    if (!Path.IsPathRooted(path)) { outside++; continue; }
    path = Path.GetFullPath(path);
    if (!path.StartsWith(sourceRoot, StringComparison.OrdinalIgnoreCase)) { outside++; continue; }
    string relative = Path.GetRelativePath(sourceRoot, path).Replace('\\', '/');
    if (!relative.StartsWith(subtree + "/", StringComparison.OrdinalIgnoreCase)) { outside++; continue; }
    scoped++;
    covered.Add(relative);
    string target = Path.GetFullPath(Path.Combine(snapshot, relative.Replace('/', Path.DirectorySeparatorChar)));
    string snapshotPrefix = snapshot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!target.StartsWith(snapshotPrefix, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Document path leaves snapshot.");
    string reason = "";
    if (!File.Exists(target)) reason = "missing";
    else if (doc.HashAlgorithm.IsNil || doc.Hash.IsNil) reason = "no-checksum";
    else
    {
        Guid algorithm = reader.GetGuid(doc.HashAlgorithm);
        byte[] bytes = File.ReadAllBytes(target);
        byte[] actual = algorithm == new Guid("8829d00f-11b8-4213-878b-770e8597ac16") ? SHA256.HashData(bytes)
            : algorithm == new Guid("ff1816ec-aa5e-4d10-87f7-6f4963833460") ? SHA1.HashData(bytes)
            : Array.Empty<byte>();
        if (actual.Length == 0) reason = "unsupported-checksum";
        else if (!actual.SequenceEqual(reader.GetBlobBytes(doc.Hash))) reason = "checksum-mismatch";
    }
    if (reason.Length == 0) verified++;
    else problems.Add(new { pathId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(relative.ToLowerInvariant()))), reason });
}
string subtreePath = Path.GetFullPath(Path.Combine(snapshot, subtree.Replace('/', Path.DirectorySeparatorChar)));
string prefix = snapshot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
if (!subtreePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Invalid subtree.");
var snapshotFiles = Directory.EnumerateFiles(subtreePath, "*.cs", SearchOption.AllDirectories)
    .Select(p => Path.GetRelativePath(snapshot, p).Replace('\\', '/')).ToArray();
int withoutDocument = snapshotFiles.Count(p => !covered.Contains(p));
string FileSha(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
var report = new {
    status = linked && scoped > 0 && verified == scoped ? "document-checksums-match" : "failed",
    assemblySha256 = FileSha(assembly), pdbSha256 = FileSha(pdb), linked,
    scopedDocuments = scoped, verifiedDocuments = verified, outsideScopeDocuments = outside,
    snapshotCSharpFiles = snapshotFiles.Length, filesWithoutPdbDocument = withoutDocument, problems,
    limits = "Portable PDB documents only. Files without sequence points may be absent; this does not prove a complete build input set or runtime behavior."
};
File.WriteAllText(args[5], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"{report.status}: {verified}/{scoped} documents, {withoutDocument} snapshot files without PDB documents, linked={linked}");
return linked && scoped > 0 && verified == scoped ? 0 : 1;

