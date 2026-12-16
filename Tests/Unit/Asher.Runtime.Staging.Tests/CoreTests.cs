using System;
using System.IO;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class StagingOptionsTests
    {
        [Fact]
        public void MissingFileIsDisabled()
        {
            using (var root = new TempRoot())
            {
                var options = StagingOptions.Load(Path.Combine(root.Path, "missing.cfg"), root.Path);
                Assert.False(options.Enabled);
            }
        }

        [Fact]
        public void InvalidEnabledValueIsDisabled()
        {
            using (var root = new TempRoot())
            {
                var path = Path.Combine(root.Path, "staging.cfg");
                File.WriteAllLines(path, new[] { "enabled=maybe", "root=" + root.Path });
                var options = StagingOptions.Load(path, root.Path);
                Assert.False(options.Enabled);
            }
        }

        [Fact]
        public void ExplicitFalseIsDisabled()
        {
            using (var root = new TempRoot())
            {
                var path = Path.Combine(root.Path, "staging.cfg");
                File.WriteAllLines(path, new[] { "enabled=false" });
                var options = StagingOptions.Load(path, root.Path);
                Assert.False(options.Enabled);
            }
        }

        [Fact]
        public void ValidFlagEnablesWithDefaultsAndCustomValues()
        {
            using (var root = new TempRoot())
            {
                var path = Path.Combine(root.Path, "staging.cfg");
                File.WriteAllLines(path, new[]
                {
                    "# staging",
                    "enabled=true",
                    "root=" + root.Path,
                    "seed_source=" + root.Path,
                    "seed_slots=0,2",
                    "show_ui=false"
                });

                var options = StagingOptions.Load(path, root.Path);
                Assert.True(options.Enabled);
                Assert.Equal(root.Path, options.StagingRoot);
                Assert.Equal(new[] { 0, 2 }, options.SeedSlots);
                Assert.False(options.ShowUi);
            }
        }

        [Fact]
        public void DefaultRootIsShortAndUnderTemp()
        {
            var root = StagingOptions.DefaultStagingRoot();
            Assert.True(Path.IsPathRooted(root));
            Assert.True(root.IndexOf("asher-staging", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public void UnreadableGarbageIsDisabled()
        {
            using (var root = new TempRoot())
            {
                var path = Path.Combine(root.Path, "staging.cfg");
                File.WriteAllText(path, "not a config at all");
                Assert.False(StagingOptions.Load(path, root.Path).Enabled);
            }
        }
    }

    public sealed class StagingPathTests
    {
        [Fact]
        public void BoundaryIsDirectoryBasedNotTextual()
        {
            using (var root = new TempRoot())
            {
                var authorized = Path.Combine(root.Path, "stage");
                var sibling = Path.Combine(root.Path, "stage-Evil");
                Directory.CreateDirectory(authorized);
                Directory.CreateDirectory(sibling);

                Assert.True(StagingPaths.IsUnder(authorized, Path.Combine(authorized, "x")));
                Assert.True(StagingPaths.IsUnder(authorized, authorized.ToUpperInvariant()));
                Assert.False(StagingPaths.IsUnder(authorized, sibling));
                Assert.False(StagingPaths.IsUnder(authorized, Path.Combine(sibling, "x")));
            }
        }

        [Fact]
        public void TraversalOutOfRootIsRejected()
        {
            using (var root = new TempRoot())
            {
                var authorized = Path.Combine(root.Path, "stage");
                Directory.CreateDirectory(authorized);
                Assert.Throws<StagingPathException>(() => StagingPaths.CombineUnder(authorized, "..\\evil"));
                Assert.Throws<StagingPathException>(() => StagingPaths.CombineUnder(authorized, "..\\stage-Evil\\x"));
            }
        }

        [Fact]
        public void RelativeRootIsRejected()
        {
            Assert.Throws<StagingPathException>(() => StagingPaths.RequireAbsolute("relative\\path", "root"));
        }

        [Fact]
        public void InvalidSegmentsAreRejected()
        {
            Assert.False(StagingPaths.IsValidSegment(".."));
            Assert.False(StagingPaths.IsValidSegment("."));
            Assert.False(StagingPaths.IsValidSegment("a/b"));
            Assert.False(StagingPaths.IsValidSegment("percent%name"));
            Assert.True(StagingPaths.IsValidSegment("20261210-153000-ab12cd34"));
        }

        [Fact]
        public void SanitizerRemovesUnsafeCharacters()
        {
            var value = StagingPaths.SanitizeSegment("Dust: An/Elysian Tail", 64);
            Assert.DoesNotContain(":", value);
            Assert.DoesNotContain("/", value);
        }
    }

    public sealed class StagingLayoutTests
    {
        [Fact]
        public void LayoutIsInsideRootAndShort()
        {
            using (var root = new TempRoot())
            {
                var layout = StagingLayout.Create(root.Path, "installation", "20261210-153000-ab12cd34", 220);
                Assert.True(StagingPaths.IsUnder(root.Path, layout.Root));
                Assert.True(StagingPaths.IsUnder(layout.Root, layout.SavesPath));
                Assert.True(StagingPaths.IsUnder(layout.Root, layout.LogsPath));
                Assert.True(StagingPaths.IsUnder(layout.SavesPath, layout.GetContainerRoot("DustAET")));
                Assert.Empty(layout.Validate(new FakeInspector()));
            }
        }

        [Fact]
        public void InvalidSessionIdIsRejected()
        {
            using (var root = new TempRoot())
            {
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "installation", "..", 220));
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "installation", "a/b", 220));
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "..", "session", 220));
            }
        }

        [Fact]
        public void LongPathsAreRejectedByValidation()
        {
            using (var root = new TempRoot())
            {
                var layout = StagingLayout.Create(root.Path, "installation", "20261210-153000-ab12cd34", 40);
                Assert.NotEmpty(layout.Validate(new FakeInspector()));
            }
        }

        [Fact]
        public void ReparsePointInRootIsRejected()
        {
            using (var root = new TempRoot())
            {
                var inspector = new FakeInspector();
                var layout = StagingLayout.Create(root.Path, "installation", "20261210-153000-ab12cd34", 220);
                inspector.Reparse.Add(Path.GetFullPath(root.Path));
                var errors = layout.Validate(inspector);
                Assert.Contains(errors, e => e.IndexOf("reparse", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [Fact]
        public void SessionIdsAreUniqueShape()
        {
            var id = StagingLayout.NewSessionId(new DateTime(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc), Guid.NewGuid());
            Assert.Matches("^20261210-153000-[0-9a-f]{8}$", id);
        }
    }

    public sealed class ManifestTests
    {
        [Fact]
        public void ManifestRoundtripsAndEscapesNewlines()
        {
            using (var root = new TempRoot())
            {
                var path = Path.Combine(root.Path, "manifest.txt");
                var manifest = new SessionManifest();
                manifest.Status = StagingSessionState.Armed;
                manifest.Set("detail", "line1\nline2");
                manifest.Save(path);

                var loaded = SessionManifest.Load(path);
                Assert.Equal(StagingSessionState.Armed, loaded.Status);
                Assert.Equal("line1\nline2", loaded["detail"]);
            }
        }
    }
}
