// Classifies a bundle by the kinds of content its internal paths contain.
// A coarse classification of what a mod primarily changes.
public static class CategoryClassifier
{
    private static readonly string[] ContentRootPrefixes = ["Marvel/Content/Marvel/", "/Game/Marvel/"];

    public static string Classify(IEnumerable<string> paths)
    {
        var characteristics = new Characteristics();
        foreach (var path in paths) characteristics.Observe(path);
        return characteristics.Category();
    }

    // Aggregates, across every internal path in a mod, which kinds of content it
    // contains. A mod can trip more than one flag; Category() below picks a
    // single primary category from the combination.
    private sealed class Characteristics
    {
        private bool hasSkeletalMesh;
        private bool hasStaticMesh;
        private bool hasTexture;
        private bool hasMaterial; // VFX
        private bool hasAudio;
        private bool hasUI;
        private bool hasMovies;
        private bool hasText;
        private bool hasBlueprint;

        // Strip content roots so the same heuristics match PAK and IoStore paths.
        public void Observe(string path)
        {
            var rawLower = path.ToLowerInvariant();

            var stripped = path;
            foreach (var prefix in ContentRootPrefixes)
            {
                if (stripped.StartsWith(prefix, StringComparison.Ordinal))
                {
                    stripped = stripped[prefix.Length..];
                    break;
                }
            }

            var pathLower = stripped.ToLowerInvariant();
            var filenameLower = pathLower;
            var slash = pathLower.LastIndexOf('/');
            if (slash >= 0) filenameLower = pathLower[(slash + 1)..];

            // Extensionless paths are common in IoStore listings (package names
            // without a file extension); treat them as uasset-equivalent so the
            // mesh/texture/blueprint prefix checks below still apply to them.
            var isUasset = filenameLower.EndsWith(".uasset") || !filenameLower.Contains('.');

            if (filenameLower.StartsWith("sk_") && isUasset) hasSkeletalMesh = true;
            if (filenameLower.StartsWith("sm_") && isUasset) hasStaticMesh = true;
            if (filenameLower.StartsWith("t_") && isUasset) hasTexture = true;
            if (filenameLower.StartsWith("mi_") && (pathLower.Contains("/vfx/") || pathLower.StartsWith("vfx/") || rawLower.Contains("/vfx/")))
                hasMaterial = true;
            if (pathLower.Contains("wwiseaudio") || rawLower.Contains("wwiseaudio")) hasAudio = true;
            if (pathLower.Contains("/ui/") || pathLower.StartsWith("ui/") || rawLower.Contains("/ui/")) hasUI = true;
            if (pathLower.Contains("/movies/") || pathLower.StartsWith("movies/") || rawLower.Contains("/movies/") ||
                pathLower.EndsWith(".bik") || pathLower.EndsWith(".mp4")) hasMovies = true;
            if (pathLower.Contains("/stringtable/") || pathLower.StartsWith("stringtable/") || rawLower.Contains("/stringtable/") ||
                pathLower.Contains("/data/stringtable/")) hasText = true;

            var stem = filenameLower;
            var dot = filenameLower.LastIndexOf('.');
            if (dot >= 0) stem = filenameLower[..dot];
            var isBlueprintName = filenameLower.StartsWith("bp_") ||
                                  stem.EndsWith("_c") ||
                                  stem.EndsWith("bp");
            if ((isBlueprintName || pathLower.Contains("/blueprints/")) && isUasset)
                hasBlueprint = true;
        }

        // Resolves the aggregated flags to a single primary category, in the exact
        // priority order: a mod that is purely one kind of content (for example
        // only audio files) gets that category; a mod that mixes audio with mesh,
        // texture, or material content is categorized by that content instead,
        // with audio falling back to a lower priority match further down.
        public string Category()
        {
            var pureContent = !hasSkeletalMesh && !hasStaticMesh && !hasTexture && !hasMaterial;

            if (hasAudio && pureContent) return "Audio";
            if (hasMovies && pureContent) return "Movies";
            if (hasUI && pureContent) return "UI";
            if (hasSkeletalMesh) return "Mesh";
            if (hasStaticMesh) return "Static Mesh";
            if (hasMaterial) return "VFX";
            if (hasAudio) return "Audio";
            if (hasTexture) return "Texture";
            if (hasBlueprint) return "Blueprint";
            if (hasText) return "Text";
            return "Unknown";
        }
    }
}
