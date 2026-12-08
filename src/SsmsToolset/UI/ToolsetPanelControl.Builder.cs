using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SsmsToolset.Data;

namespace SsmsToolset.UI
{
    /// <summary>
    /// The Builder tab: a visual SELECT designer in the spirit of the Visual Studio
    /// query designer. Tables are dropped on a diagram, foreign keys become joins,
    /// the grid picks columns/filters/sorting, and the generated SQL is delivered
    /// through the same path as the object actions.
    /// </summary>
    public partial class ToolsetPanelControl
    {
        private const double CardWidth = 200;

        private readonly SelectQuery _query = new SelectQuery();

        /// <summary>Grid rows, mirroring <see cref="SelectQuery.Columns"/>.</summary>
        private readonly ObservableCollection<BuilderColumn> _builderRows = new ObservableCollection<BuilderColumn>();

        /// <summary>Every foreign key of the database, loaded once on first use.</summary>
        private List<ForeignKeyRelation> _foreignKeys;

        private readonly Dictionary<BuilderTable, Border> _cards = new Dictionary<BuilderTable, Border>();

        /// <summary>Column check boxes, so removing a grid row can untick the card.</summary>
        private readonly Dictionary<string, CheckBox> _cardChecks = new Dictionary<string, CheckBox>();

        private BuilderTable _dragTable;
        private Point _dragOffset;
        private bool _builderReady;

        /// <summary>Every table/view that can be added; the picker filters this list.</summary>
        private List<DatabaseObject> _builderTableSource = new List<DatabaseObject>();

        /// <summary>Restarted on each keystroke; filters the picker once typing pauses.</summary>
        private DispatcherTimer _builderFilterDebounce;

        /// <summary>Guards the text changes the filter itself makes.</summary>
        private bool _suppressBuilderFilter;

        /// <summary>True while the last key was Backspace/Delete, so nothing is auto-completed.</summary>
        private bool _builderDeleting;

        /// <summary>Best-ranked match for what is typed; Enter commits it.</summary>
        private DatabaseObject _builderTopMatch;

        private void InitializeBuilder()
        {
            BuilderGrid.ItemsSource = _builderRows;
            BuilderTableCombo.DisplayMemberPath = "FullName";
            JoinLeftTable.DisplayMemberPath = "Alias";
            JoinRightTable.DisplayMemberPath = "Alias";

            // Filtering a few thousand names on every keystroke would stutter, so it
            // runs 250 ms after typing stops — the same idea as the Objects search box.
            _builderFilterDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _builderFilterDebounce.Tick += (s, e) =>
            {
                _builderFilterDebounce.Stop();
                ApplyBuilderTableFilter();
            };

            BuilderTableCombo.AddHandler(
                TextBoxBase.TextChangedEvent, new TextChangedEventHandler(BuilderTableCombo_TextChanged));
            BuilderTableCombo.PreviewKeyDown += BuilderTableCombo_PreviewKeyDown;

            BuilderCanvas.MouseMove += BuilderCanvas_MouseMove;
            BuilderCanvas.MouseLeftButtonUp += BuilderCanvas_MouseUp;

            _builderReady = true;
            RefreshBuilderSql();
        }

        /// <summary>Feeds the table picker from the loaded inventory (tables and views).</summary>
        private void PopulateBuilderTables()
        {
            if (!_builderReady)
            {
                return;
            }

            _builderTableSource = _inventory.Where(o => o.IsTabular).ToList();

            string typed = (BuilderTableCombo.Text ?? string.Empty).Trim();
            if (typed.Length > 0)
            {
                ApplyBuilderTableFilter();
                return;
            }

            _suppressBuilderFilter = true;
            try
            {
                object selected = BuilderTableCombo.SelectedItem;
                BuilderTableCombo.ItemsSource = _builderTableSource;
                BuilderTableCombo.SelectedItem = selected;
            }
            finally
            {
                _suppressBuilderFilter = false;
            }
        }

        // ── Table picker: substring match, inline completion, debounced ─────

        private void BuilderTableCombo_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            _builderDeleting = e.Key == Key.Back || e.Key == Key.Delete;

            if (e.Key != Key.Enter)
            {
                return;
            }

            // First Enter commits the best match (the name completes in the box),
            // a second Enter on the resolved name adds the table.
            if (SelectedBuilderTable() == null && _builderTopMatch != null)
            {
                _builderFilterDebounce.Stop();
                CommitBuilderTable(_builderTopMatch);
                e.Handled = true;
                return;
            }

            if (SelectedBuilderTable() != null)
            {
                BuilderTableCombo.IsDropDownOpen = false;
                BuilderAddTable_Click(sender, e);
                e.Handled = true;
            }
        }

        /// <summary>Selects one table in the picker and writes its full name into the box.</summary>
        private void CommitBuilderTable(DatabaseObject table)
        {
            _suppressBuilderFilter = true;
            try
            {
                if (!(BuilderTableCombo.ItemsSource is IEnumerable<DatabaseObject> items) || !items.Contains(table))
                {
                    BuilderTableCombo.ItemsSource = new List<DatabaseObject> { table };
                }

                BuilderTableCombo.SelectedItem = table;
                BuilderTableCombo.IsDropDownOpen = false;
                SetPickerText(table.FullName, table.FullName.Length);
            }
            finally
            {
                _suppressBuilderFilter = false;
            }
        }

        private void BuilderTableCombo_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressBuilderFilter || !_builderReady)
            {
                return;
            }

            _builderFilterDebounce.Stop();
            _builderFilterDebounce.Start();
        }

        /// <summary>
        /// Shows every table whose name contains what was typed — prefix matches first
        /// — opens the drop-down while there is a choice to make, completes the rest of
        /// the name inline (the added part stays selected, so typing on replaces it),
        /// and picks the item outright once a single one is left.
        /// </summary>
        private void ApplyBuilderTableFilter()
        {
            string typed = (BuilderTableCombo.Text ?? string.Empty).Trim();

            _suppressBuilderFilter = true;
            try
            {
                if (typed.Length == 0)
                {
                    BuilderTableCombo.ItemsSource = _builderTableSource;
                    BuilderTableCombo.SelectedItem = null;
                    BuilderTableCombo.IsDropDownOpen = false;
                    return;
                }

                // Rank: the table name starting with what was typed beats the
                // qualified name starting with it, which beats a match in the middle.
                List<DatabaseObject> matches = _builderTableSource
                    .Where(o => o.FullName.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(o => o.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0
                                : o.FullName.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
                    .ThenBy(o => o.FullName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _builderTopMatch = matches.FirstOrDefault();

                // Re-assigning ItemsSource clears the editable text, so it is restored below.
                BuilderTableCombo.ItemsSource = matches;
                BuilderTableCombo.SelectedItem = null;

                if (matches.Count == 0)
                {
                    BuilderTableCombo.IsDropDownOpen = false;
                    SetPickerText(typed, typed.Length);
                    return;
                }

                if (matches.Count == 1)
                {
                    // Only one candidate left: take it, and keep the completed part
                    // selected so another keystroke still replaces it.
                    BuilderTableCombo.SelectedItem = matches[0];
                    BuilderTableCombo.IsDropDownOpen = false;
                    SetPickerText(matches[0].FullName, typed.Length);
                    return;
                }

                BuilderTableCombo.IsDropDownOpen = true;

                DatabaseObject first = matches[0];
                bool canComplete = !_builderDeleting
                    && first.FullName.StartsWith(typed, StringComparison.OrdinalIgnoreCase);

                // Keep the user's own casing for the part they typed.
                SetPickerText(
                    canComplete ? typed + first.FullName.Substring(typed.Length) : typed,
                    typed.Length);
            }
            finally
            {
                _suppressBuilderFilter = false;
            }
        }

        /// <summary>
        /// Writes the picker text and selects everything after <paramref name="caret"/>,
        /// which is the completed tail when there is one.
        /// </summary>
        private void SetPickerText(string text, int caret)
        {
            TextBox box = BuilderPickerTextBox();
            if (box == null)
            {
                BuilderTableCombo.Text = text;
                return;
            }

            box.Text = text;
            box.Select(Math.Min(caret, text.Length), Math.Max(0, text.Length - caret));
        }

        private TextBox BuilderPickerTextBox()
        {
            BuilderTableCombo.ApplyTemplate();
            return BuilderTableCombo.Template?.FindName("PART_EditableTextBox", BuilderTableCombo) as TextBox;
        }

        // ── Tables ──────────────────────────────────────────────────────────

        private async void BuilderAddTable_Click(object sender, RoutedEventArgs e)
        {
            DatabaseObject source = SelectedBuilderTable();
            if (source == null)
            {
                BuilderStatus.Text = "Pick a table or view first.";
                return;
            }

            BuilderStatus.Text = "Loading " + source.FullName + "...";
            try
            {
                string connectionString = _connectionString;
                int objectId = source.ObjectId;

                List<ColumnToken> columns = await Task.Run(
                    () => SchemaMetadataService.LoadColumns(connectionString, objectId));

                if (_foreignKeys == null)
                {
                    _foreignKeys = await Task.Run(
                        () => SchemaMetadataService.LoadForeignKeys(connectionString));
                }

                var table = new BuilderTable(source, _query.NextAlias(source.Name)) { Columns = columns };
                PlaceCard(table);
                _query.Tables.Add(table);

                int added = AddForeignKeyJoins(table);
                RenderDiagram();
                RefreshBuilderSql();

                BuilderStatus.Text = added > 0
                    ? $"Added {source.FullName} with {added} join(s) from foreign keys."
                    : $"Added {source.FullName}.";
            }
            catch (Exception ex)
            {
                BuilderStatus.Text = "Could not add the table: " + ex.Message;
            }
        }

        /// <summary>The combo selection, or the typed text matched against the inventory.</summary>
        private DatabaseObject SelectedBuilderTable()
        {
            if (BuilderTableCombo.SelectedItem is DatabaseObject selected)
            {
                return selected;
            }

            string text = (BuilderTableCombo.Text ?? string.Empty).Trim();
            return text.Length == 0
                ? null
                : _inventory.FirstOrDefault(
                    o => o.IsTabular && string.Equals(o.FullName, text, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Lays a new card out in a free slot of the diagram grid.</summary>
        private void PlaceCard(BuilderTable table)
        {
            int index = _query.Tables.Count;
            table.X = 16 + (index % 4) * (CardWidth + 40);
            table.Y = 16 + (index / 4) * 220;
        }

        /// <summary>
        /// Adds a join for every foreign key between the new table and a table already
        /// on the diagram. Returns how many were created.
        /// </summary>
        private int AddForeignKeyJoins(BuilderTable table)
        {
            if (_foreignKeys == null)
            {
                return 0;
            }

            int added = 0;

            foreach (BuilderTable other in _query.Tables)
            {
                if (other == table)
                {
                    continue;
                }

                foreach (ForeignKeyRelation fk in _foreignKeys)
                {
                    BuilderTable parent = null;
                    BuilderTable referenced = null;

                    if (fk.ParentObjectId == table.Source.ObjectId && fk.ReferencedObjectId == other.Source.ObjectId)
                    {
                        parent = table;
                        referenced = other;
                    }
                    else if (fk.ParentObjectId == other.Source.ObjectId && fk.ReferencedObjectId == table.Source.ObjectId)
                    {
                        parent = other;
                        referenced = table;
                    }

                    if (parent == null)
                    {
                        continue;
                    }

                    // Same key already drawn between these two cards: skip it.
                    if (_query.Joins.Any(j => j.ForeignKeyName == fk.Name && j.Connects(parent, referenced)))
                    {
                        continue;
                    }

                    var join = new BuilderJoin
                    {
                        Left = parent,
                        Right = referenced,
                        Kind = JoinKind.Inner,
                        ForeignKeyName = fk.Name
                    };

                    foreach (ForeignKeyColumnPair pair in fk.Columns)
                    {
                        join.Columns.Add(new JoinColumnPair
                        {
                            LeftColumn = pair.ParentColumn,
                            RightColumn = pair.ReferencedColumn
                        });
                    }

                    _query.Joins.Add(join);
                    added++;
                }
            }

            return added;
        }

        private void RemoveTable(BuilderTable table)
        {
            _query.Joins.RemoveAll(j => j.Left == table || j.Right == table);

            foreach (BuilderColumn row in _query.Columns.Where(c => c.Table == table).ToList())
            {
                RemoveRow(row, untickCard: false);
            }

            _query.Tables.Remove(table);
            RenderDiagram();
            RefreshBuilderSql();
        }

        // ── Diagram ─────────────────────────────────────────────────────────

        private void RenderDiagram()
        {
            BuilderCanvas.Children.Clear();
            _cards.Clear();
            _cardChecks.Clear();

            foreach (BuilderTable table in _query.Tables)
            {
                Border card = BuildCard(table);
                Canvas.SetLeft(card, table.X);
                Canvas.SetTop(card, table.Y);
                BuilderCanvas.Children.Add(card);
                _cards[table] = card;
            }

            RenderJoinLines();
        }

        private Border BuildCard(BuilderTable table)
        {
            var header = new DockPanel { LastChildFill = true };

            var remove = new Button
            {
                Content = "✕",
                FontSize = 11,
                Padding = new Thickness(4, 0, 4, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Remove this table"
            };
            remove.SetResourceReference(ForegroundProperty, "T.BadgeFg");
            remove.Click += (s, e) => RemoveTable(table);
            DockPanel.SetDock(remove, Dock.Right);
            header.Children.Add(remove);

            var title = new TextBlock
            {
                Text = table.FullName + "  (" + table.Alias + ")",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = table.FullName
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "T.BadgeFg");
            header.Children.Add(title);

            var headerBorder = new Border
            {
                Padding = new Thickness(6, 3, 4, 3),
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                Cursor = Cursors.SizeAll,
                Child = header
            };
            headerBorder.SetResourceReference(Border.BackgroundProperty, "T.BadgeBg");
            headerBorder.MouseLeftButtonDown += (s, e) => StartDrag(table, e);

            var columns = new StackPanel { Margin = new Thickness(6, 4, 6, 6) };
            foreach (ColumnToken column in table.Columns)
            {
                columns.Children.Add(BuildColumnCheck(table, column));
            }

            var scroll = new ScrollViewer
            {
                MaxHeight = 150,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = columns
            };

            var body = new StackPanel();
            body.Children.Add(headerBorder);
            body.Children.Add(BuildColumnFilterBox(columns, scroll));
            body.Children.Add(scroll);

            var card = new Border
            {
                Width = CardWidth,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = body
            };
            card.SetResourceReference(Border.BackgroundProperty, "T.Card");
            card.SetResourceReference(Border.BorderBrushProperty, "T.Border");

            return card;
        }

        /// <summary>
        /// The little filter box under a card's title: typing in it hides the columns
        /// of that card whose name does not contain the text. Purely visual — a column
        /// hidden by the filter keeps its tick and stays in the query.
        /// </summary>
        private TextBox BuildColumnFilterBox(Panel columns, ScrollViewer scroll)
        {
            var box = new TextBox
            {
                Margin = new Thickness(6, 4, 6, 0),
                Padding = new Thickness(4, 1, 4, 1),
                FontSize = 11,
                ToolTip = "Filter the columns of this table"
            };
            box.SetResourceReference(BackgroundProperty, "T.Input");
            box.SetResourceReference(ForegroundProperty, "T.Text");
            box.SetResourceReference(Border.BorderBrushProperty, "T.Border");

            // The box lives inside the draggable card, so a click must land in it
            // instead of starting a drag.
            box.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!box.IsKeyboardFocusWithin)
                {
                    box.Focus();
                    e.Handled = true;
                }
            };

            box.TextChanged += (s, e) =>
            {
                string term = (box.Text ?? string.Empty).Trim();
                int shown = 0;

                foreach (UIElement child in columns.Children)
                {
                    if (!(child is CheckBox check))
                    {
                        continue;
                    }

                    bool visible = term.Length == 0
                        || (check.Content as string ?? string.Empty)
                            .IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

                    check.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    if (visible)
                    {
                        shown++;
                    }
                }

                // Keep the list from collapsing to nothing while the user types.
                scroll.MinHeight = shown == 0 ? 18 : 0;
            };

            return box;
        }

        private CheckBox BuildColumnCheck(BuilderTable table, ColumnToken column)
        {
            string marker = string.Empty;
            if (column.IsPrimaryKey) marker += "  [pk]";
            if (column.IsForeignKey) marker += "  [fk]";

            var check = new CheckBox
            {
                Content = column.Name + marker,
                FontSize = 12,
                Margin = new Thickness(0, 1, 0, 1),
                IsChecked = _query.Columns.Any(c => c.Table == table && c.Column == column.Name)
            };
            check.SetResourceReference(ForegroundProperty, "T.Text");

            check.Checked += (s, e) => AddRow(table, column.Name);
            check.Unchecked += (s, e) =>
            {
                BuilderColumn row = _query.Columns.FirstOrDefault(c => c.Table == table && c.Column == column.Name);
                if (row != null)
                {
                    RemoveRow(row, untickCard: false);
                }
            };

            _cardChecks[CheckKey(table, column.Name)] = check;
            return check;
        }

        private static string CheckKey(BuilderTable table, string column) => table.Alias + "." + column;

        private void RenderJoinLines()
        {
            foreach (BuilderJoin join in _query.Joins)
            {
                if (!_cards.ContainsKey(join.Left) || !_cards.ContainsKey(join.Right))
                {
                    continue;
                }

                // Connect the facing edges of the two cards.
                bool leftIsLeftmost = join.Left.X <= join.Right.X;
                double x1 = join.Left.X + (leftIsLeftmost ? CardWidth : 0);
                double x2 = join.Right.X + (leftIsLeftmost ? 0 : CardWidth);
                double y1 = join.Left.Y + 14;
                double y2 = join.Right.Y + 14;

                var line = new Line
                {
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    StrokeThickness = 1.5,
                    SnapsToDevicePixels = true
                };
                line.SetResourceReference(Shape.StrokeProperty, "T.Accent");
                BuilderCanvas.Children.Add(line);

                var text = new TextBlock { Text = JoinLabel(join), FontSize = 10 };
                text.SetResourceReference(TextBlock.ForegroundProperty, "T.Accent");

                var label = new Border
                {
                    Padding = new Thickness(4, 1, 4, 1),
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = JoinTooltip(join),
                    Child = text
                };
                label.SetResourceReference(Border.BackgroundProperty, "T.Card");
                label.SetResourceReference(Border.BorderBrushProperty, "T.Border");

                label.ContextMenu = BuildJoinMenu(join);
                label.MouseLeftButtonDown += (s, e) =>
                {
                    label.ContextMenu.PlacementTarget = label;
                    label.ContextMenu.IsOpen = true;
                };

                Canvas.SetLeft(label, ((x1 + x2) / 2) - 20);
                Canvas.SetTop(label, ((y1 + y2) / 2) - 9);
                BuilderCanvas.Children.Add(label);
            }
        }

        private static string JoinLabel(BuilderJoin join)
        {
            switch (join.Kind)
            {
                case JoinKind.Left: return "LEFT";
                case JoinKind.Right: return "RIGHT";
                case JoinKind.Full: return "FULL";
                default: return "INNER";
            }
        }

        private static string JoinTooltip(BuilderJoin join)
        {
            string pairs = string.Join(", ", join.Columns.Select(
                p => join.Left.Alias + "." + p.LeftColumn + " = " + join.Right.Alias + "." + p.RightColumn));

            return (join.ForeignKeyName ?? "manual join") + Environment.NewLine + pairs
                + Environment.NewLine + "Click to change the join type.";
        }

        private ContextMenu BuildJoinMenu(BuilderJoin join)
        {
            var menu = new ContextMenu();

            foreach (JoinKind kind in new[] { JoinKind.Inner, JoinKind.Left, JoinKind.Right, JoinKind.Full })
            {
                JoinKind captured = kind;
                var item = new MenuItem
                {
                    Header = kind.ToString().ToUpperInvariant() + " JOIN",
                    IsCheckable = true,
                    IsChecked = join.Kind == kind
                };
                item.Click += (s, e) =>
                {
                    join.Kind = captured;
                    RenderDiagram();
                    RefreshBuilderSql();
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new Separator());

            var remove = new MenuItem { Header = "Remove this join" };
            remove.Click += (s, e) =>
            {
                _query.Joins.Remove(join);
                RenderDiagram();
                RefreshBuilderSql();
            };
            menu.Items.Add(remove);

            return menu;
        }

        // ── Dragging cards ──────────────────────────────────────────────────

        private void StartDrag(BuilderTable table, MouseButtonEventArgs e)
        {
            _dragTable = table;
            Point position = e.GetPosition(BuilderCanvas);
            _dragOffset = new Point(position.X - table.X, position.Y - table.Y);
            BuilderCanvas.CaptureMouse();
        }

        private void BuilderCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragTable == null || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point position = e.GetPosition(BuilderCanvas);
            _dragTable.X = Math.Max(0, position.X - _dragOffset.X);
            _dragTable.Y = Math.Max(0, position.Y - _dragOffset.Y);

            if (_cards.TryGetValue(_dragTable, out Border card))
            {
                Canvas.SetLeft(card, _dragTable.X);
                Canvas.SetTop(card, _dragTable.Y);
            }

            RedrawLinesOnly();
        }

        private void BuilderCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _dragTable = null;
            BuilderCanvas.ReleaseMouseCapture();
        }

        /// <summary>Keeps the cards in place and redraws only the join lines and labels.</summary>
        private void RedrawLinesOnly()
        {
            var cards = new HashSet<UIElement>(_cards.Values);
            List<UIElement> stale = BuilderCanvas.Children.Cast<UIElement>().Where(c => !cards.Contains(c)).ToList();

            foreach (UIElement element in stale)
            {
                BuilderCanvas.Children.Remove(element);
            }

            RenderJoinLines();
        }

        // ── Grid rows ───────────────────────────────────────────────────────

        private void AddRow(BuilderTable table, string column)
        {
            if (_query.Columns.Any(c => c.Table == table && c.Column == column))
            {
                return;
            }

            var row = new BuilderColumn(table, column);
            row.PropertyChanged += BuilderRow_PropertyChanged;
            _query.Columns.Add(row);
            _builderRows.Add(row);
            RefreshBuilderSql();
        }

        private void RemoveRow(BuilderColumn row, bool untickCard)
        {
            row.PropertyChanged -= BuilderRow_PropertyChanged;
            _query.Columns.Remove(row);
            _builderRows.Remove(row);

            if (untickCard && _cardChecks.TryGetValue(CheckKey(row.Table, row.Column), out CheckBox check))
            {
                check.IsChecked = false;
            }

            RefreshBuilderSql();
        }

        private void BuilderRow_PropertyChanged(object sender, PropertyChangedEventArgs e) => RefreshBuilderSql();

        private void BuilderRemoveColumn_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BuilderColumn row)
            {
                RemoveRow(row, untickCard: true);
            }
        }

        // ── Manual joins ────────────────────────────────────────────────────

        private void BuilderAddJoinToggle_Click(object sender, RoutedEventArgs e)
        {
            bool show = BuilderJoinEditor.Visibility != Visibility.Visible;
            BuilderJoinEditor.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

            if (!show)
            {
                return;
            }

            JoinLeftTable.ItemsSource = _query.Tables.ToList();
            JoinRightTable.ItemsSource = _query.Tables.ToList();
            JoinLeftColumn.ItemsSource = null;
            JoinRightColumn.ItemsSource = null;
        }

        private void JoinTable_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ReferenceEquals(sender, JoinLeftTable) && JoinLeftTable.SelectedItem is BuilderTable left)
            {
                JoinLeftColumn.ItemsSource = left.Columns.Select(c => c.Name).ToList();
            }
            else if (ReferenceEquals(sender, JoinRightTable) && JoinRightTable.SelectedItem is BuilderTable right)
            {
                JoinRightColumn.ItemsSource = right.Columns.Select(c => c.Name).ToList();
            }
        }

        private void BuilderAddJoin_Click(object sender, RoutedEventArgs e)
        {
            var left = JoinLeftTable.SelectedItem as BuilderTable;
            var right = JoinRightTable.SelectedItem as BuilderTable;
            string leftColumn = JoinLeftColumn.SelectedItem as string;
            string rightColumn = JoinRightColumn.SelectedItem as string;

            if (left == null || right == null || leftColumn == null || rightColumn == null)
            {
                BuilderStatus.Text = "Pick both tables and both columns for the join.";
                return;
            }

            if (left == right)
            {
                BuilderStatus.Text = "Add the table twice to join it to itself.";
                return;
            }

            var join = new BuilderJoin { Left = left, Right = right, Kind = SelectedJoinKind() };
            join.Columns.Add(new JoinColumnPair { LeftColumn = leftColumn, RightColumn = rightColumn });
            _query.Joins.Add(join);

            BuilderJoinEditor.Visibility = Visibility.Collapsed;
            RenderDiagram();
            RefreshBuilderSql();
            BuilderStatus.Text = "Join added.";
        }

        private JoinKind SelectedJoinKind()
        {
            string selected = (JoinKindCombo.SelectedItem as ComboBoxItem)?.Content as string;
            switch (selected)
            {
                case "LEFT": return JoinKind.Left;
                case "RIGHT": return JoinKind.Right;
                case "FULL": return JoinKind.Full;
                default: return JoinKind.Inner;
            }
        }

        // ── SQL pane and delivery ───────────────────────────────────────────

        private void BuilderOption_Changed(object sender, RoutedEventArgs e) => RefreshBuilderSql();

        private void BuilderTop_TextChanged(object sender, TextChangedEventArgs e) => RefreshBuilderSql();

        private void RefreshBuilderSql()
        {
            if (!_builderReady)
            {
                return;
            }

            _query.Distinct = BuilderDistinct.IsChecked == true;
            _query.Top = int.TryParse((BuilderTop.Text ?? string.Empty).Trim(), out int top) && top > 0 ? top : 0;

            BuilderSql.Text = SelectQueryBuilder.Build(_query);
        }

        private void BuilderOpen_Click(object sender, RoutedEventArgs e)
        {
            if (!BuilderHasQuery())
            {
                return;
            }

            // Same delivery as Select Top 100, without executing it.
            DeliverSql(BuilderSql.Text, executeInToolset: false);
        }

        private void BuilderRun_Click(object sender, RoutedEventArgs e)
        {
            if (!BuilderHasQuery())
            {
                return;
            }

            MainTabs.SelectedItem = QueryTab;
            InputBox.Text = BuilderSql.Text;
            RunCurrentQuery();
        }

        private void BuilderCopy_Click(object sender, RoutedEventArgs e)
        {
            if (!BuilderHasQuery())
            {
                return;
            }

            try
            {
                Clipboard.SetText(BuilderSql.Text);
                BuilderStatus.Text = "SQL copied.";
            }
            catch (Exception ex)
            {
                BuilderStatus.Text = "Could not copy: " + ex.Message;
            }
        }

        private bool BuilderHasQuery()
        {
            if (_query.IsEmpty)
            {
                BuilderStatus.Text = "Add a table to the diagram first.";
                return false;
            }

            return true;
        }

        private void BuilderClear_Click(object sender, RoutedEventArgs e)
        {
            foreach (BuilderColumn row in _query.Columns)
            {
                row.PropertyChanged -= BuilderRow_PropertyChanged;
            }

            _query.Clear();
            _builderRows.Clear();
            BuilderJoinEditor.Visibility = Visibility.Collapsed;
            RenderDiagram();
            RefreshBuilderSql();
            BuilderStatus.Text = string.Empty;
        }
    }
}
