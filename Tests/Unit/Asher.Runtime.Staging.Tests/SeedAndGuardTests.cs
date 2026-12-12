using System;
using System.Collections.Generic;
using System.IO;
using Asher.Runtime.Staging;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class SeedTests
    {
        private static StagingLayout CreateLayout(string root)
        {
            var layout = StagingLayout.Create(root, "installation", "20261210-153000-ab12cd34", 220);
            layout.CreateDirectories();
            return layout;
        }

        private static string WriteSource(string root, string name, byte[] content)
        {
            var sourceRoot = Path.Combine(root, "seed-source");
            Directory.CreateDirectory(sourceRoot);
            var path = Path.Combine(sourceRoot, name);
            File.WriteAllBytes(path, content);
            return sourceRoot;
        }

        [Fact]
        public void Copies_and_preserves_source()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var sourceRoot = WriteSource(root.Path, "Settings.sav", new byte[] { 1, 2, 3, 4 });
                var source = Path.Combine(sourceRoot, "Settings.sav");
                var before = SeedService.Hash(source);

                var report = new SeedService(new FakeInspector(), new FakeLog()).Seed(
                    new[] { new SeedFileSpec(source, "Settings.sav") }, sourceRoot, layout, "DustAET");

                Assert.True(report.IsUsable);
                Assert.Equal(SeedOutcome.Copied, report.Entries[0].Outcome);
                Assert.Equal(before, SeedService.Hash(source));
                Assert.Equal(before, SeedService.Hash(report.Entries[0].DestinationPath));
            }
        }

        [Fact]
        public void Missing_source_does_not_create_a_file()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var sourceRoot = Path.Combine(root.Path, "seed-source");
                Directory.CreateDirectory(sourceRoot);

                var report = new SeedService(new FakeInspector(), new FakeLog()).Seed(
                    new[] { new SeedFileSpec(Path.Combine(sourceRoot, "Game Save 9.sav"), "Game Save 9.sav") },
                    sourceRoot, layout, "DustAET");

                Assert.Equal(SeedOutcome.Missing, report.Entries[0].Outcome);
                Assert.False(File.Exists(report.Entries[0].DestinationPath));
                Assert.True(report.IsUsable);
            }
        }

        [Fact]
        public void Existing_destination_with_same_hash_is_skipped()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var sourceRoot = WriteSource(root.Path, "Settings.sav", new byte[] { 7, 7, 7 });
                var source = Path.Combine(sourceRoot, "Settings.sav");
                var destination = Path.Combine(layout.GetContainerRoot("DustAET"), "Settings.sav");
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.WriteAllBytes(destination, File.ReadAllBytes(source));

                var report = new SeedService(new FakeInspector(), new FakeLog()).Seed(
                    new[] { new SeedFileSpec(source, "Settings.sav") }, sourceRoot, layout, "DustAET");

                Assert.Equal(SeedOutcome.Skipped, report.Entries[0].Outcome);
                Assert.True(report.IsUsable);
            }
        }

        [Fact]
        public void Existing_destination_with_different_hash_is_preserved()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var sourceRoot = WriteSource(root.Path, "Settings.sav", new byte[] { 1, 1, 1 });
                var source = Path.Combine(sourceRoot, "Settings.sav");
                var destination = Path.Combine(layout.GetContainerRoot("DustAET"), "Settings.sav");
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.WriteAllBytes(destination, new byte[] { 9, 9, 9 });
                var before = SeedService.Hash(destination);

                var report = new SeedService(new FakeInspector(), new FakeLog()).Seed(
                    new[] { new SeedFileSpec(source, "Settings.sav") }, sourceRoot, layout, "DustAET");

                Assert.Equal(SeedOutcome.Conflict, report.Entries[0].Outcome);
                Assert.Equal(before, SeedService.Hash(destination));
                Assert.True(report.IsUsable);
            }
        }

        [Fact]
        public void Unauthorized_source_is_rejected()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var authorized = Path.Combine(root.Path, "authorized");
                var other = Path.Combine(root.Path, "other");
                Directory.CreateDirectory(authorized);
                Directory.CreateDirectory(other);
                var source = Path.Combine(other, "Settings.sav");
                File.WriteAllBytes(source, new byte[] { 1 });

                var report = new SeedService(new FakeInspector(), new FakeLog()).Seed(
                    new[] { new SeedFileSpec(source, "Settings.sav") }, authorized, layout, "DustAET");

                Assert.Equal(SeedOutcome.Unauthorized, report.Entries[0].Outcome);
                Assert.False(report.IsUsable);
            }
        }

        [Fact]
        public void Hash_mismatch_after_copy_is_reported()
        {
            using (var root = new TempRoot())
            {
                var layout = CreateLayout(root.Path);
                var sourceRoot = WriteSource(root.Path, "Settings.sav", new byte[] { 5, 5, 5, 5 });
                var source = Path.Combine(sourceRoot, "Settings.sav");
                var service = new CorruptingSeedService(new FakeInspector(), new FakeLog());

                var report = service.Seed(
                    new[] { new SeedFileSpec(source, "Settings.sav") }, sourceRoot, layout, "DustAET");

                Assert.Equal(SeedOutcome.HashMismatch, report.Entries[0].Outcome);
                Assert.False(report.IsUsable);
            }
        }

        private sealed class CorruptingSeedService : SeedService
        {
            public CorruptingSeedService(IPathInspector inspector, IStagingLog log) : base(inspector, log) { }

            protected override void CopyFile(string source, string destination)
            {
                File.WriteAllBytes(destination, new byte[] { 0xDE, 0xAD });
            }
        }
    }

    public sealed class WriteGuardPolicyTests
    {
        [Fact]
        public void Allowlist_uses_directory_boundaries()
        {
            using (var root = new TempRoot())
            {
                var allowed = Path.Combine(root.Path, "session");
                Directory.CreateDirectory(allowed);
                var policy = new WriteGuardPolicy(new[] { allowed, Path.Combine(root.Path, "logs") });

                Assert.Equal(GuardDecision.Allowed, policy.Classify(Path.Combine(allowed, "saves", "x.sav")));
                Assert.Equal(GuardDecision.Blocked, policy.Classify(Path.Combine(root.Path, "session-Evil", "x.sav")));
                Assert.Equal(GuardDecision.Blocked, policy.Classify(Path.Combine(allowed, "..", "outside.txt")));
                Assert.Equal(GuardDecision.Blocked, policy.Classify(Path.Combine(root.Path, "Documents", "Settings.sav")));
            }
        }

        [Fact]
        public void Unresolvable_and_empty_paths_are_blocked()
        {
            var policy = new WriteGuardPolicy(new[] { Path.GetTempPath() });
            Assert.Equal(GuardDecision.Blocked, policy.Classify(string.Empty));
            Assert.Equal(GuardDecision.Blocked, policy.Classify("bad\u0000path"));
        }
    }

    public sealed class CurrentDirectoryTests
    {
        [Fact]
        public void Restores_directory_on_success()
        {
            using (var root = new TempRoot())
            {
                var before = Directory.GetCurrentDirectory();
                using (CurrentDirectoryScope.Enter(root.Path))
                {
                    Assert.Equal(Path.GetFullPath(root.Path), Directory.GetCurrentDirectory());
                }
                Assert.Equal(before, Directory.GetCurrentDirectory());
            }
        }

        [Fact]
        public void Restores_directory_on_exception()
        {
            using (var root = new TempRoot())
            {
                var before = Directory.GetCurrentDirectory();
                try
                {
                    using (CurrentDirectoryScope.Enter(root.Path))
                    {
                        throw new InvalidOperationException("boom");
                    }
                }
                catch (InvalidOperationException)
                {
                }
                Assert.Equal(before, Directory.GetCurrentDirectory());
            }
        }
    }
}
