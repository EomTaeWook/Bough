using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Generators;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Bough.App.Interfaces;

namespace Bough.App.Controls
{
    // Makes only the rows on the screen, so a long list takes as little time and memory as a short one.
    // It remembers how tall the opened rows are. Without that the scroll bar would jump.
    // An opened row that was not on the screen yet counts as tall as the others are on average.
    public class VisibleRowsPanel : VirtualizingPanel
    {
        // All rows of a short list are made.
        private const int _shortListCount = 32;
        // The keyboard moves on to these rows beside the screen.
        private const int _rowsBesideScreen = 4;
        private readonly Dictionary<object, double> _openRowHeights = [];
        private readonly Dictionary<Control, int> _indexes = [];
        private readonly List<IExpandableRow> _watchedItems = [];
        private SortedList<int, Control> _rows = [];
        private double[] _tops;
        // _viewport belongs to these. _tops can already be newer, because several measures can come before the next arrange.
        private double[] _arrangedTops;
        private double _closedRowHeight;
        private double _unseenOpenRowHeight;
        private double _rowWidth;
        private Rect _viewport;
        private int _requestedIndex = -1;
        private IScrollAnchorProvider _scroller;
        private Control _anchor;

        public VisibleRowsPanel()
        {
            EffectiveViewportChanged += ScreenChanged;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            ClearAnchor();
            if (_tops == null)
            {
                WatchItems();
            }
            int count = Items.Count;
            if (count == 0)
            {
                ClearTops();
                return default;
            }

            Size rowSize = new(availableSize.Width, double.PositiveInfinity);
            _rowWidth = 0;
            if (count <= _shortListCount)
            {
                for (int index = 0; index < count; index++)
                {
                    MeasureRow(index, rowSize);
                }
                UpdateTops();
                return new Size(_rowWidth, _tops[count]);
            }

            if (_closedRowHeight == 0)
            {
                MeasureRow(0, rowSize);
            }
            if (_requestedIndex >= 0)
            {
                MeasureRow(_requestedIndex, rowSize);
            }
            if (_tops == null)
            {
                UpdateTops();
            }

            // The first row on the screen keeps its place when a row above it turns out to be taller or shorter.
            double[] shownTops = _arrangedTops ?? _tops;
            int firstShown = GetRowIndexAt(shownTops, _viewport.Top);
            double firstShownTop = shownTops[firstShown];
            bool canKeepPlace = _arrangedTops != null && _rows.ContainsKey(firstShown);
            int last = MeasureDown(firstShown, firstShownTop - _viewport.Top, rowSize);
            int first = MeasureUp(firstShown, firstShownTop - _viewport.Top, rowSize);
            RemoveRowsOutside(first, last, rowSize);
            UpdateTops();
            if (canKeepPlace == true && _tops[firstShown] != firstShownTop)
            {
                SetAnchor(firstShown);
            }
            return new Size(_rowWidth, _tops[count]);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_tops == null)
            {
                return finalSize;
            }
            foreach (KeyValuePair<int, Control> row in _rows)
            {
                row.Value.Arrange(new Rect(0, _tops[row.Key], finalSize.Width, row.Value.DesiredSize.Height));
            }
            _arrangedTops = _tops;
            return finalSize;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            base.OnAttachedToVisualTree(eventArgs);
            _scroller = this.FindAncestorOfType<IScrollAnchorProvider>();
            InvalidateMeasure();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            ClearAnchor();
            _scroller = null;
            ClearTops();
            UnwatchItems();
            base.OnDetachedFromVisualTree(eventArgs);
        }

        protected override void OnItemsControlChanged(ItemsControl oldValue)
        {
            base.OnItemsControlChanged(oldValue);
            // The framework has already taken the rows out of a panel that it no longer uses.
            _rows.Clear();
            _indexes.Clear();
            _openRowHeights.Clear();
            ClearTops();
            UnwatchItems();
        }

        protected override void OnItemsChanged(IReadOnlyList<object> items, NotifyCollectionChangedEventArgs eventArgs)
        {
            ClearTops();
            InvalidateMeasure();
            switch (eventArgs.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    MoveRows(eventArgs.NewStartingIndex, eventArgs.NewItems.Count);
                    break;
                case NotifyCollectionChangedAction.Remove:
                    RemoveRows(index => index >= eventArgs.OldStartingIndex && index < eventArgs.OldStartingIndex + eventArgs.OldItems.Count);
                    MoveRows(eventArgs.OldStartingIndex, -eventArgs.OldItems.Count);
                    foreach (object item in eventArgs.OldItems)
                    {
                        _openRowHeights.Remove(item);
                    }
                    break;
                default:
                    RemoveRows(index => true);
                    _openRowHeights.Clear();
                    break;
            }
        }

        protected override Control ScrollIntoView(int index)
        {
            if (index < 0)
            {
                return null;
            }
            if (index >= Items.Count)
            {
                return null;
            }
            if (IsEffectivelyVisible == false)
            {
                return null;
            }
            if (_rows.ContainsKey(index) == false)
            {
                _requestedIndex = index;
                InvalidateMeasure();
                UpdateLayout();
                _requestedIndex = -1;
            }
            Control row = ContainerFromIndex(index);
            row?.BringIntoView();
            return row;
        }

        protected override Control ContainerFromIndex(int index)
        {
            return _rows.GetValueOrDefault(index);
        }

        protected override int IndexFromContainer(Control container)
        {
            return _indexes.GetValueOrDefault(container, -1);
        }

        protected override IEnumerable<Control> GetRealizedContainers()
        {
            return _rows.Values.ToArray();
        }

        protected override IInputElement GetControl(NavigationDirection direction, IInputElement from, bool wrap)
        {
            int index = -1;
            if (from is Control row)
            {
                index = IndexFromContainer(row);
            }
            switch (direction)
            {
                case NavigationDirection.First:
                    return ContainerFromIndex(0);
                case NavigationDirection.Last:
                    return ContainerFromIndex(Items.Count - 1);
                case NavigationDirection.Next:
                case NavigationDirection.Down:
                    return ContainerFromIndex(index + 1);
                case NavigationDirection.Previous:
                case NavigationDirection.Up:
                    return ContainerFromIndex(index - 1);
                default:
                    return null;
            }
        }

        private void ScreenChanged(object sender, EffectiveViewportChangedEventArgs eventArgs)
        {
            _viewport = eventArgs.EffectiveViewport;
            if (Items.Count > _shortListCount)
            {
                InvalidateMeasure();
            }
        }

        // The positions are distances from the top of the screen, because the rows above can still change their height.
        private int MeasureDown(int index, double top, Size rowSize)
        {
            int beside = 0;
            while (index < Items.Count)
            {
                if (top >= _viewport.Height)
                {
                    beside++;
                    if (beside > _rowsBesideScreen)
                    {
                        break;
                    }
                }
                top += MeasureRow(index, rowSize);
                index++;
            }
            return index - 1;
        }

        private int MeasureUp(int index, double top, Size rowSize)
        {
            int beside = 0;
            while (index > 0)
            {
                if (top <= 0)
                {
                    beside++;
                    if (beside > _rowsBesideScreen)
                    {
                        break;
                    }
                }
                index--;
                top -= MeasureRow(index, rowSize);
            }
            return index;
        }

        private double MeasureRow(int index, Size rowSize)
        {
            if (_rows.TryGetValue(index, out Control row) == false)
            {
                row = CreateRow(index);
            }
            row.Measure(rowSize);
            _rowWidth = Math.Max(_rowWidth, row.DesiredSize.Width);
            object item = Items[index];
            if (IsOpen(item) == false)
            {
                _closedRowHeight = row.DesiredSize.Height;
                return row.DesiredSize.Height;
            }
            // The content of a loading row can arrive after the row has left the screen.
            if (IsLoading(item) == false)
            {
                _openRowHeights[item] = row.DesiredSize.Height;
            }
            return row.DesiredSize.Height;
        }

        private Control CreateRow(int index)
        {
            object item = Items[index];
            ItemContainerGenerator generator = ItemContainerGenerator;
            generator.NeedsContainer(item, index, out object recycleKey);
            Control row = generator.CreateContainer(item, index, recycleKey);
            _rows.Add(index, row);
            _indexes.Add(row, index);
            generator.PrepareItemContainer(row, item, index);
            // The Tab key goes through the children in their order, and scrolling up makes rows that belong before the others.
            InsertInternalChild(_rows.IndexOfKey(index), row);
            generator.ItemContainerPrepared(row, item, index);
            return row;
        }

        // Some rows are needed although they are not on the screen.
        private void RemoveRowsOutside(int first, int last, Size rowSize)
        {
            // The Tab key enters the list at its first or last row, and the arrow keys enter an opened row of a tree there.
            HashSet<int> needed = [0, Items.Count - 1];
            if (_requestedIndex >= 0)
            {
                needed.Add(_requestedIndex);
            }
            foreach (KeyValuePair<int, Control> row in _rows)
            {
                if (row.Value.IsKeyboardFocusWithin == false)
                {
                    continue;
                }
                // The row can hold selected text, and the keys go on to the rows beside it.
                // The tree of the framework fails when the row before it is missing.
                needed.Add(Math.Max(row.Key - 1, 0));
                needed.Add(row.Key);
                needed.Add(Math.Min(row.Key + 1, Items.Count - 1));
            }
            needed.RemoveWhere(index => index >= first && index <= last);

            RemoveRows(index => (index < first || index > last) && needed.Contains(index) == false);
            foreach (int index in needed)
            {
                MeasureRow(index, rowSize);
            }
        }

        private void RemoveRows(Predicate<int> isRemoved)
        {
            foreach (KeyValuePair<int, Control> row in _rows.ToArray())
            {
                if (isRemoved(row.Key) == false)
                {
                    continue;
                }
                _rows.Remove(row.Key);
                _indexes.Remove(row.Value);
                ItemContainerGenerator.ClearItemContainer(row.Value);
                RemoveInternalChild(row.Value);
            }
        }

        private void MoveRows(int firstIndex, int distance)
        {
            SortedList<int, Control> rows = [];
            foreach (KeyValuePair<int, Control> row in _rows)
            {
                int index = row.Key;
                if (index >= firstIndex)
                {
                    index += distance;
                    _indexes[row.Value] = index;
                }
                rows.Add(index, row.Value);
            }
            SortedList<int, Control> previousRows = _rows;
            _rows = rows;
            foreach (KeyValuePair<int, Control> row in previousRows)
            {
                int index = _indexes[row.Value];
                if (index != row.Key)
                {
                    ItemContainerGenerator.ItemContainerIndexChanged(row.Value, row.Key, index);
                }
            }
        }

        private void UpdateTops()
        {
            _unseenOpenRowHeight = _closedRowHeight;
            if (_openRowHeights.Count > 0)
            {
                _unseenOpenRowHeight = Math.Round(_openRowHeights.Values.Average());
            }
            int count = Items.Count;
            _tops = new double[count + 1];
            for (int index = 0; index < count; index++)
            {
                _tops[index + 1] = _tops[index] + GetRowHeight(index);
            }
        }

        private double GetRowHeight(int index)
        {
            if (_rows.TryGetValue(index, out Control row) == true)
            {
                return row.DesiredSize.Height;
            }
            object item = Items[index];
            if (IsOpen(item) == true)
            {
                return _openRowHeights.GetValueOrDefault(item, _unseenOpenRowHeight);
            }
            if (_closedRowHeight == 0)
            {
                return _unseenOpenRowHeight;
            }
            return _closedRowHeight;
        }

        private void ClearTops()
        {
            _tops = null;
            _arrangedTops = null;
        }

        private int GetRowIndexAt(double[] tops, double position)
        {
            int index = Array.BinarySearch(tops, position);
            if (index < 0)
            {
                index = ~index - 1;
            }
            return Math.Clamp(index, 0, Items.Count - 1);
        }

        // All files can be opened at once, and most of them have no row that would tell its new height.
        private void WatchItems()
        {
            UnwatchItems();
            foreach (IExpandableRow item in Items.OfType<IExpandableRow>())
            {
                item.PropertyChanged += ItemChanged;
                _watchedItems.Add(item);
            }
        }

        private void UnwatchItems()
        {
            foreach (IExpandableRow item in _watchedItems)
            {
                item.PropertyChanged -= ItemChanged;
            }
            _watchedItems.Clear();
        }

        private void ItemChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            if (eventArgs.PropertyName == nameof(IExpandableRow.IsExpanded))
            {
                InvalidateMeasure();
            }
        }

        private static bool IsOpen(object item)
        {
            if (item is IExpandableRow row)
            {
                return row.IsExpanded;
            }
            return false;
        }

        private static bool IsLoading(object item)
        {
            if (item is IExpandableRow row)
            {
                return row.IsLoading;
            }
            return false;
        }

        private void SetAnchor(int index)
        {
            if (_scroller == null)
            {
                return;
            }
            if (TrySetAnchor(index) == false)
            {
                // The scroll viewer leaves out the margin around the list, so it misses a row with only a few pixels on the screen.
                TrySetAnchor(index + 1);
            }
        }

        private bool TrySetAnchor(int index)
        {
            if (_rows.TryGetValue(index, out Control row) == false)
            {
                return false;
            }
            ClearAnchor();
            _anchor = row;
            _scroller.RegisterAnchorCandidate(row);
            return _scroller.CurrentAnchor == row;
        }

        private void ClearAnchor()
        {
            if (_anchor == null)
            {
                return;
            }
            _scroller?.UnregisterAnchorCandidate(_anchor);
            _anchor = null;
        }
    }
}
