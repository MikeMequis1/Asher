using Anarchy.Toolkit.Automation.Build.Component;
using Anarchy.Toolkit.Automation.Build.Component.Tasks;
using Fallout.Common;
using Fallout.Common.IO;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Fallout.Common.Tools.DotNet.DotNetTasks;

namespace Asher.Build;

/// <summary>
/// Builds the public API reference of <c>Asher.SDK</c> with DocFX.
/// </summary>
internal sealed class Build : AnarchyBuild
{
    private const string ToolkitVersion = "8.2.1";
    private const string DocfxVersion = "2.82.0";
    private const string BuildConfiguration = "Release";
    private const string BuildPlatform = "x86";
    private const string GeneratorCommand = "dotnet run --project build/_build.csproj -- GenerateApiReference";

    private AbsolutePath SdkProject => RootDirectory / "Asher.SDK" / "Asher.SDK.csproj";
    private AbsolutePath SdkOutput => RootDirectory / "Asher.SDK" / "bin" / BuildPlatform / BuildConfiguration;
    private AbsolutePath DocfxConfig => RootDirectory / "docs" / "api" / "docfx.json";
    private AbsolutePath MetadataDirectory => RootDirectory / "docs" / "api" / "api";
    private AbsolutePath SiteDirectory => RootDirectory / "docs" / "api" / "site";

    public static int Main() => Execute<Build>(x => x.GenerateApiReference);

    /// <summary>
    /// Compiles <c>Asher.SDK</c>, generates the DocFX site, removes publishing noise and writes the manifest.
    /// </summary>
    public Target GenerateApiReference => d => d
        .Description("Builds the Asher.SDK API reference with DocFX")
        .Executes(async () => {
            Console.WriteLine($"Building {SdkProject}");
            DotNet($"build \"{SdkProject}\" -c {BuildConfiguration} -p:Platform={BuildPlatform}", RootDirectory);

            var assembly = SdkOutput / "Asher.SDK.dll";
            var documentation = SdkOutput / "Asher.SDK.xml";
            if (!File.Exists(assembly.ToString()))
            {
                throw new InvalidOperationException($"Expected assembly not found: {assembly}");
            }
            if (!File.Exists(documentation.ToString()))
            {
                throw new InvalidOperationException($"Expected XML documentation not found: {documentation}");
            }

            SiteDirectory.CreateOrCleanDirectory();
            MetadataDirectory.CreateOrCleanDirectory();

            Console.WriteLine("Resolving Asher.SDK references");
            var projects = new[] { new ApiReferenceProject(SdkProject.ToString(), null) };
            var workingDirectory = TemporaryDirectory / "api-reference";
            var (assemblies, references) = ApiReferenceTasks.ResolveAssemblies(projects, BuildConfiguration, workingDirectory);
            Console.WriteLine($"Documenting {assemblies.Count} assembly/assemblies with {references.Count} reference(s)");

            Console.WriteLine("Generating the DocFX site");
            await ApiReferenceTasks.Generate(DocfxConfig, MetadataDirectory, assemblies, references);

            PrepareArtifact();
            WriteManifest(assembly);
            Console.WriteLine($"API reference generated at {SiteDirectory}");
        });

    private void PrepareArtifact()
    {
        foreach (var map in Directory.EnumerateFiles(SiteDirectory.ToString(), "*.map", SearchOption.AllDirectories))
        {
            File.Delete(map);
        }

        var docfxManifest = Path.Combine(SiteDirectory.ToString(), "manifest.json");
        if (File.Exists(docfxManifest))
        {
            File.Delete(docfxManifest);
        }

        var root = RootDirectory.ToString();
        var rootWithForwardSlashes = root.Replace('\\', '/');
        foreach (var file in Directory.EnumerateFiles(SiteDirectory.ToString(), "*", SearchOption.AllDirectories))
        {
            if (!IsText(file))
            {
                continue;
            }

            var content = File.ReadAllText(file);
            if (content.Contains(root, StringComparison.OrdinalIgnoreCase) ||
                content.Contains(rootWithForwardSlashes, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The artifact contains an absolute machine path: {file}");
            }
        }
    }

    private void WriteManifest(AbsolutePath assembly)
    {
        var manifestPath = Path.Combine(SiteDirectory.ToString(), "manifest.json");
        var artifactHash = ComputeArtifactHash();
        var assemblyName = AssemblyName.GetAssemblyName(assembly.ToString());
        var fileVersion = FileVersionInfo.GetVersionInfo(assembly.ToString()).FileVersion ?? string.Empty;
        var productVersion = ReadProductVersion();
        var sourceTreeDirty = !string.IsNullOrWhiteSpace(RunGitRequired("status --porcelain --untracked-files=normal"));
        var sourceDiffHash = sourceTreeDirty ? ComputeSourceDiffHash() : null;
        var sourceCommit = RunGitRequired("rev-parse HEAD").Trim();
        var sourceBranch = RunGit("symbolic-ref --short -q HEAD") ?? RunGit("rev-parse --abbrev-ref HEAD") ?? "HEAD";

        var manifest = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["product"] = "Asher",
            ["productVersion"] = productVersion,
            ["sourceCommit"] = sourceCommit,
            ["sourceBranch"] = sourceBranch,
            ["sourceTreeDirty"] = sourceTreeDirty,
            ["generatedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["toolkitVersion"] = ToolkitVersion,
            ["docfxVersion"] = DocfxVersion,
            ["projects"] = new JsonArray("Asher.SDK"),
            ["assemblies"] = new JsonArray(new JsonObject
            {
                ["name"] = assemblyName.Name ?? "Asher.SDK",
                ["assemblyVersion"] = assemblyName.Version?.ToString() ?? string.Empty,
                ["fileVersion"] = fileVersion,
                ["path"] = Path.GetRelativePath(RootDirectory.ToString(), assembly.ToString()).Replace('\\', '/'),
            }),
            ["artifactHash"] = artifactHash,
            ["generatorCommand"] = GeneratorCommand,
        };

        if (sourceDiffHash is not null)
        {
            manifest["sourceDiffHash"] = sourceDiffHash;
        }

        File.WriteAllText(manifestPath, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
    }

    private string ReadProductVersion()
    {
        var packageJson = Path.Combine(RootDirectory.ToString(), "Asher.Electron", "package.json");
        var version = JsonNode.Parse(File.ReadAllText(packageJson))?["version"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException($"No product version found in {packageJson}");
        }

        return version;
    }

    private string ComputeArtifactHash()
    {
        var root = SiteDirectory.ToString();
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(file => !string.Equals(Path.GetFileName(file), "manifest.json", StringComparison.OrdinalIgnoreCase))
            .Select(file => (Relative: Path.GetRelativePath(root, file).Replace('\\', '/'), Full: file))
            .OrderBy(file => file.Relative, StringComparer.Ordinal);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Relative));
            hash.AppendData(new byte[] { 0 });
            using var stream = File.OpenRead(file.Full);
            var buffer = new byte[81920];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>
    /// Hashes the uncommitted delta: <c>git diff --binary HEAD</c> plus every untracked non-ignored file.
    /// Length-prefixed framing keeps path/content boundaries unambiguous for arbitrary binary content.
    /// </summary>
    private string ComputeSourceDiffHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        hash.AppendData(Encoding.UTF8.GetBytes("tracked\0"));
        AppendLengthPrefixed(hash, Encoding.UTF8.GetBytes(RunGitRequired("diff --binary HEAD")));

        hash.AppendData(Encoding.UTF8.GetBytes("untracked\0"));
        var untracked = RunGitRequired("ls-files --others --exclude-standard -z")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Order(StringComparer.Ordinal)
            .ToArray();
        AppendInt64(hash, untracked.Length);
        foreach (var relative in untracked)
        {
            AppendLengthPrefixed(hash, Encoding.UTF8.GetBytes(relative));
            var full = Path.Combine(RootDirectory.ToString(), relative.Replace('/', Path.DirectorySeparatorChar));
            using var stream = File.OpenRead(full);
            AppendInt64(hash, stream.Length);
            var buffer = new byte[81920];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AppendLengthPrefixed(IncrementalHash hash, ReadOnlySpan<byte> data)
    {
        AppendInt64(hash, data.Length);
        hash.AppendData(data);
    }

    private static void AppendInt64(IncrementalHash hash, long value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        hash.AppendData(buffer);
    }

    private string? RunGit(string arguments) => RunGitRaw(arguments)?.Trim();

    private string RunGitRequired(string arguments) =>
        RunGitRaw(arguments) ?? throw new InvalidOperationException($"git {arguments} failed");

    private string? RunGitRaw(string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = RootDirectory.ToString(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
            },
        };
        process.Start();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : null;
    }

    private static bool IsText(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" or ".css" or ".js" or ".json" or ".yml" or ".yaml" or ".svg" or ".xml" or ".txt" or ".md" => true,
        _ => false,
    };
}
