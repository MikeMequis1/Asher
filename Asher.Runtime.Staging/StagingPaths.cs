using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Runtime.Staging
{
    public sealed class StagingPathException : Exception
    {
        public StagingPathException(string message) : base(message) { }
    }

    /// <summary>
    /// Canonical path rules shared by layout, seed, hook and guard.
    /// Containment is always a directory boundary comparison, never a raw prefix one.
    /// </summary>
    public static class StagingPaths
    {
        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new StagingPathException("path is empty");
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception ex)
            {
                throw new StagingPathException("path is invalid: " + ex.GetType().Name);
            }

            var trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return trimmed.Length == 0 ? full : trimmed;
        }

        public static bool IsUnder(string root, string candidate)
        {
            var normalizedRoot = Normalize(root);
            var normalizedCandidate = Normalize(candidate);
            if (string.Equals(normalizedCandidate, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return normalizedCandidate.StartsWith(
                normalizedRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
        }

        public static string GetRelative(string root, string candidate)
        {
            var normalizedRoot = Normalize(root);
            if (!IsUnder(normalizedRoot, candidate))
            {
                throw new StagingPathException("path escapes root: " + candidate);
            }

            var normalizedCandidate = Normalize(candidate);
            if (string.Equals(normalizedCandidate, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            return normalizedCandidate.Substring(normalizedRoot.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        public static string CombineUnder(string root, string relative)
        {
            var normalizedRoot = Normalize(root);
            if (relative == null)
            {
                throw new StagingPathException("relative path is null");
            }

            string combined;
            try
            {
                combined = Path.GetFullPath(Path.Combine(normalizedRoot, relative));
            }
            catch (Exception ex)
            {
                throw new StagingPathException("combined path is invalid: " + ex.GetType().Name);
            }

            if (!IsUnder(normalizedRoot, combined))
            {
                throw new StagingPathException("combined path escapes root: " + combined);
            }

            return combined;
        }

        /// <summary>Rejects characters that make a single path segment ambiguous on Windows.</summary>
        public static bool IsValidSegment(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (value == "." || value == "..") return false;
            if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            return value.IndexOf('%') < 0;
        }

        /// <summary>Rejects relative paths that could escape or become ambiguous when copied.</summary>
        public static bool IsValidRelativePath(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) return false;
            if (Path.IsPathRooted(relative)) return false;

            var segments = relative.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.None);
            foreach (var segment in segments)
            {
                if (segment.Length == 0) return false;
                if (segment == "." || segment == "..") return false;
                if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal)) return false;
                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            }
            return true;
        }

        public static string SanitizeSegment(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return "default";
            var builder = new System.Text.StringBuilder(value.Length);
            foreach (var ch in value)
            {
                builder.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), ch) >= 0 || ch == '%' ? '_' : ch);
            }

            var sanitized = builder.ToString().Trim().TrimEnd('.');
            if (sanitized.Length == 0) sanitized = "default";
            if (sanitized.Length > maxLength) sanitized = sanitized.Substring(0, maxLength);
            return sanitized;
        }

        /// <summary>Validates an absolute path or throws. Used for every configured root.</summary>
        public static string RequireAbsolute(string path, string name)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new StagingPathException(name + " is empty");
            }
            if (!Path.IsPathRooted(path))
            {
                throw new StagingPathException(name + " must be absolute: " + path);
            }
            return Normalize(path);
        }

        public static void RequirePathLength(string path, int maxLength, string name)
        {
            if (path.Length > maxLength)
            {
                throw new StagingPathException(
                    name + " exceeds the supported length (" + path.Length + " > " + maxLength + ")");
            }
        }

        public static void RequireNoReparsePoints(IPathInspector inspector, string path, string name)
        {
            if (inspector == null) throw new ArgumentNullException("inspector");
            var reparse = inspector.FindReparsePoint(path);
            if (reparse != null)
            {
                throw new StagingPathException(name + " contains a reparse point: " + reparse);
            }
        }
    }

    /// <summary>Filesystem attribute inspection, abstracted so reparse policies are unit-testable.</summary>
    public interface IPathInspector
    {
        bool Exists(string path);
        bool IsReparsePoint(string path);
        /// <summary>Returns the first existing component that is a reparse point, or null.</summary>
        string FindReparsePoint(string path);
    }

    public sealed class WindowsPathInspector : IPathInspector
    {
        public bool Exists(string path)
        {
            try
            {
                return File.Exists(path) || Directory.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        public bool IsReparsePoint(string path)
        {
            try
            {
                if (!Exists(path)) return false;
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                // Cannot prove the attribute: treat as reparse so callers abort.
                return true;
            }
        }

        public string FindReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch
            {
                return path;
            }

            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return null;
            if (IsReparsePoint(root)) return root;

            var remainder = full.Substring(root.Length);
            var segments = remainder.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);

            var current = root;
            foreach (var segment in segments)
            {
                current = Path.Combine(current, segment);
                if (!Exists(current))
                {
                    break;
                }
                if (IsReparsePoint(current))
                {
                    return current;
                }
            }

            return null;
        }
    }
}
