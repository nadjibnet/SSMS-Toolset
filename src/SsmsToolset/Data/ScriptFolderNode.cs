using System;
using System.Collections.Generic;

namespace SsmsToolset.Data
{
    /// <summary>
    /// One entry of the user's script folder: either a folder (with children) or a
    /// single script file. The tree mirrors the folder layout on disk and is turned
    /// into menu items by <see cref="SsmsToolset.UI.ScriptMenuBuilder"/>.
    /// </summary>
    public sealed class ScriptFolderNode
    {
        public ScriptFolderNode(string name, string fullPath, bool isFolder)
        {
            Name = name;
            FullPath = fullPath;
            IsFolder = isFolder;
            Children = isFolder ? new List<ScriptFolderNode>() : null;
        }

        /// <summary>Display label (extension and sort prefix stripped, '_' turned into spaces).</summary>
        public string Name { get; }

        public string FullPath { get; }

        public bool IsFolder { get; }

        /// <summary>Children of a folder node; <c>null</c> for files.</summary>
        public List<ScriptFolderNode> Children { get; }

        /// <summary>Last write time of a file node, shown in its tooltip.</summary>
        public DateTime LastWrite { get; set; }

        /// <summary>True for the placeholder shown where the depth limit cut the tree off.</summary>
        public bool IsTooDeepMarker { get; set; }
    }

    /// <summary>Outcome of one scan of the configured script folder.</summary>
    public sealed class ScriptFolderScanResult
    {
        private ScriptFolderScanResult(ScriptFolderNode root, int fileCount, string fingerprint, bool truncated, string error)
        {
            Root = root;
            FileCount = fileCount;
            Fingerprint = fingerprint;
            Truncated = truncated;
            Error = error;
        }

        /// <summary>Root folder node; <c>null</c> when the scan failed.</summary>
        public ScriptFolderNode Root { get; }

        public int FileCount { get; }

        /// <summary>
        /// Cheap signature of what was found (relative paths + write times). When it is
        /// unchanged since the previous scan the menu does not need rebuilding.
        /// </summary>
        public string Fingerprint { get; }

        /// <summary>True when the item cap was hit and the listing is incomplete.</summary>
        public bool Truncated { get; }

        /// <summary>Why the scan produced nothing usable; <c>null</c> on success.</summary>
        public string Error { get; }

        public bool HasScripts => FileCount > 0;

        public static ScriptFolderScanResult Success(ScriptFolderNode root, int fileCount, string fingerprint, bool truncated)
            => new ScriptFolderScanResult(root, fileCount, fingerprint, truncated, null);

        public static ScriptFolderScanResult Failed(string error)
            => new ScriptFolderScanResult(null, 0, "error:" + error, false, error);
    }
}
