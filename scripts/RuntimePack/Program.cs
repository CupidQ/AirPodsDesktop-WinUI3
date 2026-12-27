using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json.Nodes;

// Stage a new offline payload from a clean, untrimmed SDK publish. No IL
// rewriting. All native libraries, projection assemblies and resources stay
// intact. Limit omissions to these unused .NET 8 library families. If a
// feature ever loads one dynamically, remove that family from this list.
static bool Optional(string name) => name.StartsWith("System.Net.", StringComparison.Ordinal) ||
    name.StartsWith("System.Xml.", StringComparison.Ordinal) ||
    name.StartsWith("System.Data.", StringComparison.Ordinal) ||
    name.StartsWith("System.Transactions.", StringComparison.Ordinal) ||
    name.StartsWith("Microsoft.VisualBasic.", StringComparison.Ordinal) ||
    name is "System.Private.Xml.dll" or "System.Private.Xml.Linq.dll"
        or "System.Private.DataContractSerialization.dll" or "System.Runtime.Serialization.Xml.dll"
        or "System.Runtime.Serialization.Json.dll" or "System.Runtime.Serialization.Formatters.dll"
        or "System.Formats.Tar.dll" or "System.Linq.Parallel.dll" or "System.Threading.Tasks.Dataflow.dll";

if (args is not [string input, string output])
    throw new ArgumentException("Pass the full publish directory and a fresh staging directory.");
input = Path.GetFullPath(input);
output = Path.GetFullPath(output);
if (Directory.Exists(output) || output.StartsWith(input + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new IOException("Staging requires a separate, new directory.");

const string Manifest = "AirPodsDesktop.deps.json";
var deps = JsonNode.Parse(File.ReadAllBytes(Path.Combine(input, Manifest)))!;
var target = deps["targets"]![deps["runtimeTarget"]!["name"]!.GetValue<string>()]!.AsObject();
var pack = target.Single(pair => pair.Key.StartsWith("runtimepack.Microsoft.NETCore.App.Runtime.win-x64/8.",
    StringComparison.Ordinal)).Value!["runtime"]!.AsObject();

var comparer = StringComparer.OrdinalIgnoreCase;
var files = Directory.EnumerateFiles(input, "*.dll").ToDictionary(f => Path.GetFileName(f), comparer);
var runtime = pack.Select(kv => kv.Key).ToHashSet(comparer);
if (!runtime.IsSubsetOf(files.Keys) || !files.ContainsKey("AirPodsDesktop.dll"))
    throw new InvalidDataException("Incomplete .NET 8 self-contained publish.");

// Start at every third-party library and the app. Read references without
// loading or executing the assemblies. Retain transitive dependencies even
// when their names match the optional families.
var pending = new Queue<string>(files.Keys.Where(file => !runtime.Contains(file)));
pending.Enqueue("System.Private.CoreLib.dll");
var required = new HashSet<string>(comparer);
while (pending.TryDequeue(out string? name))
{
    if (!required.Add(name) || !files.TryGetValue(name, out var path)) continue;
    using var pe = new PEReader(File.OpenRead(path));
    if (!pe.HasMetadata) continue;
    var meta = pe.GetMetadataReader();
    foreach (var item in meta.AssemblyReferences)
        pending.Enqueue(meta.GetString(meta.GetAssemblyReference(item).Name) + ".dll");
}

var skipped = runtime.Where(name => Optional(name) && !required.Contains(name)).ToHashSet(comparer);
foreach (var name in skipped) pack.Remove(name);
Directory.CreateDirectory(output);
foreach (var path in Directory.EnumerateFiles(input, "*", SearchOption.AllDirectories))
{
    string relative = Path.GetRelativePath(input, path);
    if (skipped.Contains(relative) || relative == Manifest) continue;
    var destination = Path.Combine(output, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    File.Copy(path, destination);
}

File.WriteAllText(Path.Combine(output, Manifest), deps.ToJsonString());
Console.WriteLine($"APD_PACKAGE unreferenced_libraries={skipped.Count} saved_bytes={skipped.Sum(name => new FileInfo(files[name]).Length)}");
