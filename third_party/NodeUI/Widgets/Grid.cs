#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    /// <summary>
    /// Two-dimensional layout of cells in columns. A column can hold several side-by-side tiers. Arrows move
    /// between cells, Home/End within the tier, Ctrl+Home/End to the grid corners, Ctrl+Left/Right by column.
    /// Rows and columns are zero-based in the API and spoken one-based.
    /// </summary>
    public class Grid : CollectionContainer, ICellPositionProvider
    {
        private readonly List<(Container Widget, List<Container> Tiers)> _columns = new List<(Container, List<Container>)>();

        public Grid(string id = null) : base(id, navigation: false)
        {
            TypeToFindEnabled = true;
            Role = "grid";
            ChildExpansion = ExpansionMode.None;
            WrapAround = false;
            BindMove("Up", Key.UpArrow, false, "action.up", () => Manager?.TypeToFind.Navigate(this, -1) == true || NavigateVertical(-1));
            BindMove("Down", Key.DownArrow, false, "action.down", () => Manager?.TypeToFind.Navigate(this, 1) == true || NavigateVertical(1));
            BindMove("Left", Key.LeftArrow, false, "action.left", () => NavigateHorizontal(-1));
            BindMove("Right", Key.RightArrow, false, "action.right", () => NavigateHorizontal(1));
            BindMove("First", Key.Home, false, "action.first_item", () => NavigateTierEdge(-1));
            BindMove("Last", Key.End, false, "action.last_item", () => NavigateTierEdge(1));
            BindMove("FirstGrid", Key.Home, true, "action.grid_first", () => NavigateGridEdge(-1));
            BindMove("LastGrid", Key.End, true, "action.grid_last", () => NavigateGridEdge(1));
            BindMove("PreviousColumn", Key.LeftArrow, true, "action.previous_column", () => NavigateColumn(-1));
            BindMove("NextColumn", Key.RightArrow, true, "action.next_column", () => NavigateColumn(1));
        }

        private void BindMove(string id, Key key, bool ctrl, string description, Func<bool> move) => Bind(new InputBinding
        {
            Id = id, Key = key, Ctrl = ctrl, Description = description, Group = InputBindingGroups.Navigation,
            Action = e => { if (move()) e.Prevent(); },
        });

        public int ColumnCount => _columns.Count;
        public override IEnumerable<SearchCandidate> GetTypeToFindCandidates(bool includeTooltips)
        {
            if (TypeToFindCandidateProvider != null)
            {
                foreach (var candidate in base.GetTypeToFindCandidates(includeTooltips)) yield return candidate;
                yield break;
            }
            int index = 1;
            foreach (var tier in AllTiers())
                foreach (var cell in tier.Children)
                {
                    if (cell.IsHidden()) continue;
                    string label = cell.GetLabel();
                    if (label.Length > 0) yield return new SearchCandidate(cell, label, index++, includeTooltips ? cell.GetDescription() : "");
                }
        }
        public override int TotalItems => RowCount;
        protected internal override int RowOf(Widget target)
        {
            var tiers = AllTiers();
            for (var w = target; w != null && w != this; w = w.Parent)
                if (w.Parent is Container tier && tiers.Contains(tier)) return w.IndexInParent;
            return -1;
        }

        protected override Widget PageTarget(int row)
        {
            var preferred = FocusedCell().Tier;
            foreach (var tier in AllTiers().OrderByDescending(t => t == preferred))
                if (row < tier.Children.Count && !tier.Children[row].IsHidden()) return tier.Children[row];
            return null;
        }

        public int RowCount => AllTiers().Select(t => t.Children.Count).DefaultIfEmpty(0).Max();

        public Container AddColumn(Dynamic<string> header = default, Dynamic<bool> hidden = default, int width = 1)
        {
            int index = _columns.Count;
            var column = new Container($"{Id}:column:{index + 1}", navigation: false)
            {
                Label = header,
                Hidden = hidden,
                WrapAround = false,
            };
            column.Speech.Role = false;
            column.Speech.Position = false;
            var tiers = new List<Container>();
            for (int i = 0; i < width; i++)
            {
                var tier = new Container($"{column.Id}:tier:{i + 1}", navigation: false)
                {
                    WrapAround = false,
                    Transparent = true,
                    UseDirectionalEntry = false,
                };
                tiers.Add(tier);
                column.AddChild(tier);
            }
            _columns.Add((column, tiers));
            AddChild(column);
            return column;
        }

        public Container GetColumnWidget(int index) => index >= 0 && index < _columns.Count ? _columns[index].Widget : null;

        public Container GetTier(int column, int tier = 0) =>
            column >= 0 && column < _columns.Count && tier >= 0 && tier < _columns[column].Tiers.Count ? _columns[column].Tiers[tier] : null;

        public int AddItem(int column, int tier, Widget widget)
        {
            var target = GetTier(column, tier) ?? throw new ArgumentOutOfRangeException(nameof(column));
            target.AddChild(widget);
            return target.GetChildIndex(widget);
        }

        internal IEnumerable<Widget> SelectionCells() =>
            AllTiers().SelectMany(t => t.Children).Where(c => !c.IsHidden() && c.IsEnabled());

        private List<Container> AllTiers() => _columns.SelectMany(c => c.Tiers).ToList();

        private static Widget Filler() => new Widget { Hidden = true };

        /// <summary>Appends a row; null cells and missing columns are filled with hidden placeholders.</summary>
        public int AddRow(params Widget[] cells)
        {
            int row = RowCount;
            while (_columns.Count < cells.Length) AddColumn();
            for (int column = 0; column < _columns.Count; column++)
            {
                var tier = GetTier(column);
                while (tier.Children.Count < row) tier.AddChild(Filler());
                tier.AddChild(column < cells.Length && cells[column] != null ? cells[column] : Filler());
            }
            return row;
        }

        public Widget GetCell(int row, int column)
        {
            var tier = GetTier(column);
            return tier != null && row >= 0 && row < tier.Children.Count ? tier.Children[row] : null;
        }

        /// <summary>Replaces a cell, keeping focus on it if it was focused.</summary>
        public void SetCell(int row, int column, Widget widget)
        {
            var tier = GetTier(column) ?? throw new ArgumentOutOfRangeException(nameof(column));
            if (row < 0 || row >= tier.Children.Count) throw new ArgumentOutOfRangeException(nameof(row));
            var old = tier.Children[row];
            var replacement = widget ?? Filler();
            if (replacement == old) return;
            var manager = Manager;
            var capture = manager?.CaptureFocus(this);
            void Replace()
            {
                tier.RemoveChild(old, destroy: true);
                tier.AddChild(replacement, row);
                if (capture != null) manager.RestoreFocus(this, capture, false);
            }
            if (manager != null) manager.Batch(Replace, false);
            else Replace();
        }

        public void RemoveRow(int row)
        {
            void Remove()
            {
                foreach (var (_, tiers) in _columns)
                {
                    var tier = tiers[0];
                    if (row < tier.Children.Count) tier.RemoveChild(tier.Children[row], destroy: true);
                }
            }
            if (Manager != null) Manager.Batch(Remove);
            else Remove();
        }

        public void ClearRows()
        {
            void Clear()
            {
                foreach (var tier in AllTiers()) tier.ClearChildren();
            }
            if (Manager != null) Manager.Batch(Clear);
            else Clear();
        }

        private (Widget Cell, Container Tier) FocusedCell()
        {
            var tiers = AllTiers();
            for (var node = Manager?.FocusedWidget; node != null && node != this; node = node.Parent)
                if (node.Parent is Container tier && tiers.Contains(tier)) return (node, tier);
            return (null, null);
        }

        private static Widget NearestVisible(Container tier, int index)
        {
            int count = tier.Children.Count;
            index = Math.Max(0, Math.Min(count - 1, index));
            for (int offset = 0; offset < count; offset++)
            {
                if (index - offset >= 0 && !tier.Children[index - offset].IsHidden()) return tier.Children[index - offset];
                if (index + offset < count && !tier.Children[index + offset].IsHidden()) return tier.Children[index + offset];
            }
            return null;
        }

        public bool NavigateVertical(int direction)
        {
            var (cell, tier) = FocusedCell();
            if (cell == null) return false;
            for (int index = tier.GetChildIndex(cell) + direction; index >= 0 && index < tier.Children.Count; index += direction)
                if (!tier.Children[index].IsHidden()) return Manager.SetFocus(tier.Children[index], direction: direction);
            return false;
        }

        public bool NavigateHorizontal(int direction)
        {
            var (cell, tier) = FocusedCell();
            if (cell == null) return false;
            var tiers = AllTiers();
            for (int index = tiers.IndexOf(tier) + direction; index >= 0 && index < tiers.Count; index += direction)
            {
                var target = NearestVisible(tiers[index], tier.GetChildIndex(cell));
                if (target != null) return Manager.SetFocus(target, direction: direction);
            }
            return false;
        }

        private List<Widget> TierWindow(Container tier)
        {
            if (!ManualPaging) return tier.GetVisibleChildren();
            return tier.Children.Skip(FirstNavigationIndex).Take(Pagination.PageSize).Where(w => !w.IsHidden()).ToList();
        }

        public bool NavigateTierEdge(int direction)
        {
            var (cell, tier) = FocusedCell();
            if (cell == null) return false;
            var children = TierWindow(tier);
            var target = direction == -1 ? children.FirstOrDefault() : children.LastOrDefault();
            return target != null && target != cell && Manager.SetFocus(target, direction: direction);
        }

        public bool NavigateGridEdge(int direction)
        {
            var tiers = AllTiers();
            for (int index = direction == -1 ? 0 : tiers.Count - 1; index >= 0 && index < tiers.Count; index -= direction)
            {
                var children = TierWindow(tiers[index]);
                var target = direction == -1 ? children.FirstOrDefault() : children.LastOrDefault();
                if (target != null) return Manager.SetFocus(target, direction: direction);
            }
            return false;
        }

        public bool NavigateColumn(int direction)
        {
            var tier = FocusedCell().Tier;
            if (tier == null) return false;
            for (int index = GetChildIndex(tier.Parent) + direction; index >= 0 && index < _columns.Count; index += direction)
                foreach (var candidate in _columns[index].Tiers)
                {
                    var target = TierWindow(candidate).FirstOrDefault();
                    if (target != null) return Manager.SetFocus(target, direction: direction);
                }
            return false;
        }

        public string GetCellPositionString(Widget widget)
        {
            var tiers = AllTiers().Where(t => !t.IsHidden()).ToList();
            int rows = tiers.Select(t => t.Children.Count).DefaultIfEmpty(0).Max();
            for (int column = 0; column < tiers.Count; column++)
                if (widget.Parent == tiers[column])
                    return Host.T("grid_position", ("row", tiers[column].GetChildIndex(widget) + 1), ("rows", rows), ("column", column + 1), ("columns", tiers.Count));
            return "";
        }
    }
}
