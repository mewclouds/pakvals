using System.Text;
using System.Text.Json;
using UAssetTool.IoStore;
using UAssetTool;

Console.InputEncoding = Encoding.UTF8;
var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
using var output = Console.OpenStandardOutput();
string? line;
while ((line = Console.ReadLine()) != null)
{
    string id = "";
    object reply;
    try
    {
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        id = root.GetProperty("id").GetString() ?? "";
        var operation = root.GetProperty("operation").GetString();
        if (operation == "version")
            reply = new { id, type = "result", worker_version = "v0.2.0", protocol_version = 2 };
        else if (operation == "inspect_bundles")
        {
            var files = root.GetProperty("files").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
            if (files.Any(x => !Path.IsPathFullyQualified(x)))
                throw new ArgumentException("Every file path must be absolute.");
            reply = Inspect(id, files);
        }
        else throw new ArgumentException("Unknown operation.");
    }
    catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException)
    {
        reply = new { id, type = "error", code = "invalid_request", message = e.Message };
    }
    var response = JsonSerializer.SerializeToUtf8Bytes(reply, options);
    output.Write(response);
    output.WriteByte((byte)'\n');
    output.Flush();
}

static string NormalizePath(string path)
{
    var value = VfsPath.StripMountPrefix(path);
    if (value.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase)) value = "Marvel/Content" + value[5..];
    else if (value.StartsWith("Game/", StringComparison.OrdinalIgnoreCase)) value = "Marvel/Content/" + value[5..];
    return value.TrimStart('/');
}

static object Inspect(string id, string[] paths)
{
    var ignoreCase = OperatingSystem.IsWindows();
    var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    var rejected = new List<object>();
    foreach (var path in paths.Distinct(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".pak" or ".pak_crateoff" or ".pak_disabled" or ".bak_bento" or ".utoc" or ".ucas"))
        {
            rejected.Add(new { code = "unsupported_file", message = "Unsupported file.", path });
            continue;
        }
        var directory = Path.GetDirectoryName(path)!;
        var folderKey = ignoreCase ? directory.ToLowerInvariant() : directory;
        var key = folderKey + "\x00" + Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        if (!groups.TryGetValue(key, out var group)) groups[key] = group = [];
        group.Add(path);
    }
    var orderedGroups = groups.ToArray();
    var bundles = new object[orderedGroups.Length];
    Parallel.For(0, orderedGroups.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, index =>
    {
        var group = orderedGroups[index];
        var pak = group.Value.Where(x => Path.GetExtension(x).ToLowerInvariant() is ".pak" or ".pak_crateoff" or ".pak_disabled" or ".bak_bento").ToArray();
        var utoc = group.Value.Where(x => Path.GetExtension(x).Equals(".utoc", StringComparison.OrdinalIgnoreCase)).ToArray();
        var ucas = group.Value.Where(x => Path.GetExtension(x).Equals(".ucas", StringComparison.OrdinalIgnoreCase)).ToArray();
        var issues = new List<object>();
        void Issue(string code, string message, string? path = null) => issues.Add(new { code, message, path });
        List<string>? pakPaths = null, ioPaths = null;
        bool? pakEncrypted = null, ioEncrypted = null;
        bool ambiguous = pak.Length > 1 || utoc.Length > 1 || ucas.Length > 1;
        if (ambiguous) Issue("ambiguous_files", "Multiple files match this bundle.");
        if (pak.Length == 1)
        {
            try
            {
                using var reader = new PakReader(pak[0]);
                pakEncrypted = reader.EncryptedIndex;
                if (reader.SkippedInherited > 0) throw new InvalidDataException("PAK contains inherited entries that cannot be listed completely.");
                pakPaths = reader.Files.ToList();
            }
            catch (Exception e) { Issue("pak_read_failed", e.Message, pak[0]); }
        }
        bool ioStore = utoc.Length > 0 || ucas.Length > 0 || (pakPaths?.Any(x => Path.GetFileName(x).Equals("chunknames", StringComparison.OrdinalIgnoreCase)) ?? false);
        if (ioStore)
        {
            if (pak.Length == 0) Issue("pak_not_supplied", "PAK was not supplied.");
            if (utoc.Length == 0) Issue("utoc_not_supplied", "UTOC was not supplied.");
            if (ucas.Length == 0) Issue("ucas_not_supplied", "UCAS was not supplied.");
            if (utoc.Length == 1)
            {
                Exception? ioError = null;
                if (ucas.Length == 1)
                {
                    try
                    {
                        using var reader = new IoStoreReader(utoc[0], Convert.FromHexString(IoStoreReader.DEFAULT_AES_KEY_HEX));
                        ioEncrypted = reader.Toc.IsEncrypted;
                        var chunks = reader.GetChunks().ToArray();
                        var listing = chunks.Select(reader.GetChunkPath).Where(x => x != null).Select(x => NormalizePath(x!)).ToList();
                        if (chunks.Length > 0 && listing.Count == 0) throw new InvalidDataException("No paths could be resolved from the IoStore directory index.");
                        ioPaths = listing;
                    }
                    catch (Exception e) { ioError = e; }
                }
                if (ioEncrypted == null)
                {
                    try { ioEncrypted = IoStoreReader.IsEncrypted(utoc[0]); }
                    catch (Exception e) { Issue("utoc_read_failed", e.Message, utoc[0]); }
                }
                if (ioError != null) Issue("iostore_read_failed", ioError.Message, utoc[0]);
            }
        }
        var missing = pak.Length == 0 || (ioStore && (utoc.Length == 0 || ucas.Length == 0));
        var failed = (pak.Length == 1 && pakPaths == null) || (ioStore && utoc.Length == 1 && ucas.Length == 1 && ioPaths == null);
        bool uncertain = !ioStore && pakPaths is { Count: 0 };
        if (uncertain) Issue("format_unknown", "An empty PAK may be a standalone archive or an IoStore companion.");
        var status = ambiguous ? "ambiguous" : missing ? "incomplete" : failed ? "error" : uncertain ? "unknown" : "inspected";
        var bundleName = Path.GetFileNameWithoutExtension(group.Value[0]);
        var bundleFolder = Path.GetDirectoryName(group.Value[0]);
        var sortedPak = pak.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var primaryFile = sortedPak.FirstOrDefault();
        var primary = primaryFile != null ? Path.GetFileName(primaryFile) : bundleName + ".pak";
        var enabled = primaryFile != null && Path.GetExtension(primaryFile).Equals(".pak", StringComparison.OrdinalIgnoreCase);
        var allPaths = (pakPaths ?? []).Concat(ioPaths ?? []).Select(p => p.Replace('\\', '/'));
        var category = CategoryClassifier.Classify(allPaths);
        bundles[index] = new { name = bundleName, folder = bundleFolder, format = ioStore ? "iostore" : "pak", format_evidence = uncertain ? "unknown" : "supplied_file_names", status, files = new { pak, utoc, ucas }, pak_paths = pakPaths, io_store_paths = ioPaths, io_store_encrypted = ioEncrypted, pak_index_encrypted = pakEncrypted, issues, category, primary, enabled };
    });
    return new { id, type = "result", bundles, rejected_files = rejected };
}
