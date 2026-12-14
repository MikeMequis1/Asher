using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Patching.ContentPatcher.V2
{
    public sealed class AssetPathException : Exception
    {
        public AssetPathException(string message) : base(message) { }
    }

    /// <summary>
    /// Central path/target validation for v2. Containment is checked by walking the canonical
    /// parent chain, not by a raw textual prefix comparison, so "root-Evil" is never accepted as
    /// being inside "root".
    /// </summary>
    public static class AssetPathPolicy
    {
        public static string NormalizeTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return string.Empty;

            var normalized = target.Trim().Replace('\\', '/').TrimStart('/');
            if (normalized.StartsWith("Content/", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring("Content/".Length);
            }
            if (normalized.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(0, normalized.Length - 4);
            }
            return normalized;
        }

        public static bool TryValidateTarget(string target, out string normalized, out string error)
        {
            normalized = NormalizeTarget(target);
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(normalized))
            {
                error = "target is empty";
                return false;
            }
            if (Path.IsPathRooted(normalized) || normalized.IndexOf(':') >= 0)
            {
                error = "target must be relative";
                return false;
            }

            var segments = normalized.Split('/');
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    error = "target contains an invalid segment";
                    return false;
                }
                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    error = "target contains invalid characters";
                    return false;
                }
            }

            return true;
        }

        /// <summary>Resolves a relative asset file under the patches root and enforces containment.</summary>
        public static string ResolveAssetFile(string patchesRoot, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(patchesRoot))
                throw new AssetPathException("patches root is empty");
            if (string.IsNullOrWhiteSpace(relativePath))
                throw new AssetPathException("asset path is empty");
            if (Path.IsPathRooted(relativePath))
                throw new AssetPathException("asset path must be relative");

            var root = Path.GetFullPath(patchesRoot);
            var combined = Path.Combine(
                root,
                relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));

            string resolved;
            try
            {
                resolved = Path.GetFullPath(combined);
            }
            catch (Exception ex)
            {
                throw new AssetPathException("asset path is invalid: " + ex.GetType().Name);
            }

            if (!IsWithin(root, resolved))
                throw new AssetPathException("asset path escapes the patches folder");
            if (resolved.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new AssetPathException("asset path contains invalid characters");
            if (ContainsReparsePoint(root, resolved))
                throw new AssetPathException("asset path contains a symbolic link or junction");

            return resolved;
        }

        private static bool ContainsReparsePoint(string root, string candidate)
        {
            var normalizedRoot = Trim(Path.GetFullPath(root));
            var normalizedCandidate = Path.GetFullPath(candidate);
            if (normalizedCandidate.Length <= normalizedRoot.Length)
                return false;

            var relative = normalizedCandidate.Substring(normalizedRoot.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var current = normalizedRoot;
            foreach (var segment in relative.Split(
                         new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                if (!File.Exists(current) && !Directory.Exists(current))
                    break;
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        return true;
                }
                catch
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Structural containment: walks the canonical parent chain of <paramref name="candidate"/>.
        /// Works for files that do not exist yet (parent directories are derived from the path).
        /// </summary>
        public static bool IsWithin(string root, string candidate)
        {
            var normalizedRoot = Trim(Path.GetFullPath(root));
            var normalizedCandidate = Trim(Path.GetFullPath(candidate));

            if (string.Equals(normalizedCandidate, normalizedRoot, StringComparison.OrdinalIgnoreCase))
                return true;

            DirectoryInfo directory;
            if (Directory.Exists(normalizedCandidate))
                directory = new DirectoryInfo(normalizedCandidate);
            else
                directory = new FileInfo(normalizedCandidate).Directory;

            while (directory != null)
            {
                if (string.Equals(Trim(directory.FullName), normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    return true;
                directory = directory.Parent;
            }

            return false;
        }

        private static string Trim(string path)
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}


