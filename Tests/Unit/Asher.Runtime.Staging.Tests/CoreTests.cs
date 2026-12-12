using System;
using System.Collections.Generic;
using System.IO;
using Asher.Runtime.Staging;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class StagingOptionsTests
    {
        [Fact]
        public void Missing_file_is_disabled()
        {
            using (var root = new TempRoot())
            {
                var options = StagingOptions.Load(Path.Combine(root.Path, "missing.cfg"), root.Path);
                Assert.False(options.Enabled);
            }
        }

        [Fact]
        public void Invalid_enabled_value_is_disabled()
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
        public void Explicit_false_is_disabled()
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
        public void Valid_flag_enables_with_defaults_and_custom_values()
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
        public void Default_root_is_short_and_under_temp()
        {
            var root = StagingOptions.DefaultStagingRoot();
            Assert.True(Path.IsPathRooted(root));
            Assert.True(root.IndexOf("asher-staging", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public void Unreadable_garbage_is_disabled()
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
        public void Boundary_is_directory_based_not_textual()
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
        public void Traversal_out_of_root_is_rejected()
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
        public void Relative_root_is_rejected()
        {
            Assert.Throws<StagingPathException>(() => StagingPaths.RequireAbsolute("relative\\path", "root"));
        }

        [Fact]
        public void Invalid_segments_are_rejected()
        {
            Assert.False(StagingPaths.IsValidSegment(".."));
            Assert.False(StagingPaths.IsValidSegment("."));
            Assert.False(StagingPaths.IsValidSegment("a/b"));
            Assert.False(StagingPaths.IsValidSegment("percent%name"));
            Assert.True(StagingPaths.IsValidSegment("20261210-153000-ab12cd34"));
        }

        [Fact]
        public void Sanitizer_removes_unsafe_characters()
        {
            var value = StagingPaths.SanitizeSegment("Dust: An/Elysian Tail", 64);
            Assert.DoesNotContain(":", value);
            Assert.DoesNotContain("/", value);
        }
    }

    public sealed class StagingLayoutTests
    {
        [Fact]
        public void Layout_is_inside_root_and_short()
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
        public void Invalid_session_id_is_rejected()
        {
            using (var root = new TempRoot())
            {
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "installation", "..", 220));
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "installation", "a/b", 220));
                Assert.Throws<StagingPathException>(() => StagingLayout.Create(root.Path, "..", "session", 220));
            }
        }

        [Fact]
        public void Long_paths_are_rejected_by_validation()
        {
            using (var root = new TempRoot())
            {
                var layout = StagingLayout.Create(root.Path, "installation", "20261210-153000-ab12cd34", 40);
                Assert.NotEmpty(layout.Validate(new FakeInspector()));
            }
        }

        [Fact]
        public void Reparse_point_in_root_is_rejected()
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
        public void Session_ids_are_unique_shape()
        {
            var id = StagingLayout.NewSessionId(new DateTime(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc), Guid.NewGuid());
            Assert.Matches("^20261210-153000-[0-9a-f]{8}$", id);
        }
    }

    public sealed class ManifestTests
    {
        [Fact]
        public void Manifest_roundtrips_and_escapes_newlines()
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
