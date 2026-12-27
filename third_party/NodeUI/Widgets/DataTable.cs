#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    /// <summary>Column of a <see cref="DataTable"/>. Rows are the provider's objects.</summary>
    public sealed class DataTableColumn
    {
        public string Key;
        public Dynamic<string> Header;
        public Func<object, string> GetCell;
        public Func<object, string> GetDescription;
        public Func<object, string> GetState;
        public Func<object, bool> IsDisabled;

        /// <summary>Makes the column sortable by activating its header. Needs both sort description keys.</summary>
        public Func<object, object> SortKey;
        public string SortAscendingDescription;
        public string SortDescendingDescription;

        /// <summary>Makes data cells buttons; otherwise activating a cell activates its row.</summary>
        public Action<object> OnActivate;
    }

    public sealed class TableEvent : WidgetEvent
    {
        public object Row;
        public int RowIndex;
        public DataTableCell Cell;
        public DataTableColumn Column;
        public DataTableRow RowWidget;
        public InputEvent Input;
        public int Count;
        public string SortColumn;
        public bool Ascending;
    }

    public class DataTableRow : Container, IActivatable
    {
        public DataTableRow(DataTable table, object row, string id = null) : base(id, navigation: false)
        {
            Table = table;
            Row = row;
            Transparent = true;
            WrapAround = false;
            UseDirectionalEntry = false;
            if (row == null) return;
            foreach (var key in new[] { Key.Enter, Key.Space })
                Bind(new InputBinding
                {
                    Id = "Activate:" + key, Key = key, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                    Available = () => Table.HasRowActivationSubscribers, PassThrough = true,
                    Action = e => { if (Activate(e)) e.Prevent(); },
                });
        }

        public DataTable Table { get; }

        /// <summary>The row object; null for the header row.</summary>
        public object Row { get; }

        public override Widget GetDefaultChild()
        {
            if (LastFocusedChild == null && LastFocusedKey == null)
            {
                var cell = Children.OfType<DataTableCell>()
                    .FirstOrDefault(c => c.Column.Key == Table.LastFocusedColumnKey && !c.IsHidden());
                if (cell != null) return cell;
            }
            return base.GetDefaultChild();
        }

        public override Widget GetEntryChild(int direction) => GetDefaultChild();

        public bool Activate(InputEvent input = null)
        {
            if (Row == null || IsHidden() || !IsEnabled() || !Table.HasRowActivationSubscribers) return false;
            return Perform("Activation", () =>
            {
                Manager?.TypeToFind.ClearForAction();
                Table.EmitTableEvent(Table.OnRowActivation, new TableEvent { Row = Row, RowWidget = this, Input = input });
            }, input);
        }
    }

    public class DataTableCell : Widget, IActivatable
    {
        public DataTableCell(DataTable table, DataTableColumn column, int columnIndex, object row, int rowIndex, object rowKey, string id = null)
            : base(id)
        {
            Table = table;
            Column = column;
            ColumnIndex = columnIndex;
            Row = row;
            RowIndex = rowIndex;
            RowKey = rowKey;
            Role = "table_cell";
            Speech.Role = false;
            if (rowIndex > 0 && column.OnActivate != null)
            {
                Role = "button";
                Speech.Role = true;
            }
            if ((rowIndex == 0 && column.SortKey != null) || (rowIndex > 0 && column.OnActivate != null))
                foreach (var key in new[] { Key.Enter, Key.Space })
                    Bind(new InputBinding
                    {
                        Id = "Activate:" + key, Key = key, Phase = InputPhase.Press, AllowRepeat = false, Description = rowIndex == 0 ? "action.sort" : "action.activate",
                        Action = e => { if (Activate(e)) e.Prevent(); },
                    });
            Listen(OnFocus, e =>
            {
                if (e.When != EventWhen.Before || e.Direction != FocusDirection.Enter) return;
                Table.LastFocusedColumnKey = column.Key;
                var focusedRowKey = RowIndex == 0 ? Table : RowKey;
                if (!Equals(Table.LastFocusedRowKey, focusedRowKey))
                {
                    Table.LastFocusedRowKey = focusedRowKey;
                    Table.EmitTableEvent(Table.OnRowFocus, new TableEvent { Row = Row, RowIndex = RowIndex, Cell = this });
                }
                Table.EmitTableEvent(Table.OnCellFocus, new TableEvent { Row = Row, Column = column, Cell = this });
            });
        }

        public DataTable Table { get; }
        public DataTableColumn Column { get; }

        /// <summary>Zero-based column.</summary>
        public int ColumnIndex { get; }

        public object Row { get; }

        /// <summary>0 for the header row, then one-based data rows.</summary>
        public int RowIndex { get; }

        public object RowKey { get; }

        public override string GetLabel()
        {
            if (RowIndex > 0) return Column.GetCell(Row) ?? "";
            var label = Column.Header.Get() ?? "";
            if (Table.SortColumnKey == Column.Key)
                return Join(label, Host.T(Table.SortAscending ? Column.SortAscendingDescription : Column.SortDescendingDescription));
            if (Table.SortFeedbackColumnKey == Column.Key) return Join(label, Host.T("table.sort_natural"));
            return label;
        }

        public override string GetDescription()
        {
            if (RowIndex == 0) return Column.SortKey != null ? Host.T("table.sort_help") : "";
            return Column.GetDescription?.Invoke(Row) ?? "";
        }

        public override string GetState()
        {
            var explicitState = RowIndex > 0 ? Column.GetState?.Invoke(Row) ?? "" : "";
            return Join(base.GetState(), explicitState);
        }

        public override bool IsEnabled() =>
            base.IsEnabled() && (RowIndex == 0 || Column.IsDisabled == null || !Column.IsDisabled(Row));

        private static void AddUnique(List<string> parts, string text)
        {
            if (!string.IsNullOrEmpty(text) && !parts.Contains(text)) parts.Add(text);
        }

        /// <summary>Data cells speak their row label and column header only when those changed since the last cell.</summary>
        public override SpeechInfo GetInfo()
        {
            var info = base.GetInfo();
            if (RowIndex == 0)
            {
                info.Position = Host.T("table.header_position", ("column", ColumnIndex + 1), ("columns", Table.Columns.Count));
                return info;
            }
            bool force = !IsFocused || Table.LastSpokenRowKey == null || Table.LastSpokenColumnKey == null;
            var parts = new List<string>();
            if (force || !Equals(Table.LastSpokenRowKey, RowKey)) AddUnique(parts, Table.RowLabelGetter(Row));
            if (force || Table.LastSpokenColumnKey != Column.Key) AddUnique(parts, Column.Header.Get());
            AddUnique(parts, GetLabel());
            info.Label = string.Join("\n", parts);
            info.Position = Host.T("grid_position", ("row", SearchPosition?.Index ?? RowIndex), ("rows", SearchPosition?.Total ?? Table.RowCount), ("column", ColumnIndex + 1), ("columns", Table.Columns.Count));
            return info;
        }

        public override string BuildSpeech(IReadOnlyList<SpeechElement> elements = null)
        {
            var speech = base.BuildSpeech(elements);
            bool includesLabel = elements == null || elements.Count == 0 || elements.Contains(SpeechElement.Label);
            if (IsFocused && includesLabel)
            {
                Table.LastSpokenRowKey = RowIndex == 0 ? Table : RowKey;
                Table.LastSpokenColumnKey = Column.Key;
            }
            return speech;
        }

        public bool Activate(InputEvent input = null)
        {
            if (IsHidden() || !IsEnabled()) return false;
            if (RowIndex == 0) return Table.CycleSort(Column.Key);
            if (Column.OnActivate == null) return ((DataTableRow)Parent).Activate(input);
            return Perform("Activation", () =>
            {
                Manager?.TypeToFind.ClearForAction();
                Column.OnActivate(Row);
            }, input);
        }
    }

    /// <summary>
    /// Table rebuilt from a row provider, with a header row of sortable columns. Arrows move between cells,
    /// Home/End to the first or last data row, Shift+Home/End along the row, Ctrl+Home/End to the corners,
    /// Ctrl+Left/Right along the header.
    /// </summary>
    public class DataTable : CollectionContainer
    {
        private EventSource<TableEvent> _rowFocus, _cellFocus, _rebuilt, _sortChanged, _rowActivation;

        public DataTable(string id = null) : base(id, navigation: false)
        {
            TypeToFindEnabled = true;
            Role = "table";
            ChildExpansion = ExpansionMode.None;
            BindMove("Up", Key.UpArrow, false, false, -1, NavigateVertical);
            BindMove("Down", Key.DownArrow, false, false, 1, NavigateVertical);
            BindMove("Left", Key.LeftArrow, false, false, -1, NavigateHorizontal);
            BindMove("Right", Key.RightArrow, false, false, 1, NavigateHorizontal);
            BindMove("First", Key.Home, false, false, -1, NavigateDataEdge);
            BindMove("Last", Key.End, false, false, 1, NavigateDataEdge);
            BindMove("RowFirst", Key.Home, true, false, -1, NavigateRowEdge);
            BindMove("RowLast", Key.End, true, false, 1, NavigateRowEdge);
            BindMove("TableFirst", Key.Home, false, true, -1, NavigateTableEdge);
            BindMove("TableLast", Key.End, false, true, 1, NavigateTableEdge);
            BindMove("PreviousColumn", Key.LeftArrow, false, true, -1, NavigateHeaderColumn);
            BindMove("NextColumn", Key.RightArrow, false, true, 1, NavigateHeaderColumn);
            Listen(OnFocus, e =>
            {
                if (e.When != EventWhen.Before || e.Direction != FocusDirection.Enter) return;
                LastSpokenRowKey = null;
                LastSpokenColumnKey = null;
                LastFocusedRowKey = null;
            });
        }

        private void BindMove(string id, Key key, bool shift, bool ctrl, int direction, Func<int, bool> move) => Bind(new InputBinding
        {
            Id = id, Key = key, Shift = shift, Ctrl = ctrl,
            Description = "action.table." + id,
            // Header keys are not standard, so focus help includes them.
            Group = id.EndsWith("Column", StringComparison.Ordinal) ? null : InputBindingGroups.Navigation,
            Available = () => !id.EndsWith("Column", StringComparison.Ordinal) || FocusedCell() != null, PassThrough = true,
            Action = e => { if ((!shift && !ctrl && (key == Key.UpArrow || key == Key.DownArrow)
                && Manager?.TypeToFind.Navigate(this, direction) == true) || move(direction)) e.Prevent(); },
        });

        public IReadOnlyList<DataTableColumn> Columns { get; private set; } = new DataTableColumn[0];
        public Func<IEnumerable<object>> RowsProvider { get; set; }
        public Func<object, object> RowKeyGetter { get; set; }
        public Func<object, string> RowLabelGetter { get; set; }

        public string SortColumnKey { get; private set; }
        public bool SortAscending { get; private set; }
        internal string SortFeedbackColumnKey;
        internal string LastFocusedColumnKey;
        internal object LastFocusedRowKey;
        internal object LastSpokenRowKey;
        internal string LastSpokenColumnKey;

        public EventSource<TableEvent> OnRowFocus => Source(ref _rowFocus, "RowFocus");
        public EventSource<TableEvent> OnCellFocus => Source(ref _cellFocus, "CellFocus");
        public EventSource<TableEvent> OnRebuilt => Source(ref _rebuilt, "Rebuilt");
        public EventSource<TableEvent> OnSortChanged => Source(ref _sortChanged, "SortChanged");
        public EventSource<TableEvent> OnRowActivation => Source(ref _rowActivation, "RowActivation");

        internal bool HasRowActivationSubscribers => _rowActivation != null && _rowActivation.HasSubscribers;
        internal void EmitTableEvent(EventSource<TableEvent> source, TableEvent e) => Emit(source, e);

        public override int TotalItems => RowCount;
        protected internal override int RowOf(Widget target) =>
            target is DataTableCell cell && cell.Table == this ? cell.RowIndex - 1 : -1;
        protected override Widget PageTarget(int row) => CellAt(row + 1, FocusedCell()?.ColumnIndex ?? 0);

        public int RowCount => Math.Max(0, Children.Count - 1);
        public override IEnumerable<SearchCandidate> GetTypeToFindCandidates(bool includeTooltips)
        {
            if (TypeToFindCandidateProvider != null)
            {
                foreach (var candidate in base.GetTypeToFindCandidates(includeTooltips)) yield return candidate;
                yield break;
            }
            int column = 0;
            for (var node = Manager?.FocusedWidget; node != null && node != this; node = node.Parent)
                if (node is DataTableCell cell && cell.Table == this) { column = cell.ColumnIndex; break; }
            for (int row = 1; row <= RowCount; row++)
            {
                var target = GetCell(row, column);
                if (target == null || target.IsHidden()) continue;
                string label = RowLabelGetter?.Invoke(target.Row) ?? "";
                if (label.Length > 0) yield return new SearchCandidate(target, label, row);
            }
        }

        public void SetColumns(IEnumerable<DataTableColumn> columns)
        {
            var list = columns.ToList();
            if (list.Count == 0) throw new ArgumentException("Table columns required");
            var keys = new HashSet<string>();
            foreach (var column in list)
            {
                if (string.IsNullOrEmpty(column.Key) || !keys.Add(column.Key)) throw new ArgumentException("Table columns need unique keys");
                if (column.GetCell == null) throw new ArgumentException("Table cell getter required");
                if (!column.Header.IsSet) throw new ArgumentException("Table header required");
                if (column.SortKey != null && (!Host.Has(column.SortAscendingDescription) || !Host.Has(column.SortDescendingDescription)))
                    throw new ArgumentException("Localized sort descriptions required");
            }
            Columns = list;
        }

        public void SetDefaultSort(string columnKey, bool ascending)
        {
            SortColumnKey = columnKey;
            SortAscending = columnKey != null && ascending;
        }

        public int GetColumnIndex(string key)
        {
            for (int i = 0; i < Columns.Count; i++)
                if (Columns[i].Key == key) return i;
            return -1;
        }

        /// <summary>Row 0 is the header; data rows are one-based.</summary>
        public DataTableCell GetCell(int row, int column) =>
            row >= 0 && row < Children.Count && column >= 0 && column < Children[row].Children.Count
                ? (DataTableCell)Children[row].Children[column] : null;

        public DataTableCell GetHeader(int column) => GetCell(0, column);

        private DataTableCell FocusedCell() => Manager?.FocusedWidget is DataTableCell cell && cell.Table == this ? cell : null;

        public (object Row, object Key, int Index)? GetFocusedRow()
        {
            var cell = FocusedCell();
            if (cell == null || cell.RowIndex == 0) return null;
            return (cell.Row, cell.RowKey, cell.RowIndex);
        }

        public DataTableColumn GetFocusedColumn() => FocusedCell()?.Column;

        private static int CompareSortValues(object a, object b)
        {
            if (a is bool x && b is bool y) return x.CompareTo(y);
            if (a is IComparable comparable && a.GetType() == b.GetType()) return comparable.CompareTo(b);
            return string.CompareOrdinal(a.ToString(), b.ToString());
        }

        private List<object> SortRows(List<object> rows)
        {
            int index = GetColumnIndex(SortColumnKey);
            if (index < 0) return rows;
            var column = Columns[index];
            var decorated = rows.Select((row, i) => (Row: row, Index: i, Value: column.SortKey(row))).ToList();
            decorated.Sort((a, b) =>
            {
                if (Equals(a.Value, b.Value)) return a.Index.CompareTo(b.Index);
                if (a.Value == null) return 1;
                if (b.Value == null) return -1;
                int result = CompareSortValues(a.Value, b.Value);
                if (result == 0) return a.Index.CompareTo(b.Index);
                return SortAscending ? result : -result;
            });
            return decorated.Select(d => d.Row).ToList();
        }

        /// <summary>Recreates all rows from the provider, keeping focus on the same row and column.</summary>
        public void Rebuild()
        {
            if (Columns.Count == 0 || RowsProvider == null || RowKeyGetter == null || RowLabelGetter == null)
                throw new InvalidOperationException("Configure the table before rebuilding");
            var children = new List<Widget>();
            void MakeRow(object data, int index, object key)
            {
                var row = new DataTableRow(this, data)
                {
                    FocusKey = index > 0 ? $"{Id}:row:{key}" : $"{Id}:headers",
                };
                for (int columnIndex = 0; columnIndex < Columns.Count; columnIndex++)
                {
                    var column = Columns[columnIndex];
                    row.AddChild(new DataTableCell(this, column, columnIndex, data, index, key)
                    {
                        FocusKey = index == 0 ? $"{Id}:header:{column.Key}" : $"{Id}:row:{key}:{column.Key}",
                    });
                }
                children.Add(row);
            }
            MakeRow(null, 0, null);
            var rows = SortRows(RowsProvider().ToList());
            var keys = new HashSet<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                var key = RowKeyGetter(rows[i]);
                if (key == null || !keys.Add(key.ToString())) throw new InvalidOperationException("Table rows need unique keys");
                MakeRow(rows[i], i + 1, key);
            }
            DefaultIndex = rows.Count > 0 ? 1 : 0;
            ReplaceChildren(children);
            Emit(_rebuilt, new TableEvent { Count = rows.Count });
        }

        /// <summary>Header activation: descending, then ascending, then natural order.</summary>
        public bool CycleSort(string columnKey)
        {
            int index = GetColumnIndex(columnKey);
            if (index < 0 || Columns[index].SortKey == null || !Route("Sort", true, columnKey)) return false;
            SortFeedbackColumnKey = null;
            if (SortColumnKey != columnKey)
            {
                SortColumnKey = columnKey;
                SortAscending = false;
            }
            else if (!SortAscending)
            {
                SortAscending = true;
            }
            else
            {
                SortColumnKey = null;
                SortAscending = false;
                SortFeedbackColumnKey = columnKey;
            }
            Rebuild();
            if (Manager != null && HasFocus) Manager.Refocus();
            Manager?.TypeToFind.ClearForAction();
            Route("Sort", false, columnKey);
            Emit(OnSortChanged, new TableEvent { SortColumn = SortColumnKey, Ascending = SortAscending });
            return true;
        }

        private DataTableCell CellAt(int row, int column)
        {
            var cell = GetCell(row, column);
            return cell != null && !cell.IsHidden() ? cell : null;
        }

        private bool FocusCell(DataTableCell target, int direction)
        {
            return Manager.SetFocus(target, direction: direction);
        }

        private bool NavigateVertical(int direction)
        {
            var cell = FocusedCell();
            if (cell == null) return false;
            int first = 1 + FirstNavigationIndex;
            int next = cell.RowIndex == 0 && direction > 0 ? first : cell.RowIndex + direction;
            if (direction < 0 && cell.RowIndex == first) next = 0;
            for (int row = next; row >= 0 && row < Children.Count; row += direction)
            {
                var target = CellAt(row, cell.ColumnIndex);
                if (target != null) return FocusCell(target, direction);
            }
            return false;
        }

        /// <summary>
        /// Left/Right within a row. With WrapAround, stepping past an edge continues from the other edge. The scan
        /// makes at most one pass, skips hidden cells and never returns to the origin.
        /// </summary>
        private bool NavigateHorizontal(int direction)
        {
            var cell = FocusedCell();
            if (cell == null) return false;
            int count = Columns.Count;
            int column = cell.ColumnIndex;
            bool wrapped = false;
            for (int i = 0; i < count; i++)
            {
                column += direction;
                if (column < 0 || column >= count)
                {
                    if (!WrapAround) return false;
                    column = column < 0 ? count - 1 : 0;
                    wrapped = true;
                }
                var target = CellAt(cell.RowIndex, column);
                if (target == null || target == cell) continue;
                if (wrapped) EmitNavigationWrap(direction);
                return FocusCell(target, direction);
            }
            return false;
        }

        private bool NavigateRowEdge(int direction)
        {
            var cell = FocusedCell();
            if (cell == null) return false;
            for (int column = direction < 0 ? 0 : Columns.Count - 1; column >= 0 && column < Columns.Count; column -= direction)
            {
                var target = CellAt(cell.RowIndex, column);
                if (target == null) continue;
                return target != cell && FocusCell(target, direction);
            }
            return false;
        }

        private bool NavigateDataEdge(int direction)
        {
            var cell = FocusedCell();
            if (cell == null || RowCount == 0) return false;
            var target = CellAt(1 + (direction < 0 ? FirstNavigationIndex : LastNavigationIndex), cell.ColumnIndex);
            return target != null && target != cell && FocusCell(target, direction);
        }

        private bool NavigateTableEdge(int direction)
        {
            var cell = FocusedCell();
            if (cell == null) return false;
            var target = direction < 0 ? CellAt(0, 0) : CellAt(1 + LastNavigationIndex, Columns.Count - 1);
            return target != null && target != cell && FocusCell(target, direction);
        }

        private bool NavigateHeaderColumn(int direction)
        {
            var cell = FocusedCell();
            if (cell == null) return false;
            for (int column = cell.ColumnIndex + direction; column >= 0 && column < Columns.Count; column += direction)
            {
                var target = CellAt(0, column);
                if (target != null) return FocusCell(target, direction);
            }
            return false;
        }
    }
}
