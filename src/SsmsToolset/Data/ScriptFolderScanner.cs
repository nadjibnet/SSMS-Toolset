using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SsmsToolset.Data
{
    /// <summary>
    /// Walks the user's script folder and returns its *.sql files as a tree.
    ///
    /// Pure file-system logic: no WPF, no SSMS types, so it can run on a background
    /// thread (network and OneDrive folders can be slow) and be unit tested.
    /// </summary>
    public static class ScriptFolderScanner
    {
        public const string ScriptExtension = ".sql";

        /// <summary>Files bigger than this are skipped — they are not hand-run scripts.</summary>
        public const long MaxFileBytes = 1024 * 1024;

        /// <summary>Hard cap so a huge tree can never produce an unusable menu.</summary>
        public const int MaxFiles = 500;

        private static readonly string[] IgnoredFolders =
        {
            ".git", ".svn", ".hg", ".vs", "node_modules", "bin", "obj", "packages"
        };

        private static readonly IComparer<string> SortComparer = new NameComparer();

        /// <summary>
        /// Scans <paramref name="rootPath"/> down to <paramref name="maxDepth"/> levels
        /// of subfolders. Never throws: problems come back as
        /// <see cref="ScriptFolderScanResult.Error"/>.
        /// </summary>
        public static ScriptFolderScanResult Scan(string rootPath, int maxDepth)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
            {
                return ScriptFolderScanResult.Failed("No scripts folder set — pick one in Options.");
            }

            try
            {
                var directory = new DirectoryInfo(rootPath);
                if (!directory.Exists)
                {
                    return ScriptFolderScanResult.Failed("Scripts folder not found: " + rootPath);
                }

                var state = new ScanState(maxDepth);
                var root = new ScriptFolderNode(directory.Name, directory.FullName, isFolder: true);
                Fill(root, directory, depth: 0, state: state);

                return ScriptFolderScanResult.Success(root, state.FileCount, state.Fingerprint(), state.Truncated);
            }
            catch (Exception ex)
            {
                return ScriptFolderScanResult.Failed("Could not read the scripts folder: " + ex.Message);
            }
        }

        /// <summary>
        /// Reads a script file. Honours a byte-order mark, otherwise tries strict UTF-8
        /// and falls back to the system ANSI code page so older scripts stay readable.
        /// </summary>
        public static string ReadScript(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);

            if (HasBom(bytes))
            {
                using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    return reader.ReadToEnd();
                }
            }

            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        /// <summary>
        /// Menu label for a file or folder: an optional "01_" / "02-" ordering prefix is
        /// dropped and underscores become spaces, so "02_Index_rebuild.sql" shows as
        /// "Index rebuild".
        /// </summary>
        public static string DisplayName(string rawName)
        {
            string name = StripSortPrefix(rawName).Replace('_', ' ').Trim();
            return name.Length == 0 ? rawName : name;
        }

        private static bool HasBom(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return true; // UTF-8
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return true;                     // UTF-16 LE
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return true;                     // UTF-16 BE
            return false;
        }

        private static void Fill(ScriptFolderNode parent, DirectoryInfo directory, int depth, ScanState state)
        {
            DirectoryInfo[] subFolders;
            FileInfo[] files;

            try
            {
                subFolders = directory.GetDirectories();
                files = directory.GetFiles("*" + ScriptExtension);
            }
            catch (Exception)
            {
                // Unreadable branch (permissions, offline network path): skip it quietly —
                // the rest of the tree is still useful.
                return;
            }

            foreach (DirectoryInfo subFolder in subFolders.OrderBy(d => d.Name, SortComparer))
            {
                if (state.Truncated || IsIgnored(subFolder))
                {
                    continue;
                }

                if (depth + 1 > state.MaxDepth)
                {
                    // Make the cut-off visible instead of silently dropping the branch —
                    // but only when there is something behind it worth mentioning.
                    if (HasAnyContent(subFolder))
                    {
                        var marker = new ScriptFolderNode(
                            DisplayName(subFolder.Name) + "  (too deep)", subFolder.FullName, isFolder: true);
                        marker.IsTooDeepMarker = true;
                        parent.Children.Add(marker);
                    }

                    continue;
                }

                var node = new ScriptFolderNode(DisplayName(subFolder.Name), subFolder.FullName, isFolder: true);
                Fill(node, subFolder, depth + 1, state);

                // Empty folders add nothing to the menu.
                if (node.Children.Count > 0)
                {
                    parent.Children.Add(node);
                }
            }

            foreach (FileInfo file in files.OrderBy(f => f.Name, SortComparer))
            {
                if (IsIgnored(file) || file.Length > MaxFileBytes)
                {
                    continue;
                }

                if (state.FileCount >= MaxFiles)
                {
                    state.Truncated = true;
                    return;
                }

                var leaf = new ScriptFolderNode(
                    DisplayName(Path.GetFileNameWithoutExtension(file.Name)), file.FullName, isFolder: false);
                leaf.LastWrite = file.LastWriteTime;
                parent.Children.Add(leaf);

                state.Add(file);
            }
        }

        /// <summary>
        /// Shallow check used at the depth limit: is there anything at all below this
        /// folder? One listing only — we deliberately don't recurse past the limit.
        /// </summary>
        private static bool HasAnyContent(DirectoryInfo directory)
        {
            try
            {
                return directory.EnumerateFiles("*" + ScriptExtension).Any()
                    || directory.EnumerateDirectories().Any();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsIgnored(FileSystemInfo entry)
        {
            FileAttributes attributes;
            try
            {
                attributes = entry.Attributes;
            }
            catch (Exception)
            {
                return true;
            }

            if ((attributes & FileAttributes.Hidden) != 0 ||
                (attributes & FileAttributes.System) != 0 ||
                (attributes & FileAttributes.ReparsePoint) != 0) // don't follow symlinks/junctions
            {
                return true;
            }

            return entry is DirectoryInfo
                && IgnoredFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase);
        }

        private static string StripSortPrefix(string name)
        {
            int index = 0;
            while (index < name.Length && char.IsDigit(name[index]))
            {
                index++;
            }

            if (index == 0 || index == name.Length)
            {
                return name;
            }

            char separator = name[index];
            if (separator != '_' && separator != '-' && separator != '.' && separator != ' ')
            {
                return name;
            }

            return name.Substring(index + 1).TrimStart(' ', '_', '-', '.');
        }

        /// <summary>
        /// Orders entries the way the folder does: numeric prefixes first and in numeric
        /// order ("2_x" before "10_x"), everything else alphabetically.
        /// </summary>
        private sealed class NameComparer : IComparer<string>
        {
            public int Compare(string x, string y)
            {
                int left = LeadingNumber(x);
                int right = LeadingNumber(y);

                return left != right
                    ? left.CompareTo(right)
                    : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
            }

            private static int LeadingNumber(string name)
            {
                int index = 0;
                while (index < name.Length && char.IsDigit(name[index]))
                {
                    index++;
                }

                return index > 0
                    && int.TryParse(name.Substring(0, index), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                    ? value
                    : int.MaxValue;
            }
        }

        /// <summary>Running totals and the change fingerprint for one scan.</summary>
        private sealed class ScanState
        {
            private readonly StringBuilder _fingerprint = new StringBuilder();

            public ScanState(int maxDepth)
            {
                MaxDepth = Math.Max(1, maxDepth);
            }

            public int MaxDepth { get; }

            public int FileCount { get; private set; }

            public bool Truncated { get; set; }

            public void Add(FileInfo file)
            {
                FileCount++;
                _fingerprint.Append(file.FullName).Append("|").Append(file.LastWriteTimeUtc.Ticks).Append("\n");
            }

            public string Fingerprint() => _fingerprint.ToString();
        }
    }
}
