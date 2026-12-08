using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SsmsToolset.Data;

namespace SsmsToolset.UI
{
    /// <summary>
    /// The panel shown when you pick "SSMS Toolset" on a database node.
    ///
    ///  - <b>Objects</b> tab: searchable inventory of tables/views/procs/functions,
    ///    with per-row actions (Select Top N, Script as CREATE).
    ///  - <b>Query</b> tab: run ad-hoc SQL against the database's connection.
    ///
    /// The options menu toggles the dark/light theme and where object actions open
    /// their SQL (this panel's Query tab, or a new native SSMS query window).
    /// </summary>
    public partial class ToolsetPanelControl : UserControl
    {
        private readonly string _connectionString;

        /// <summary>Host callback that opens a new native SSMS query with the given SQL.</summary>
        private readonly Action<string> _openInSsmsQuery;

        /// <summary>The most recent Query-tab result, kept so it can be exported.</summary>
        private DataTable _lastResult;

        /// <summary>The object whose full definition is shown in the Full definition tab.</summary>
        private DatabaseObject _fullDefTarget;

        private readonly ObservableCollection<DatabaseObject> _objects = new ObservableCollection<DatabaseObject>();

        /// <summary>Full loaded inventory; the grid shows this (name mode) or definition-search hits.</summary>
        private readonly List<DatabaseObject> _inventory = new List<DatabaseObject>();

        private ICollectionView _objectsView;
        private string _searchTerm = string.Empty;
        private bool _suppressToggle;

        /// <summary>When true the search box queries object bodies instead of filtering by name.</summary>
        private bool _searchInDefinitions;

        /// <summary>Restarted on each keystroke; fires the search 500 ms after typing stops.</summary>
        private DispatcherTimer _searchDebounce;

        /// <summary>Debounces the Columns/Params header highlight box (500 ms after typing stops).</summary>
        private DispatcherTimer _columnsHighlightDebounce;

        /// <summary>Latest text typed in the highlight box, applied when the debounce fires.</summary>
        private string _pendingColumnsHighlight = string.Empty;

        /// <summary>Wired by the host after the frame is shown; docks the tool window.</summary>
        public Action DockAction { get; set; }

        /// <summary>
        /// Live highlight term for the Columns/Params column. Bound to the search
        /// box in that column's header and to each cell's highlighter, so typing
        /// yellow-highlights matching text in every cell without hiding any rows.
        /// </summary>
        public static readonly DependencyProperty ColumnsHighlightProperty =
            DependencyProperty.Register(
                nameof(ColumnsHighlight), typeof(string), typeof(ToolsetPanelControl),
                new PropertyMetadata(string.Empty));

        public string ColumnsHighlight
        {
            get => (string)GetValue(ColumnsHighlightProperty);
            set => SetValue(ColumnsHighlightProperty, value);
        }

        public ToolsetPanelControl(string databaseName, string serverName, string connectionString, Action<string> openInSsmsQuery = null)
        {
            _connectionString = connectionString;
            _openInSsmsQuery = openInSsmsQuery;

            InitializeComponent();
            ToolsetTheme.Apply(this, ToolsetSettings.Theme);
            DatabaseBadge.Text = string.IsNullOrEmpty(serverName)
                ? databaseName
                : $"{databaseName} @ {serverName}";

            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = $"v{version.Major}.{version.Minor}.{version.Build}";

            _objectsView = CollectionViewSource.GetDefaultView(_objects);
            _objectsView.Filter = FilterObject;
            ObjectsGrid.ItemsSource = _objectsView;

            _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _searchDebounce.Tick += (s, e) => { _searchDebounce.Stop(); RunSearch(); };

            _columnsHighlightDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _columnsHighlightDebounce.Tick += (s, e) =>
            {
                _columnsHighlightDebounce.Stop();
                ColumnsHighlight = _pendingColumnsHighlight;
            };

            _suppressToggle = true;
            ToggleTables.IsChecked = ToolsetSettings.ShowTables;
            ToggleViews.IsChecked = ToolsetSettings.ShowViews;
            ToggleProcedures.IsChecked = ToolsetSettings.ShowProcedures;
            ToggleFunctions.IsChecked = ToolsetSettings.ShowFunctions;
            SearchIncludeColumns.IsChecked = ToolsetSettings.SearchIncludeColumns;
            _suppressToggle = false;

            TrackCellClicks(ObjectsGrid);
            TrackCellClicks(ResultGrid);
            TrackCellClicks(BuilderGrid);

            ApplyColumnsParamsVisibility();
            InitializeBuilder();
            LoadObjectsAsync();
            InitializeScriptsMenu();

            Loaded += (s, e) => MaybeBlinkAboutButton();
        }

        /// <summary>
        /// Blinks the About button 5 times the very first time the panel is opened,
        /// then sets a flag so it never blinks again.
        /// </summary>
        private void MaybeBlinkAboutButton()
        {
            if (ToolsetSettings.AboutBlinked)
            {
                return;
            }

            ToolsetSettings.AboutBlinked = true;
            BlinkAboutButton();
        }

        private void BlinkAboutButton()
        {
            Color baseColor = (TryFindResource("T.SubtleBtnBg") as SolidColorBrush)?.Color ?? Colors.Gray;
            Color flashColor = (TryFindResource("T.AccentBtnBg") as SolidColorBrush)?.Color ?? Colors.DodgerBlue;

            // Give the button its own animatable brush, then restore the themed one.
            var brush = new SolidColorBrush(baseColor);
            AboutBtn.Background = brush;

            var animation = new ColorAnimation
            {
                To = flashColor,
                Duration = TimeSpan.FromMilliseconds(280),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(5)
            };
            animation.Completed += (s, e) => AboutBtn.SetResourceReference(BackgroundProperty, "T.SubtleBtnBg");
            brush.BeginAnimation(SolidColorBrush.ColorProperty, animation);
        }

        // ── Toolbar: refresh + type toggles ─────────────────────────────────

        private void RefreshBtn_Click(object sender, RoutedEventArgs e) => LoadObjectsAsync();

        private void SamplesBtn_Click(object sender, RoutedEventArgs e)
        {
            SamplesBtn.ContextMenu.PlacementTarget = SamplesBtn;
            SamplesBtn.ContextMenu.Placement = PlacementMode.Bottom;
            SamplesBtn.ContextMenu.IsOpen = true;
        }

        // Samples -> "Show Migrations": SELECT TOP 10 per table containing "Migration".
        private async void ShowMigrations_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            try
            {
                string sql = await Task.Run(() => SqlScriptGenerator.BuildMigrationSamples(_connectionString));
                DeliverSql(sql, executeInToolset: true);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Failed to build migration samples: {ex.Message}";
            }
        }

        private void TypeToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_suppressToggle)
            {
                return;
            }

            // Persist toggle state, then filter the loaded list live. (Unchecked types
            // are also excluded from the next Refresh query.)
            ToolsetSettings.ShowTables = ToggleTables.IsChecked == true;
            ToolsetSettings.ShowViews = ToggleViews.IsChecked == true;
            ToolsetSettings.ShowProcedures = ToggleProcedures.IsChecked == true;
            ToolsetSettings.ShowFunctions = ToggleFunctions.IsChecked == true;

            _objectsView?.Refresh();
            UpdateObjectsStatus();
        }

        private static bool IsTypeEnabled(string typeLabel)
        {
            switch (typeLabel)
            {
                case "Table": return ToolsetSettings.ShowTables;
                case "View": return ToolsetSettings.ShowViews;
                case "Procedure": return ToolsetSettings.ShowProcedures;
                case "Function": return ToolsetSettings.ShowFunctions;
                default: return true;
            }
        }

        // ── Options menu ────────────────────────────────────────────────────

        private void OptionsBtn_Click(object sender, RoutedEventArgs e)
        {
            SyncOptionChecks();
            OptionsBtn.ContextMenu.PlacementTarget = OptionsBtn;
            OptionsBtn.ContextMenu.Placement = PlacementMode.Bottom;
            OptionsBtn.ContextMenu.IsOpen = true;
        }

        private void SyncOptionChecks()
        {
            ThemeDarkItem.IsChecked = ToolsetSettings.Theme == ToolsetThemeKind.Dark;
            ThemeLightItem.IsChecked = ToolsetSettings.Theme == ToolsetThemeKind.Light;

            TargetSsmsItem.IsEnabled = _openInSsmsQuery != null;
            TargetToolsetItem.IsChecked = ToolsetSettings.QueryTarget == QueryTarget.ToolsetTab;
            TargetSsmsItem.IsChecked = ToolsetSettings.QueryTarget == QueryTarget.NewSsmsQuery;

            ShowColumnsItem.IsChecked = ToolsetSettings.ShowColumnsParams;

            SyncScriptsOptionChecks();
        }

        private void ShowColumns_Click(object sender, RoutedEventArgs e)
        {
            bool enabled = ShowColumnsItem.IsChecked == true;
            ToolsetSettings.ShowColumnsParams = enabled;
            ApplyColumnsParamsVisibility();

            // Turning it on requires the extra column/parameter queries, so reload.
            if (enabled)
            {
                LoadObjectsAsync();
            }
        }

        private void ApplyColumnsParamsVisibility()
        {
            if (ColumnsParamsColumn != null)
            {
                ColumnsParamsColumn.Visibility =
                    ToolsetSettings.ShowColumnsParams ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ThemeDark_Click(object sender, RoutedEventArgs e) => SetTheme(ToolsetThemeKind.Dark);
        private void ThemeLight_Click(object sender, RoutedEventArgs e) => SetTheme(ToolsetThemeKind.Light);

        private void SetTheme(ToolsetThemeKind kind)
        {
            ToolsetSettings.Theme = kind;
            ToolsetTheme.Apply(this, kind);
            SyncOptionChecks();
        }

        private void TargetToolset_Click(object sender, RoutedEventArgs e)
        {
            ToolsetSettings.QueryTarget = QueryTarget.ToolsetTab;
            SyncOptionChecks();
        }

        private void TargetSsms_Click(object sender, RoutedEventArgs e)
        {
            ToolsetSettings.QueryTarget = _openInSsmsQuery != null ? QueryTarget.NewSsmsQuery : QueryTarget.ToolsetTab;
            SyncOptionChecks();
        }

        // ── User scripts menu ───────────────────────────────────────────────

        /// <summary>Rescans the user's script folder on the configured period.</summary>
        private DispatcherTimer _scriptsScanTimer;

        /// <summary>Latest scan of the script folder; null until the first one lands.</summary>
        private ScriptFolderScanResult _scriptsScan;

        private DateTime? _scriptsScanTime;
        private bool _scriptsScanning;

        /// <summary>The "Last scan: …" item, refreshed in place when nothing changed.</summary>
        private MenuItem _scriptsFooterItem;

        private void InitializeScriptsMenu()
        {
            _scriptsScanTimer = new DispatcherTimer();
            _scriptsScanTimer.Tick += (s, e) => ScanScriptsAsync(force: false);

            RebuildScriptsMenu();
            ApplyScriptsTimer();
            ScanScriptsAsync(force: true);

            // The tool window unloads the panel when it is hidden; don't keep ticking then.
            Loaded += (s, e) => { ApplyScriptsTimer(); ScanScriptsAsync(force: false); };
            Unloaded += (s, e) => _scriptsScanTimer.Stop();
        }

        /// <summary>Starts, restarts or stops the periodic scan from the current settings.</summary>
        private void ApplyScriptsTimer()
        {
            _scriptsScanTimer.Stop();

            if (!ToolsetSettings.ScriptsAutoScanEnabled || string.IsNullOrWhiteSpace(ToolsetSettings.ScriptsFolder))
            {
                return;
            }

            _scriptsScanTimer.Interval = TimeSpan.FromMinutes(ToolsetSettings.ScriptsScanIntervalMinutes);
            _scriptsScanTimer.Start();
        }

        /// <summary>
        /// Scans the folder off the UI thread, then rebuilds the menu — but only when the
        /// contents actually changed (or the user asked), and never while the menu is open.
        /// </summary>
        private async void ScanScriptsAsync(bool force)
        {
            if (_scriptsScanning || (!force && ScriptsBtn.ContextMenu?.IsOpen == true))
            {
                return;
            }

            _scriptsScanning = true;
            try
            {
                string folder = ToolsetSettings.ScriptsFolder;
                int depth = ToolsetSettings.ScriptsMaxDepth;

                ScriptFolderScanResult result = await Task.Run(() => ScriptFolderScanner.Scan(folder, depth));

                bool changed = _scriptsScan == null || _scriptsScan.Fingerprint != result.Fingerprint;
                _scriptsScan = result;
                _scriptsScanTime = DateTime.Now;

                if (changed || force)
                {
                    RebuildScriptsMenu();
                }
                else if (_scriptsFooterItem != null)
                {
                    _scriptsFooterItem.Header = $"Last scan: {_scriptsScanTime:HH:mm} · {result.FileCount} script(s)";
                }
            }
            catch (Exception ex)
            {
                _scriptsScan = ScriptFolderScanResult.Failed("Scan failed: " + ex.Message);
                RebuildScriptsMenu();
            }
            finally
            {
                _scriptsScanning = false;
            }
        }

        private void RebuildScriptsMenu()
        {
            ContextMenu menu = ScriptsBtn.ContextMenu;
            if (menu == null)
            {
                return;
            }

            menu.Items.Clear();
            foreach (Control item in ScriptMenuBuilder.Build(_scriptsScan, _scriptsScanTime, ScriptItem_Click, RefreshScripts_Click))
            {
                menu.Items.Add(item);
            }

            _scriptsFooterItem = menu.Items.Count > 0
                ? menu.Items[menu.Items.Count - 1] as MenuItem
                : null;
        }

        private void ScriptsBtn_Click(object sender, RoutedEventArgs e)
        {
            ScriptsBtn.ContextMenu.PlacementTarget = ScriptsBtn;
            ScriptsBtn.ContextMenu.Placement = PlacementMode.Bottom;
            ScriptsBtn.ContextMenu.IsOpen = true;
        }

        /// <summary>
        /// Opens the clicked script in a query — same delivery as the object actions
        /// (Select Top 100/1000), but never executed: the SQL is just loaded.
        /// </summary>
        private void ScriptItem_Click(object sender, RoutedEventArgs e)
        {
            string path = (sender as MenuItem)?.Tag as string;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                DeliverSql(ScriptFolderScanner.ReadScript(path), executeInToolset: false);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Could not read {path}\n-- {ex.Message}";
            }
        }

        private void RefreshScripts_Click(object sender, RoutedEventArgs e) => ScanScriptsAsync(force: true);

        private void ScriptsFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Folder containing your .sql scripts";
                dialog.ShowNewFolderButton = false;

                string current = ToolsetSettings.ScriptsFolder;
                if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
                {
                    dialog.SelectedPath = current;
                }

                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                {
                    return;
                }

                ToolsetSettings.ScriptsFolder = dialog.SelectedPath;
            }

            ApplyScriptsTimer();
            ScanScriptsAsync(force: true);
        }

        private void ScriptsAutoScan_Click(object sender, RoutedEventArgs e)
        {
            ToolsetSettings.ScriptsAutoScanEnabled = ScriptsAutoScanItem.IsChecked == true;
            ApplyScriptsTimer();
            SyncOptionChecks();
        }

        private void ScriptsInterval_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as MenuItem)?.Tag is string tag && int.TryParse(tag, out int minutes))
            {
                ToolsetSettings.ScriptsScanIntervalMinutes = minutes;
                ApplyScriptsTimer();
            }

            SyncOptionChecks();
        }

        private void OpenScriptsFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = ToolsetSettings.ScriptsFolder;
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // Explorer unavailable: nothing useful to do, and no reason to nag.
            }
        }

        private void SyncScriptsOptionChecks()
        {
            bool hasFolder = !string.IsNullOrWhiteSpace(ToolsetSettings.ScriptsFolder);

            ScriptsFolderItem.ToolTip = hasFolder ? ToolsetSettings.ScriptsFolder : "No folder set";
            ScriptsAutoScanItem.IsChecked = ToolsetSettings.ScriptsAutoScanEnabled;
            ScriptsAutoScanItem.IsEnabled = hasFolder;
            OpenScriptsFolderItem.IsEnabled = hasFolder && Directory.Exists(ToolsetSettings.ScriptsFolder);

            int interval = ToolsetSettings.ScriptsScanIntervalMinutes;
            ScriptsEvery1.IsChecked = interval == 1;
            ScriptsEvery5.IsChecked = interval == 5;
            ScriptsEvery15.IsChecked = interval == 15;
            ScriptsEvery30.IsChecked = interval == 30;
            ScriptsEvery60.IsChecked = interval == 60;
        }

        // ── Object actions (row context menu) ───────────────────────────────

        private static DatabaseObject TargetOf(object sender)
            => (sender as FrameworkElement)?.DataContext as DatabaseObject;

        // "Select Top 100 *": plain SELECT TOP (100) *.
        private void SelectTop100_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetOf(sender);
            if (target == null)
            {
                return;
            }

            if (!SqlScriptGenerator.SupportsSelectTop(target))
            {
                ShowSelectTopUnsupported(target);
                return;
            }

            DeliverSql(SqlScriptGenerator.SelectTop(target, 100), executeInToolset: true);
        }

        // "Select Top 1000 (all columns)": explicit column list (round-trips to the DB).
        private async void SelectTop1000_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetOf(sender);
            if (target == null)
            {
                return;
            }

            if (!SqlScriptGenerator.SupportsSelectTop(target))
            {
                ShowSelectTopUnsupported(target);
                return;
            }

            if (string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            try
            {
                string sql = await Task.Run(
                    () => SqlScriptGenerator.SelectTopAllColumns(_connectionString, target, 1000));
                DeliverSql(sql, executeInToolset: true);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Failed to build SELECT for {target.FullName}: {ex.Message}";
            }
        }

        private void ShowSelectTopUnsupported(DatabaseObject target)
        {
            MainTabs.SelectedItem = QueryTab;
            InputBox.Text = $"-- Select Top applies to tables and views, not {target.TypeLabel.ToLowerInvariant()}s.";
        }

        // "Update (all columns, commented)": a fully commented-out UPDATE template.
        private async void Update_Click(object sender, RoutedEventArgs e)
            => await BuildModifyScript(TargetOf(sender), o => SqlScriptGenerator.UpdateStatement(_connectionString, o));

        // "Delete from (WHERE key)": a DELETE keyed on the primary key.
        private async void Delete_Click(object sender, RoutedEventArgs e)
            => await BuildModifyScript(TargetOf(sender), o => SqlScriptGenerator.DeleteStatement(_connectionString, o));

        // "Execute (with parameters)": an EXEC / SELECT template for procs/functions.
        private async void Exec_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetOf(sender);
            if (target == null || !target.IsExecutable || string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            try
            {
                string sql = await Task.Run(() => SqlScriptGenerator.ExecTemplate(_connectionString, target));
                DeliverSql(sql, executeInToolset: false);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Failed to build EXEC template for {target.FullName}: {ex.Message}";
            }
        }

        /// <summary>
        /// Shared runner for UPDATE/DELETE: builds the SQL off the UI thread and
        /// drops it into the target destination — never executing it.
        /// </summary>
        private async Task BuildModifyScript(DatabaseObject target, Func<DatabaseObject, string> build)
        {
            if (target == null || !target.IsTabular || string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            try
            {
                string sql = await Task.Run(() => build(target));
                DeliverSql(sql, executeInToolset: false);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Failed to build statement for {target.FullName}: {ex.Message}";
            }
        }

        // "Full definition": run sp_help and present its result sets in the dedicated
        // Full definition tab, each set rendered as its own titled card.
        private async void ObjectInfo_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetOf(sender);
            if (target == null)
            {
                return;
            }

            _fullDefTarget = target;
            MainTabs.SelectedItem = FullDefTab;
            await LoadFullDefinitionAsync();
        }

        private async void ScriptCreate_Click(object sender, RoutedEventArgs e)
        {
            var target = TargetOf(sender);
            if (target == null || string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            try
            {
                string script = await Task.Run(() => SqlScriptGenerator.BuildCreateScript(_connectionString, target));
                DeliverSql(script, executeInToolset: false);
            }
            catch (Exception ex)
            {
                MainTabs.SelectedItem = QueryTab;
                InputBox.Text = $"-- Failed to script {target.FullName}: {ex.Message}";
            }
        }

        /// <summary>
        /// Sends generated SQL to the configured destination: a new SSMS query
        /// window, or this panel's Query tab (executing it when asked).
        /// </summary>
        private void DeliverSql(string sql, bool executeInToolset)
        {
            if (ToolsetSettings.QueryTarget == QueryTarget.NewSsmsQuery && _openInSsmsQuery != null)
            {
                try
                {
                    _openInSsmsQuery(sql);
                    return;
                }
                catch (Exception ex)
                {
                    MainTabs.SelectedItem = QueryTab;
                    InputBox.Text = $"-- Could not open a new SSMS query ({ex.Message}). Showing it here instead:\n\n{sql}";
                    return;
                }
            }

            MainTabs.SelectedItem = QueryTab;
            InputBox.Text = sql;
            if (executeInToolset)
            {
                RunCurrentQuery();
            }
        }

        // ── Objects tab ─────────────────────────────────────────────────────

        private async void LoadObjectsAsync()
        {
            if (string.IsNullOrEmpty(_connectionString))
            {
                ObjectsStatus.Text = "No connection available for this database.";
                return;
            }

            ObjectsStatus.Text = "Loading objects...";
            try
            {
                var loaded = await Task.Run(() => DatabaseObjectService.Load(
                    _connectionString,
                    ToolsetSettings.ShowTables,
                    ToolsetSettings.ShowViews,
                    ToolsetSettings.ShowProcedures,
                    ToolsetSettings.ShowFunctions,
                    ToolsetSettings.ShowColumnsParams));

                _inventory.Clear();
                _inventory.AddRange(loaded);

                // Re-render under the current search mode/term (definition search, if
                // active, re-queries; otherwise the inventory is shown/filtered by name).
                RunSearch();
                PopulateBuilderTables();
            }
            catch (Exception ex)
            {
                ObjectsStatus.Text = "Error loading objects: " + ex.Message;
            }
        }

        // Highlight box in the Columns/Params header: debounce so re-rendering every
        // cell only happens 500 ms after the user stops typing (same as the search box).
        private void ColumnsHighlightBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _pendingColumnsHighlight = ((TextBox)sender).Text ?? string.Empty;
            _columnsHighlightDebounce.Stop();
            _columnsHighlightDebounce.Start();
        }

        // ── Copy (every data grid) ──────────────────────────────────────────

        /// <summary>Text of the cell last right-clicked, in whichever grid it was.</summary>
        private string _lastCellText = string.Empty;

        /// <summary>The row and grid that cell belonged to, for "Copy full line".</summary>
        private DataGridRow _lastRow;

        private DataGrid _lastGrid;

        /// <summary>
        /// Makes a grid remember the cell under a right-click, so the "Copy" item of
        /// its context menu knows which value to copy. Menus live on the grid (or,
        /// for the objects list, on the row), neither of which carries the cell.
        /// </summary>
        private void TrackCellClicks(DataGrid grid)
        {
            grid.PreviewMouseRightButtonDown += (s, e) =>
            {
                var source = e.OriginalSource as DependencyObject;
                _lastCellText = CellTextAt(source);
                _lastRow = Ancestor<DataGridRow>(source);
                _lastGrid = grid;
            };
        }

        private static string CellTextAt(DependencyObject source)
            => Ancestor<DataGridCell>(source) is DataGridCell cell ? CellText(cell) : string.Empty;

        /// <summary>Walks up the tree (visual, then logical) to the nearest T.</summary>
        private static T Ancestor<T>(DependencyObject source) where T : DependencyObject
        {
            while (source != null && !(source is T))
            {
                source = source is Visual || source is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }

            return source as T;
        }

        private static string CellText(DataGridCell cell) => ContentText(cell.Content);

        private static string ContentText(object content)
        {
            switch (content)
            {
                case null: return string.Empty;
                case TextBlock text: return text.Text;
                case TextBox box: return box.Text;
                case CheckBox check: return check.IsChecked == true ? "True" : "False";
                case string plain: return plain;
            }

            // A templated cell (the Columns/Params column, the builder's Sort box, …)
            // holds a presenter whose Content is the *row* object, so ToString() would
            // give a type name. Read what is actually rendered instead.
            if (content is DependencyObject element)
            {
                string rendered = RenderedText(element).Trim();
                if (rendered.Length > 0)
                {
                    return rendered;
                }

                return content is ContentPresenter presenter && presenter.Content is string presented
                    ? presented
                    : string.Empty;
            }

            return content.ToString();
        }

        /// <summary>Concatenates the text of every text-bearing element below this one.</summary>
        private static string RenderedText(DependencyObject element)
        {
            switch (element)
            {
                case TextBlock text: return text.Text;
                case TextBox box: return box.Text;
                case CheckBox check: return check.IsChecked == true ? "True" : "False";
                case ComboBox combo: return combo.Text;
            }

            var parts = new List<string>();
            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
            {
                string part = RenderedText(VisualTreeHelper.GetChild(element, i));
                if (!string.IsNullOrEmpty(part))
                {
                    parts.Add(part);
                }
            }

            return string.Join(" ", parts);
        }

        private void CopyCell_Click(object sender, RoutedEventArgs e) => CopyToClipboard(_lastCellText);

        /// <summary>
        /// Copies every visible cell of the right-clicked row, tab separated — the same
        /// layout the Query tab's Copy button produces, so it pastes into a sheet.
        /// </summary>
        private void CopyRow_Click(object sender, RoutedEventArgs e)
        {
            if (_lastRow == null || _lastGrid == null)
            {
                return;
            }

            var values = _lastGrid.Columns
                .Where(c => c.Visibility == Visibility.Visible)
                .OrderBy(c => c.DisplayIndex)
                .Select(c => ContentText(c.GetCellContent(_lastRow)))
                .ToList();

            CopyToClipboard(string.Join("\t", values));
        }

        private static void CopyToClipboard(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception)
            {
                // The clipboard can be held by another process; nothing worth a dialog.
            }
        }

        private void SearchIncludeColumns_Click(object sender, RoutedEventArgs e)
        {
            ToolsetSettings.SearchIncludeColumns = SearchIncludeColumns.IsChecked == true;
            RunSearch();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchPlaceholder.Visibility =
                string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;

            // Debounce: (re)start the 500 ms timer; the search fires once typing pauses.
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }

        private void SearchMode_Click(object sender, RoutedEventArgs e)
        {
            // Definition search works on bodies, so column names add nothing there.
            SearchIncludeColumns.IsEnabled = SearchInDefinitions.IsChecked != true;
            _searchInDefinitions = SearchInDefinitions.IsChecked == true;
            SearchPlaceholder.Text = _searchInDefinitions
                ? "Search inside definitions (views, procs, functions)..."
                : "Search objects (accent-insensitive)...";

            _searchDebounce.Stop();
            RunSearch();
        }

        /// <summary>
        /// Renders the grid for the current mode: an in-memory accent-insensitive
        /// name filter over the inventory, or a server-side search of object bodies.
        /// </summary>
        private async void RunSearch()
        {
            if (string.IsNullOrEmpty(_connectionString))
            {
                return;
            }

            string term = (SearchBox.Text ?? string.Empty).Trim();

            if (_searchInDefinitions && term.Length > 0)
            {
                // Definition search is done in SQL, so the in-memory name filter is off.
                _searchTerm = string.Empty;
                ObjectsStatus.Text = "Searching definitions...";
                try
                {
                    var hits = await Task.Run(() => DatabaseObjectService.SearchDefinitions(
                        _connectionString,
                        term,
                        ToolsetSettings.ShowViews,
                        ToolsetSettings.ShowProcedures,
                        ToolsetSettings.ShowFunctions));
                    SetObjects(hits);
                }
                catch (Exception ex)
                {
                    ObjectsStatus.Text = "Search error: " + ex.Message;
                    return;
                }
            }
            else if (ToolsetSettings.SearchIncludeColumns && term.Length > 0)
            {
                // Name matches, plus every table/view carrying a column with that name.
                // The merge happens here so an object matched by name is never lost.
                _searchTerm = string.Empty;
                ObjectsStatus.Text = "Searching names and columns...";
                try
                {
                    HashSet<int> owners = await Task.Run(() => DatabaseObjectService.SearchColumnOwners(
                        _connectionString,
                        term,
                        ToolsetSettings.ShowTables,
                        ToolsetSettings.ShowViews));

                    string normalized = TextNormalizer.Normalize(term);
                    SetObjects(_inventory
                        .Where(o => owners.Contains(o.ObjectId)
                                    || (o.SearchKey != null && o.SearchKey.Contains(normalized)))
                        .ToList());
                }
                catch (Exception ex)
                {
                    ObjectsStatus.Text = "Search error: " + ex.Message;
                    return;
                }
            }
            else
            {
                _searchTerm = _searchInDefinitions ? string.Empty : TextNormalizer.Normalize(term);
                SetObjects(_inventory);
            }

            _objectsView?.Refresh();
            UpdateObjectsStatus();
        }

        private void SetObjects(IEnumerable<DatabaseObject> items)
        {
            _objects.Clear();
            foreach (var item in items)
            {
                _objects.Add(item);
            }
        }

        private bool FilterObject(object item)
        {
            var dbObject = (DatabaseObject)item;

            if (!IsTypeEnabled(dbObject.TypeLabel))
            {
                return false;
            }

            if (string.IsNullOrEmpty(_searchTerm))
            {
                return true;
            }

            return dbObject.SearchKey != null && dbObject.SearchKey.Contains(_searchTerm);
        }

        private void UpdateObjectsStatus()
        {
            int total = _objects.Count;
            int shown = _objectsView.Cast<object>().Count();
            ObjectsStatus.Text = shown == total
                ? (total == 1 ? "1 object" : $"{total} objects")
                : $"{shown} of {total} objects";
        }

        // ── Query tab ───────────────────────────────────────────────────────

        private void ExecuteBtn_Click(object sender, RoutedEventArgs e) => RunCurrentQuery();

        /// <summary>Empties the editor and the results, and puts the caret back in the box.</summary>
        private void ClearQuery_Click(object sender, RoutedEventArgs e)
        {
            InputBox.Clear();
            StatusText.Visibility = Visibility.Collapsed;
            ResultGrid.ItemsSource = null;
            _lastResult = null;
            UpdateExportState();
            InputBox.Focus();
        }

        private void RunCurrentQuery()
        {
            string sql = InputBox.Text?.Trim();
            if (string.IsNullOrEmpty(sql))
            {
                return;
            }

            StatusText.Visibility = Visibility.Collapsed;
            ResultGrid.ItemsSource = null;
            _lastResult = null;
            UpdateExportState();

            if (string.IsNullOrEmpty(_connectionString))
            {
                ShowStatus("No connection available — the Object Explorer node did not expose connection info.", isError: true);
                return;
            }

            try
            {
                var stopwatch = Stopwatch.StartNew();
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();
                    using (var adapter = new SqlDataAdapter(sql, conn))
                    {
                        var table = new DataTable();
                        adapter.Fill(table);
                        stopwatch.Stop();

                        _lastResult = table;
                        ResultGrid.ItemsSource = table.DefaultView;
                        UpdateExportState();

                        string rows = table.Rows.Count == 1 ? "1 row" : $"{table.Rows.Count} rows";
                        ShowStatus($"{rows} returned in {stopwatch.ElapsedMilliseconds} ms.", isError: false);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, isError: true);
            }
        }

        // ── Result export ───────────────────────────────────────────────────

        private void UpdateExportState()
        {
            bool hasData = _lastResult != null && _lastResult.Columns.Count > 0;
            ExportCsvBtn.IsEnabled = hasData;
            CopyResultsBtn.IsEnabled = hasData;
        }

        private void CopyResults_Click(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null)
            {
                return;
            }

            try
            {
                Clipboard.SetText(TabularExporter.ToDelimited(_lastResult, "\t"));
                ShowStatus($"Copied {_lastResult.Rows.Count} row(s) to the clipboard.", isError: false);
            }
            catch (Exception ex)
            {
                ShowStatus("Copy failed: " + ex.Message, isError: true);
            }
        }

        private void ExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null)
            {
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV file (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "query-results.csv",
                AddExtension = true,
                DefaultExt = ".csv"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                string csv = TabularExporter.ToDelimited(_lastResult, ",");
                // UTF-8 with BOM so Excel opens non-ASCII data correctly.
                File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
                ShowStatus($"Exported {_lastResult.Rows.Count} row(s) to {dialog.FileName}", isError: false);
            }
            catch (Exception ex)
            {
                ShowStatus("Export failed: " + ex.Message, isError: true);
            }
        }

        private void ShowStatus(string message, bool isError)
        {
            StatusText.Text = message;
            StatusText.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(0xF4, 0x47, 0x47))
                : new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0xB0));
            StatusText.Visibility = Visibility.Visible;
        }

        // ── Full definition tab (sp_help) ───────────────────────────────────

        private async Task LoadFullDefinitionAsync()
        {
            var o = _fullDefTarget;
            if (o == null)
            {
                return;
            }

            FullDefTitle.Text = o.FullName;
            FullDefSubtitle.Text = o.TypeLabel;
            FullDefStack.Children.Clear();
            FullDefStack.Children.Add(MakeInfoText("Loading definition..."));

            if (string.IsNullOrEmpty(_connectionString))
            {
                ShowFullDefMessage("No connection available for this database.");
                return;
            }

            string sql = SqlScriptGenerator.ObjectInfo(o);
            try
            {
                var tables = await Task.Run(() =>
                {
                    var data = new DataSet();
                    using (var conn = new SqlConnection(_connectionString))
                    {
                        conn.Open();
                        using (var adapter = new SqlDataAdapter(sql, conn))
                        {
                            adapter.Fill(data);
                        }
                    }
                    return data.Tables;
                });

                BuildFullDefinition(tables, o);
            }
            catch (Exception ex)
            {
                ShowFullDefMessage("Could not load definition: " + ex.Message);
            }
        }

        private void BuildFullDefinition(DataTableCollection tables, DatabaseObject o)
        {
            FullDefStack.Children.Clear();

            if (tables == null || tables.Count == 0)
            {
                ShowFullDefMessage($"sp_help returned no information for {o.FullName}.");
                return;
            }

            for (int i = 0; i < tables.Count; i++)
            {
                var table = tables[i];
                FrameworkElement body = table.Rows.Count == 1
                    ? BuildKeyValue(table)
                    : BuildGrid(table);
                FullDefStack.Children.Add(BuildCard(InferSectionTitle(table, i), table.Rows.Count, body));
            }
        }

        /// <summary>Names an sp_help result set from its column signature.</summary>
        private static string InferSectionTitle(DataTable table, int index)
        {
            bool Has(string name) => table.Columns.Contains(name);

            if (Has("Column_name")) return "Columns";
            if (Has("index_name")) return "Indexes";
            if (Has("constraint_type")) return "Constraints";
            if (Has("Identity")) return "Identity";
            if (Has("RowGuidCol")) return "RowGuid column";
            if (Has("Data_located_on_filegroup")) return "Storage";
            if (Has("Parameter_name")) return "Parameters";
            if (Has("Name") && Has("Owner") && Has("Type")) return "Object";
            return index == 0 ? "Summary" : $"Section {index + 1}";
        }

        /// <summary>Single-row set → a vertical field: value list (nicer than a 1-row grid).</summary>
        private FrameworkElement BuildKeyValue(DataTable table)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            DataRow row = table.Rows[0];
            int r = 0;
            foreach (DataColumn column in table.Columns)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var label = new TextBlock { Text = column.ColumnName, Margin = new Thickness(0, 3, 20, 3) };
                label.SetResourceReference(TextBlock.ForegroundProperty, "T.TextMuted");
                Grid.SetRow(label, r);
                Grid.SetColumn(label, 0);

                string text = row[column]?.ToString().Trim();
                // A read-only borderless TextBox (not a TextBlock) so the value can
                // be selected and copied — WPF TextBlocks aren't selectable here.
                var value = new TextBox
                {
                    Text = string.IsNullOrEmpty(text) ? "—" : text,
                    IsReadOnly = true,
                    IsTabStop = false,
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 3, 0, 3),
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = new FontFamily("Consolas")
                };
                value.SetResourceReference(ForegroundProperty, "T.Text");
                Grid.SetRow(value, r);
                Grid.SetColumn(value, 1);

                grid.Children.Add(label);
                grid.Children.Add(value);
                r++;
            }
            return grid;
        }

        /// <summary>Multi-row set → a compact themed grid.</summary>
        private FrameworkElement BuildGrid(DataTable table)
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 460,
                BorderThickness = new Thickness(1),
                ItemsSource = table.DefaultView,
                // Per-cell selection + Ctrl+C / right-click copy of any cell.
                SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
                SelectionMode = DataGridSelectionMode.Extended,
                ClipboardCopyMode = DataGridClipboardCopyMode.ExcludeHeader,
                ColumnHeaderStyle = FindResource("HeaderStyle") as Style,
                CellStyle = FindResource("CellStyle") as Style
            };
            grid.SetResourceReference(BackgroundProperty, "T.Input");
            grid.SetResourceReference(ForegroundProperty, "T.Text");
            grid.SetResourceReference(BorderBrushProperty, "T.Border");
            grid.SetResourceReference(DataGrid.RowBackgroundProperty, "T.Input");
            grid.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "T.AltRow");
            grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "T.GridLine");

            var copyItem = new MenuItem { Header = "Copy", Command = System.Windows.Input.ApplicationCommands.Copy };
            copyItem.CommandTarget = grid;
            grid.ContextMenu = new ContextMenu();
            grid.ContextMenu.Items.Add(copyItem);

            return grid;
        }

        private Border BuildCard(string title, int rowCount, FrameworkElement body)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };

            var titleText = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "T.Accent");
            header.Children.Add(titleText);

            if (rowCount != 1)
            {
                var count = new TextBlock
                {
                    Text = $"  {rowCount} row{(rowCount == 1 ? "" : "s")}",
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center
                };
                count.SetResourceReference(TextBlock.ForegroundProperty, "T.TextMuted");
                header.Children.Add(count);
            }

            var panel = new StackPanel();
            panel.Children.Add(header);
            panel.Children.Add(body);

            var card = new Border
            {
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 12),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = panel
            };
            card.SetResourceReference(BackgroundProperty, "T.Input");
            card.SetResourceReference(BorderBrushProperty, "T.Border");
            return card;
        }

        private void ShowFullDefMessage(string message)
        {
            FullDefStack.Children.Clear();
            FullDefStack.Children.Add(MakeInfoText(message));
        }

        private TextBlock MakeInfoText(string message)
        {
            var text = new TextBlock { Text = message, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.ForegroundProperty, "T.TextMuted");
            return text;
        }

        // ── Header ──────────────────────────────────────────────────────────

        private void DockBtn_Click(object sender, RoutedEventArgs e) => DockAction?.Invoke();

        private void AboutBtn_Click(object sender, RoutedEventArgs e)
        {
            const string repoUrl = "https://github.com/nadjibnet/SSMS-Toolset.git";
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;

            var panel = new StackPanel { Margin = new Thickness(22) };

            TextBlock Line(string text, double size, FontWeight weight, string brushKey, double bottom)
            {
                var block = new TextBlock
                {
                    Text = text,
                    FontSize = size,
                    FontWeight = weight,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, bottom)
                };
                block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
                return block;
            }

            panel.Children.Add(Line("SSMS Toolset", 18, FontWeights.SemiBold, "T.Accent", 6));
            panel.Children.Add(Line($"Version {version.Major}.{version.Minor}.{version.Build}", 13, FontWeights.Normal, "T.Text", 2));
            panel.Children.Add(Line("by nadjibnet", 13, FontWeights.Normal, "T.TextMuted", 12));

            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(repoUrl))
            {
                NavigateUri = new Uri(repoUrl)
            };
            link.RequestNavigate += (s, args) => { OpenUrl(args.Uri.AbsoluteUri); args.Handled = true; };
            var linkBlock = new TextBlock { Margin = new Thickness(0, 0, 0, 12) };
            linkBlock.SetResourceReference(TextBlock.ForegroundProperty, "T.Accent");
            linkBlock.Inlines.Add(link);
            panel.Children.Add(linkBlock);

            panel.Children.Add(Line("If SSMS Toolset is useful to you, please ⭐ star the project on GitHub — it really helps!",
                13, FontWeights.Normal, "T.Text", 0));

            var window = new Window
            {
                Title = "About SSMS Toolset",
                Content = panel,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                MaxWidth = 460
            };
            ToolsetTheme.Apply(window, ToolsetSettings.Theme);
            window.SetResourceReference(BackgroundProperty, "T.Window");

            var owner = Window.GetWindow(this);
            if (owner != null)
            {
                window.Owner = owner;
            }

            window.ShowDialog();
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // No default browser / blocked — nothing more we can do here.
            }
        }
    }
}
