using System.IO;
using System.Reflection;

namespace NothingX.App;

/// <summary>
/// Extracts embedded WebAssets (HTML/CSS/JS + offline Doto font) into the portable
/// data folder so NothingX-Portable-win-x64.exe runs as a true standalone single file
/// with no companion folders required.
/// </summary>
public static class WebAssetExtractor
{
    private static readonly string[] AssetNames =
    [
        "WebAssets/index.html",
        "WebAssets/styles.css",
        "WebAssets/app.js",
        "WebAssets/fonts/Doto-Bold.woff2",
        "WebAssets/fonts/Doto-OFL.txt",
        "WebAssets/img/cmf_buds.webp",
        "WebAssets/img/nothing_ear.webp",
        "WebAssets/img/headphone.webp",
        "WebAssets/img/open_ear.webp",
        "WebAssets/img/neckband.webp",
        "WebAssets/img/cmf_buds_light.webp",
        "WebAssets/img/nothing_ear_light.webp",
        "WebAssets/img/headphone_light.webp",
        "WebAssets/img/open_ear_light.webp",
        "WebAssets/img/neckband_light.webp"
    ];

    public static string ResolveAssetsDirectory(string dataDir)
    {
        // During dev runs, prefer on-disk WebAssets if present beside the binary.
        string adjacentDir = Path.Combine(AppContext.BaseDirectory, "WebAssets");
        if (File.Exists(Path.Combine(adjacentDir, "index.html")) &&
            File.Exists(Path.Combine(adjacentDir, "fonts", "Doto-Bold.woff2")) &&
            File.Exists(Path.Combine(adjacentDir, "img", "cmf_buds.webp")) &&
            File.Exists(Path.Combine(adjacentDir, "img", "cmf_buds_light.webp")))
        {
            return adjacentDir;
        }

        string targetDir = Path.Combine(dataDir, "webassets");
        var asm = Assembly.GetExecutingAssembly();
        string stampFile = Path.Combine(targetDir, ".version");
        string currentStamp = $"{asm.GetName().Version}_{asm.ManifestModule.ModuleVersionId:N}";

        bool allExist = AssetNames.All(name =>
        {
            string rel = name["WebAssets/".Length..].Replace('/', Path.DirectorySeparatorChar);
            return File.Exists(Path.Combine(targetDir, rel));
        });

        bool needsExtract = !allExist
            || !File.Exists(stampFile)
            || File.ReadAllText(stampFile).Trim() != currentStamp;

        if (!needsExtract)
        {
            return targetDir;
        }

        foreach (string logicalName in AssetNames)
        {
            using Stream? stream = asm.GetManifestResourceStream(logicalName);
            if (stream is null) continue;

            string relative = logicalName["WebAssets/".Length..].Replace('/', Path.DirectorySeparatorChar);
            string destPath = Path.Combine(targetDir, relative);
            string? destFolder = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destFolder))
            {
                Directory.CreateDirectory(destFolder);
            }

            using var file = File.Create(destPath);
            stream.CopyTo(file);
        }

        Directory.CreateDirectory(targetDir);
        File.WriteAllText(stampFile, currentStamp);
        return targetDir;
    }
}
