using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using SsmsToolset.Data;

namespace SsmsToolset.UI
{
    /// <summary>
    /// Turns a scanned script folder into the items of the "Scripts" menu: folders
    /// become submenus, *.sql files become clickable leaves whose <c>Tag</c> holds
    /// the full path.
    /// </summary>
    public static class ScriptMenuBuilder
    {
        /// <summary>
        /// Builds the whole menu content: the scripts (or a disabled explanation when
        /// there are none), a separator, the manual refresh item and the scan footer.
        /// </summary>
        /// <param name="result">Last scan outcome; null while the first scan runs.</param>
        /// <param name="lastScan">When that scan ran, for the footer; null if never.</param>
        /// <param name="onScriptClick">Invoked by a leaf whose Tag is the script path.</param>
        /// <param name="onRefreshClick">Invoked by the manual refresh item.</param>
        public static List<Control> Build(
            ScriptFolderScanResult result,
            DateTime? lastScan,
            RoutedEventHandler onScriptClick,
            RoutedEventHandler onRefreshClick)
        {
            var items = new List<Control>();

            if (result == null)
            {
                items.Add(Disabled("Scanning..."));
            }
            else if (result.Error != null)
            {
                items.Add(Disabled(result.Error));
            }
            else if (!result.HasScripts)
            {
                items.Add(Disabled("No scripts found in " + result.Root.FullPath));
            }
            else
            {
                foreach (ScriptFolderNode child in result.Root.Children)
                {
                    items.Add(BuildNode(child, onScriptClick));
                }

                if (result.Truncated)
                {
                    items.Add(Disabled($"(list truncated at {ScriptFolderScanner.MaxFiles} scripts)"));
                }
            }

            items.Add(new Separator());

            var refresh = new MenuItem { Header = "↻  Refresh scripts" };
            refresh.Click += onRefreshClick;
            items.Add(refresh);

            items.Add(Disabled(FooterText(result, lastScan)));

            return items;
        }

        private static MenuItem BuildNode(ScriptFolderNode node, RoutedEventHandler onScriptClick)
        {
            if (!node.IsFolder)
            {
                var leaf = new MenuItem
                {
                    Header = node.Name,
                    Tag = node.FullPath,
                    ToolTip = $"{node.FullPath}\nModified {node.LastWrite:yyyy-MM-dd HH:mm}"
                };
                leaf.Click += onScriptClick;
                return leaf;
            }

            var folder = new MenuItem { Header = node.Name, ToolTip = node.FullPath };

            if (node.IsTooDeepMarker)
            {
                folder.IsEnabled = false;
                return folder;
            }

            foreach (ScriptFolderNode child in node.Children)
            {
                folder.Items.Add(BuildNode(child, onScriptClick));
            }

            return folder;
        }

        private static string FooterText(ScriptFolderScanResult result, DateTime? lastScan)
        {
            string when = lastScan.HasValue ? lastScan.Value.ToString("HH:mm") : "never";
            int count = result?.FileCount ?? 0;
            return $"Last scan: {when} · {count} script(s)";
        }

        private static MenuItem Disabled(string header)
            => new MenuItem { Header = header, IsEnabled = false };
    }
}
