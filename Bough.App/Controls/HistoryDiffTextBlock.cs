using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Bough.App.ViewModels.Models;
using Bough.App.Views;

namespace Bough.App.Controls
{
    // A diff between other content of a page. The page scrolls it, and the numbers scroll with the text.
    public class HistoryDiffTextBlock : DiffPreviewTextBlock
    {
        public static readonly StyledProperty<ObservableCollection<HistoryDiffLineItem>> LinesProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, ObservableCollection<HistoryDiffLineItem>>(nameof(Lines));
        public static readonly StyledProperty<double> NumberFontSizeProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, double>(nameof(NumberFontSize), 14);
        public static readonly StyledProperty<double> MinimumNumberWidthProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, double>(nameof(MinimumNumberWidth), 38);
        public static readonly StyledProperty<double> NumberSpacingProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, double>(nameof(NumberSpacing));
        public static readonly StyledProperty<double> SidePaddingProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, double>(nameof(SidePadding), 3);
        public static readonly StyledProperty<HorizontalAlignment> NumberAlignmentProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, HorizontalAlignment>(nameof(NumberAlignment), HorizontalAlignment.Left);

        private ObservableCollection<HistoryDiffLineItem> _observedLines;
        private HistoryDiffLineItem[] _shownLines = [];
        private double _numberWidth;
        private Rect _screen;
        private bool _isAttached;
        private bool _updateQueued;

        public HistoryDiffTextBlock()
        {
            IsPlainText = true;
            EffectiveViewportChanged += ScreenChanged;
        }

        public ObservableCollection<HistoryDiffLineItem> Lines
        {
            get { return GetValue(LinesProperty); }
            set { SetValue(LinesProperty, value); }
        }

        public double NumberFontSize
        {
            get { return GetValue(NumberFontSizeProperty); }
            set { SetValue(NumberFontSizeProperty, value); }
        }

        // Longer numbers get more room.
        public double MinimumNumberWidth
        {
            get { return GetValue(MinimumNumberWidthProperty); }
            set { SetValue(MinimumNumberWidthProperty, value); }
        }

        public double NumberSpacing
        {
            get { return GetValue(NumberSpacingProperty); }
            set { SetValue(NumberSpacingProperty, value); }
        }

        public double SidePadding
        {
            get { return GetValue(SidePaddingProperty); }
            set { SetValue(SidePaddingProperty, value); }
        }

        public HorizontalAlignment NumberAlignment
        {
            get { return GetValue(NumberAlignmentProperty); }
            set { SetValue(NumberAlignmentProperty, value); }
        }

        protected override bool ScrollsItself { get { return false; } }

        protected override bool HasCaret { get { return false; } }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != LinesProperty)
            {
                return;
            }
            if (_isAttached == false)
            {
                return;
            }
            ObserveLines(Lines);
            ShowLines();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            base.OnAttachedToVisualTree(eventArgs);
            _isAttached = true;
            ObserveLines(Lines);
            ShowLines();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            _isAttached = false;
            ObserveLines(null);
            SetShownLines([]);
            base.OnDetachedFromVisualTree(eventArgs);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            SetVisiblePart(new Rect(finalSize).Intersect(_screen));
            return base.ArrangeOverride(finalSize);
        }

        protected override List<DiffPreviewLine> CreateLines()
        {
            List<DiffPreviewLine> lines = new(_shownLines.Length);
            int start = 0;
            foreach (HistoryDiffLineItem line in _shownLines)
            {
                int end = start + line.Text.Length;
                int shownEnd = end;
                if (line.Text.EndsWith('\r') == true)
                {
                    shownEnd--;
                }
                int nextStart = end;
                if (lines.Count < _shownLines.Length - 1)
                {
                    nextStart++;
                }
                lines.Add(new DiffPreviewLine(start, shownEnd, nextStart, line.OldNumber, line.NewNumber));
                start = nextStart;
            }
            return lines;
        }

        protected override void MeasureLines()
        {
            int largestNumber = 0;
            foreach (HistoryDiffLineItem line in _shownLines)
            {
                largestNumber = Math.Max(largestNumber, Math.Max(line.OldNumber, line.NewNumber));
            }
            base.MeasureLines();
            double width = largestNumber.ToString(CultureInfo.InvariantCulture).Length * GetDigitWidth() * NumberFontSize / FontSize;
            _numberWidth = Math.Max(MinimumNumberWidth, Math.Ceiling(width));
            Padding = new Thickness(SidePadding + 2 * (_numberWidth + NumberSpacing), 0, SidePadding, 0);
        }

        protected override IBrush GetLineBrush(int lineIndex)
        {
            HistoryDiffLineItem line = _shownLines[lineIndex];
            if (line.IsAdded == true)
            {
                return GetResourceBrush("BoughBrushDiffAdded");
            }
            if (line.IsRemoved == true)
            {
                return GetResourceBrush("BoughBrushDiffRemoved");
            }
            if (line.IsHunk == true)
            {
                return GetResourceBrush("BoughBrushDiffHunk");
            }
            return Foreground;
        }

        protected override void DrawLineBackground(DrawingContext context, int lineIndex, Rect bounds, double textLeft)
        {
            HistoryDiffLineItem line = _shownLines[lineIndex];
            context.FillRectangle(GetSurfaceBrush(line), bounds);
            DrawNumber(context, line.OldNumber, textLeft + SidePadding, bounds.Top);
            DrawNumber(context, line.NewNumber, textLeft + SidePadding + _numberWidth + NumberSpacing, bounds.Top);
        }

        private IBrush GetSurfaceBrush(HistoryDiffLineItem line)
        {
            if (line.IsAdded == true)
            {
                return GetResourceBrush("BoughBrushDiffAddedSurface");
            }
            if (line.IsRemoved == true)
            {
                return GetResourceBrush("BoughBrushDiffRemovedSurface");
            }
            if (line.IsHunk == true)
            {
                return GetResourceBrush("BoughBrushDiffHunkSurface");
            }
            return GetResourceBrush("BoughBrushSurface");
        }

        private void DrawNumber(DrawingContext context, int number, double left, double top)
        {
            if (number == 0)
            {
                return;
            }
            using TextLayout layout = new(number.ToString(CultureInfo.InvariantCulture), new Typeface(FontFamily), NumberFontSize, GetResourceBrush("BoughBrushTextSubtle"), lineHeight: LineHeight);
            if (NumberAlignment == HorizontalAlignment.Right)
            {
                left += _numberWidth - layout.Width;
            }
            layout.Draw(context, new Point(left, top));
        }

        private void ScreenChanged(object sender, EffectiveViewportChangedEventArgs eventArgs)
        {
            _screen = eventArgs.EffectiveViewport;
            SetVisiblePart(new Rect(Bounds.Size).Intersect(_screen));
        }

        private void ObserveLines(ObservableCollection<HistoryDiffLineItem> lines)
        {
            if (_observedLines == lines)
            {
                return;
            }
            if (_observedLines != null)
            {
                _observedLines.CollectionChanged -= LinesChanged;
            }
            _observedLines = lines;
            if (_observedLines != null)
            {
                _observedLines.CollectionChanged += LinesChanged;
            }
        }

        private void LinesChanged(object sender, NotifyCollectionChangedEventArgs eventArgs)
        {
            if (_updateQueued == true)
            {
                return;
            }
            SetShownLines([]);
            _updateQueued = true;
            // A diff result adds its rows in one batch on the UI thread.
            Dispatcher.UIThread.Post(() =>
            {
                _updateQueued = false;
                if (_isAttached == true)
                {
                    ShowLines();
                }
            });
        }

        private void ShowLines()
        {
            if (_observedLines == null)
            {
                SetShownLines([]);
                return;
            }
            SetShownLines(_observedLines.ToArray());
        }

        private void SetShownLines(HistoryDiffLineItem[] lines)
        {
            _shownLines = lines;
            StringBuilder text = new();
            for (int index = 0; index < lines.Length; index++)
            {
                if (index > 0)
                {
                    text.Append('\n');
                }
                text.Append(lines[index].Text);
            }
            string shownText = text.ToString();
            // The same text can have other numbers and other kinds of lines.
            if (DiffText == shownText)
            {
                ReadLines();
                return;
            }
            DiffText = shownText;
        }
    }
}
