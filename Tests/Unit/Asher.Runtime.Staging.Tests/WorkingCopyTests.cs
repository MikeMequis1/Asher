using System;
using System.IO;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class WorkingCopyTests
    {
        internal static string CreateInstall(TempRoot root, bool withRealExe = true, bool withEntry = true)
        {
            var install = Path.Combine(root.Path, "install");
            Directory.CreateDirectory(install);
            if (withEntry) File.WriteAllText(Path.Combine(install, "DustAET.exe"), "launcher-bytes");
            if (withRealExe) File.WriteAllBytes(Path.Combine(install, "DustAET.real.exe"), new byte[] { 0x4D, 0x5A, 1, 2, 3 });

            var asher = Path.Combine(install, "Asher");
            Directory.CreateDirectory(asher);
            File.WriteAllText(Path.Combine(asher, "Asher.Runtime.dll"), "runtime");
            File.WriteAllText(Path.Combine(asher, "Asher.SDK.dll"), "sdk");
            File.WriteAllText(Path.Combine(asher, "0Harmony.dll"), "harmony");

            // Excluded by policy.
            Directory.CreateDirectory(Path.Combine(asher, "AsherLogs"));
            File.WriteAllText(Path.Combine(asher, "AsherLogs", "runtime.log"), "log");
            Directory.CreateDirectory(Path.Combine(asher, "Asher.Backup"));
            File.WriteAllText(Path.Combine(asher, "Asher.Backup", "DustAET.exe"), "backup");
            File.WriteAllText(Path.Combine(install, "unins000.exe"), "uninstaller");
            File.WriteAllText(Path.Combine(asher, "staging.cfg"), "enabled=true");
            Directory.CreateDirectory(Path.Combine(asher, "Mods", "config"));
            File.WriteAllText(Path.Combine(asher, "Mods", "config", "gameplay.json"), "{}");

            var data = Path.Combine(install, "data", "dialogue");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "prologue.dsc"), "dialogue");
            Directory.CreateDirectory(Path.Combine(install, "data", "empty-dir"));

            var content = Path.Combine(install, "content", "gfx");
            Directory.CreateDirectory(content);
            File.WriteAllText(Path.Combine(content, "main.xnb"), "xnb");

            File.WriteAllText(Path.Combine(install, "goggame-1207660094.info"), "{}");
            File.WriteAllText(Path.Combine(install, "PartsWrapped.dll"), "wrapper");
            File.WriteAllText(Path.Combine(install, "arquivo com espaço ção 日本.txt"), "unicode");
            var hidden = Path.Combine(install, "hidden.dat");
            File.WriteAllText(hidden, "hidden");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            return install;
        }

        internal static WorkingCopyRequest CreateRequest(TempRoot root, string install, int maxPathLength = 220)
        {
            var session = Path.Combine(root.Path, "session");
            Directory.CreateDirectory(session);
            return new WorkingCopyRequest(
                install,
                session,
                Path.Combine(session, "game"),
                Path.Combine(session, "workingcopy.txt"),
                "DustAET.exe",
                "DustAET.real.exe")
            {
                MaxPathLength = maxPathLength
            };
        }

        [Fact]
        public void CopiesEverythingNeededAndRecordsHashes()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);

                Assert.True(result.Success, result.Message);
                Assert.Equal("complete", result.Status);
                Assert.Equal(GameDistribution.Gog, result.Distribution);
                Assert.True(result.FilesCopied >= 10);
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "DustAET.exe")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "DustAET.real.exe")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "data", "dialogue", "prologue.dsc")));
                Assert.True(Directory.Exists(Path.Combine(request.DestinationRoot, "data", "empty-dir")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "content", "gfx", "main.xnb")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "arquivo com espaço ção 日本.txt")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "hidden.dat")));

                // Exclusions.
                Assert.False(Directory.Exists(Path.Combine(request.DestinationRoot, "Asher", "AsherLogs")));
                Assert.False(Directory.Exists(Path.Combine(request.DestinationRoot, "Asher", "Asher.Backup")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "unins000.exe")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "Asher", "staging.cfg")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "Asher", "Mods", "config", "gameplay.json")));
                Assert.Contains(result.Ignored, i => i.EndsWith("unins000.exe", StringComparison.OrdinalIgnoreCase));

                // Source untouched and destination hashes equal.
                Assert.Equal("launcher-bytes", File.ReadAllText(Path.Combine(install, "DustAET.exe")));
                Assert.Equal(result.EntryHash, SeedService.Hash(Path.Combine(request.DestinationRoot, "DustAET.exe")));
                Assert.Equal(result.RealExeHash, SeedService.Hash(Path.Combine(request.DestinationRoot, "DustAET.real.exe")));

                var manifest = SessionManifest.Load(request.ManifestPath);
                Assert.Equal("workingcopy", manifest["kind"]);
                Assert.Equal("complete", manifest["result"]);
                Assert.Equal("gog", manifest["distribution"]);
                Assert.Equal(result.FilesCopied.ToString(), manifest["files"]);
                Assert.False(string.IsNullOrEmpty(manifest["entry_sha256"]));
            }
        }

        [Fact]
        public void FreshInstallCopyRestoresOriginalExeAndDropsOldAsherFiles()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var backupDir = Path.Combine(install, "Asher", "Asher.Backup");
                Directory.CreateDirectory(backupDir);
                File.WriteAllText(Path.Combine(backupDir, "DustAET.exe.config"), "original-config");
                var request = CreateRequest(root, install);
                request.PrepareForFreshInstall = true;

                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);

                Assert.True(result.Success, result.Message);
                Assert.Equal(
                    new byte[] { 0x4D, 0x5A, 1, 2, 3 },
                    File.ReadAllBytes(Path.Combine(request.DestinationRoot, "DustAET.exe")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "DustAET.real.exe")));
                Assert.False(Directory.Exists(Path.Combine(request.DestinationRoot, "Asher")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "unins000.exe")));
                Assert.Equal(
                    "original-config",
                    File.ReadAllText(Path.Combine(request.DestinationRoot, "DustAET.exe.config")));
                Assert.True(File.Exists(Path.Combine(request.DestinationRoot, "data", "dialogue", "prologue.dsc")));
                Assert.Equal(result.EntryHash, SeedService.Hash(Path.Combine(request.DestinationRoot, "DustAET.exe")));
                Assert.Equal(SeedService.Hash(Path.Combine(install, "DustAET.real.exe")), result.EntryHash);
            }
        }

        [Fact]
        public void FreshInstallCopyAcceptsAVanillaSourceWithoutRealExe()
        {
            using (var root = new TempRoot())
            {
                var install = Path.Combine(root.Path, "vanilla");
                Directory.CreateDirectory(Path.Combine(install, "data"));
                Directory.CreateDirectory(Path.Combine(install, "content"));
                File.WriteAllText(Path.Combine(install, "DustAET.exe"), "vanilla-exe");
                File.WriteAllText(Path.Combine(install, "goggame-1207660094.info"), "{}");
                var request = CreateRequest(root, install);
                request.PrepareForFreshInstall = true;

                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);

                Assert.True(result.Success, result.Message);
                Assert.Equal("vanilla-exe", File.ReadAllText(Path.Combine(request.DestinationRoot, "DustAET.exe")));
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "DustAET.real.exe")));
                Assert.Equal(GameDistribution.Gog, result.Distribution);
            }
        }

        [Fact]
        public void MissingCriticalFileAbortsBeforeCopying()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root, withRealExe: false);
                var request = CreateRequest(root, install);
                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);

                Assert.False(result.Success);
                Assert.Contains("DustAET.real.exe", result.Missing);
                Assert.False(Directory.Exists(request.DestinationRoot) && Directory.GetFiles(request.DestinationRoot).Length > 0);
            }
        }

        [Fact]
        public void NonEmptyDestinationWithoutManifestIsRejected()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                Directory.CreateDirectory(request.DestinationRoot);
                File.WriteAllText(Path.Combine(request.DestinationRoot, "stale.txt"), "stale");

                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);
                Assert.False(result.Success);
                Assert.Contains("not empty", result.Message);
            }
        }

        [Fact]
        public void SecondBuildIsIdempotent()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var builder = new WorkingCopyBuilder(new FakeInspector(), new FakeLog());

                Assert.True(builder.Build(request).Success);
                var second = builder.Build(request);

                Assert.True(second.Success);
                Assert.Equal("already-complete", second.Status);
                Assert.Equal(0, second.FilesCopied);
            }
        }

        [Fact]
        public void CorruptedDestinationFailsVerification()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var builder = new WorkingCopyBuilder(new FakeInspector(), new FakeLog());
                Assert.True(builder.Build(request).Success);

                File.WriteAllText(Path.Combine(request.DestinationRoot, "DustAET.real.exe"), "corrupted");
                var second = builder.Build(request);

                Assert.False(second.Success);
                Assert.Contains("verification", second.Message);
            }
        }

        [Fact]
        public void CopyFailureReportsFailureAndLeavesPartialCopy()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var copies = 0;
                var builder = new WorkingCopyBuilder(
                    new FakeInspector(),
                    new FakeLog(),
                    copyFile: (source, destination) =>
                    {
                        copies++;
                        if (copies == 3) throw new IOException("simulated disk failure");
                        File.Copy(source, destination, false);
                    });

                var result = builder.Build(request);

                Assert.False(result.Success);
                Assert.Contains("simulated disk failure", result.Message);
                Assert.True(Directory.Exists(request.DestinationRoot));
            }
        }

        [Fact]
        public void ReparsePointInSourceIsRejected()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var builder = new WorkingCopyBuilder(
                    new FakeInspector(),
                    new FakeLog(),
                    reparseCheck: path => path.EndsWith("main.xnb", StringComparison.OrdinalIgnoreCase));

                var result = builder.Build(request);

                Assert.False(result.Success);
                Assert.Contains("reparse", result.Message);
            }
        }

        [Fact]
        public void ReparseDirectoryIsRejectedBeforeCopyingItsFiles()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var dialogue = Path.Combine(install, "data", "dialogue");
                var builder = new WorkingCopyBuilder(
                    new FakeInspector(),
                    new FakeLog(),
                    reparseCheck: path => string.Equals(path, dialogue, StringComparison.OrdinalIgnoreCase));

                var result = builder.Build(request);

                Assert.False(result.Success);
                Assert.Contains("reparse", result.Message);
                Assert.False(File.Exists(Path.Combine(request.DestinationRoot, "data", "dialogue", "prologue.dsc")));
            }
        }

        [Fact]
        public void DestinationOutsideSessionIsRejected()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install);
                var sibling = Path.Combine(root.Path, "session-Evil");
                var evil = new WorkingCopyRequest(
                    install,
                    request.SessionRoot,
                    sibling,
                    request.ManifestPath,
                    "DustAET.exe",
                    "DustAET.real.exe");

                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(evil);
                Assert.False(result.Success);
                Assert.Contains("outside the session", result.Message);
            }
        }

        [Fact]
        public void LongPathsAbortTheCopy()
        {
            using (var root = new TempRoot())
            {
                var install = CreateInstall(root);
                var request = CreateRequest(root, install, maxPathLength: 40);
                var result = new WorkingCopyBuilder(new FakeInspector(), new FakeLog()).Build(request);
                Assert.False(result.Success);
                Assert.Contains("length", result.Message);
            }
        }

        [Fact]
        public void DistributionDetectionSeparatesGogSteamAndUnknown()
        {
            using (var root = new TempRoot())
            {
                var gog = CreateInstall(root);
                Assert.Equal(GameDistribution.Gog, WorkingCopyBuilder.DetectDistribution(gog));

                var steam = Path.Combine(root.Path, "steam-install");
                Directory.CreateDirectory(steam);
                File.WriteAllText(Path.Combine(steam, "SteamWrapper.dll"), "x");
                Assert.Equal(GameDistribution.Steam, WorkingCopyBuilder.DetectDistribution(steam));

                var unknown = Path.Combine(root.Path, "unknown-install");
                Directory.CreateDirectory(unknown);
                Assert.Equal(GameDistribution.Unknown, WorkingCopyBuilder.DetectDistribution(unknown));
            }
        }
    }
}
