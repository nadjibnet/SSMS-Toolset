using System;
using System.IO;

namespace SsmsToolset.UI
{
    public enum ToolsetThemeKind
    {
        Dark,
        Light
    }

    /// <summary>Where an object action (Select Top, script) opens its SQL.</summary>
    public enum QueryTarget
    {
        ToolsetTab,
        NewSsmsQuery
    }

    /// <summary>
    /// Toolset preferences, shared by every panel and persisted to disk so they
    /// survive an SSMS restart. Settings are loaded on first use and saved
    /// whenever a value changes.
    /// </summary>
    public static class ToolsetSettings
    {
        private static ToolsetThemeKind _theme = ToolsetThemeKind.Dark;
        private static QueryTarget _queryTarget = QueryTarget.NewSsmsQuery;
        private static bool _showTables = true;
        private static bool _showViews = true;
        private static bool _showProcedures = true;
        private static bool _showFunctions = true;
        private static bool _showColumnsParams;
        private static bool _searchIncludeColumns;
        private static bool _aboutBlinked;
        private static string _scriptsFolder = string.Empty;
        private static bool _scriptsAutoScanEnabled = true;
        private static int _scriptsScanIntervalMinutes = 15;
        private static int _scriptsMaxDepth = 4;

        static ToolsetSettings()
        {
            Load();
        }

        public static ToolsetThemeKind Theme
        {
            get => _theme;
            set => Set(ref _theme, value);
        }

        public static QueryTarget QueryTarget
        {
            get => _queryTarget;
            set => Set(ref _queryTarget, value);
        }

        public static bool ShowTables
        {
            get => _showTables;
            set => Set(ref _showTables, value);
        }

        public static bool ShowViews
        {
            get => _showViews;
            set => Set(ref _showViews, value);
        }

        public static bool ShowProcedures
        {
            get => _showProcedures;
            set => Set(ref _showProcedures, value);
        }

        public static bool ShowFunctions
        {
            get => _showFunctions;
            set => Set(ref _showFunctions, value);
        }

        /// <summary>
        /// Whether to load and show the (potentially slow) "Columns/Params" column.
        /// Off by default so a normal object load stays fast.
        /// </summary>
        public static bool ShowColumnsParams
        {
            get => _showColumnsParams;
            set => Set(ref _showColumnsParams, value);
        }

        /// <summary>
        /// Whether an object search also matches tables/views by their column names.
        /// Off by default: it costs an extra catalog query per search.
        /// </summary>
        public static bool SearchIncludeColumns
        {
            get => _searchIncludeColumns;
            set => Set(ref _searchIncludeColumns, value);
        }

        /// <summary>
        /// Folder of the user's own *.sql scripts, scanned and mirrored into the
        /// "Scripts" menu. Empty means the feature is off.
        /// </summary>
        public static string ScriptsFolder
        {
            get => _scriptsFolder;
            set => Set(ref _scriptsFolder, value ?? string.Empty);
        }

        /// <summary>Whether the scripts folder is rescanned periodically.</summary>
        public static bool ScriptsAutoScanEnabled
        {
            get => _scriptsAutoScanEnabled;
            set => Set(ref _scriptsAutoScanEnabled, value);
        }

        /// <summary>Minutes between automatic rescans; clamped to 1..1440.</summary>
        public static int ScriptsScanIntervalMinutes
        {
            get => _scriptsScanIntervalMinutes;
            set => Set(ref _scriptsScanIntervalMinutes, Clamp(value, 1, 1440));
        }

        /// <summary>How many subfolder levels are mirrored as submenus; clamped to 1..10.</summary>
        public static int ScriptsMaxDepth
        {
            get => _scriptsMaxDepth;
            set => Set(ref _scriptsMaxDepth, Clamp(value, 1, 10));
        }

        /// <summary>True once the About button has done its one-time attention blink.</summary>
        public static bool AboutBlinked
        {
            get => _aboutBlinked;
            set => Set(ref _aboutBlinked, value);
        }

        private static int Clamp(int value, int min, int max)
            => value < min ? min : (value > max ? max : value);

        private static void Set<T>(ref T field, T value)
        {
            if (!Equals(field, value))
            {
                field = value;
                Save();
            }
        }

        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SsmsToolset",
            "settings.ini");

        private static void Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return;
                }

                foreach (string line in File.ReadAllLines(SettingsPath))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();

                    switch (key.ToLowerInvariant())
                    {
                        case "theme":
                            if (Enum.TryParse(value, true, out ToolsetThemeKind theme)) _theme = theme;
                            break;
                        case "querytarget":
                            if (Enum.TryParse(value, true, out QueryTarget target)) _queryTarget = target;
                            break;
                        case "showtables":
                            if (bool.TryParse(value, out bool t)) _showTables = t;
                            break;
                        case "showviews":
                            if (bool.TryParse(value, out bool v)) _showViews = v;
                            break;
                        case "showprocedures":
                            if (bool.TryParse(value, out bool p)) _showProcedures = p;
                            break;
                        case "showfunctions":
                            if (bool.TryParse(value, out bool f)) _showFunctions = f;
                            break;
                        case "showcolumnsparams":
                            if (bool.TryParse(value, out bool cp)) _showColumnsParams = cp;
                            break;
                        case "searchincludecolumns":
                            if (bool.TryParse(value, out bool sic)) _searchIncludeColumns = sic;
                            break;
                        case "aboutblinked":
                            if (bool.TryParse(value, out bool ab)) _aboutBlinked = ab;
                            break;
                        case "scriptsfolder":
                            _scriptsFolder = value;
                            break;
                        case "scriptsautoscanenabled":
                            if (bool.TryParse(value, out bool sa)) _scriptsAutoScanEnabled = sa;
                            break;
                        case "scriptsscanintervalminutes":
                            if (int.TryParse(value, out int si)) _scriptsScanIntervalMinutes = Clamp(si, 1, 1440);
                            break;
                        case "scriptsmaxdepth":
                            if (int.TryParse(value, out int sd)) _scriptsMaxDepth = Clamp(sd, 1, 10);
                            break;
                    }
                }
            }
            catch
            {
                // Corrupt or unreadable settings: fall back to defaults.
            }
        }

        private static void Save()
        {
            try
            {
                string directory = Path.GetDirectoryName(SettingsPath);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string contents =
                    $"Theme={_theme}\r\n" +
                    $"QueryTarget={_queryTarget}\r\n" +
                    $"ShowTables={_showTables}\r\n" +
                    $"ShowViews={_showViews}\r\n" +
                    $"ShowProcedures={_showProcedures}\r\n" +
                    $"ShowFunctions={_showFunctions}\r\n" +
                    $"ShowColumnsParams={_showColumnsParams}\r\n" +
                    $"SearchIncludeColumns={_searchIncludeColumns}\r\n" +
                    $"AboutBlinked={_aboutBlinked}\r\n" +
                    $"ScriptsFolder={_scriptsFolder}\r\n" +
                    $"ScriptsAutoScanEnabled={_scriptsAutoScanEnabled}\r\n" +
                    $"ScriptsScanIntervalMinutes={_scriptsScanIntervalMinutes}\r\n" +
                    $"ScriptsMaxDepth={_scriptsMaxDepth}\r\n";
                File.WriteAllText(SettingsPath, contents);
            }
            catch
            {
                // Non-fatal: settings just won't persist this time.
            }
        }
    }
}
