using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;
using Bough.App.ViewModels.Models;

namespace Bough.App.Controls
{
    public class HistoryDiffTextBlock : SelectableTextBlock
    {
        public static readonly StyledProperty<ObservableCollection<HistoryDiffLineItem>> LinesProperty = AvaloniaProperty.Register<HistoryDiffTextBlock, ObservableCollection<HistoryDiffLineItem>>(nameof(Lines));

        private ObservableCollection<HistoryDiffLineItem> _observedLines;
        private bool _isAttached;
        private bool _updateQueued;

        public HistoryDiffTextBlock()
        {
            ActualThemeVariantChanged += (sender, eventArgs) =>
            {
                if (_isAttached == false)
                {
                    return;
                }
                if (_updateQueued == true)
                {
                    return;
                }
                UpdateInlines();
            };
        }

        public ObservableCollection<HistoryDiffLineItem> Lines
        {
            get { return GetValue(LinesProperty); }
            set { SetValue(LinesProperty, value); }
        }

        protected override Type StyleKeyOverride
        {
            get { return typeof(SelectableTextBlock); }
        }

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
            ClearDisplay();
            QueueUpdate();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            base.OnAttachedToVisualTree(eventArgs);
            _isAttached = true;
            ObserveLines(Lines);
            ClearDisplay();
            QueueUpdate();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            _isAttached = false;
            ObserveLines(null);
            base.OnDetachedFromVisualTree(eventArgs);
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
            if (_updateQueued == false)
            {
                ClearDisplay();
            }
            QueueUpdate();
        }

        private void ClearDisplay()
        {
            SelectionStart = 0;
            SelectionEnd = 0;
            Inlines = [];
            IsVisible = false;
        }

        private void QueueUpdate()
        {
            if (_updateQueued == true)
            {
                return;
            }
            _updateQueued = true;
            // A diff result adds its rows in one batch on the UI thread.
            Dispatcher.UIThread.Post(() =>
            {
                _updateQueued = false;
                if (_isAttached == true)
                {
                    UpdateInlines();
                }
            });
        }

        private void UpdateInlines()
        {
            ObservableCollection<HistoryDiffLineItem> lines = _observedLines;
            if (lines == null)
            {
                ClearDisplay();
                return;
            }
            if (lines.Count == 0)
            {
                ClearDisplay();
                return;
            }

            int selectionStart = SelectionStart;
            int selectionEnd = SelectionEnd;
            IBrush addedBrush = GetResourceBrush("BoughBrushDiffAdded");
            IBrush removedBrush = GetResourceBrush("BoughBrushDiffRemoved");
            IBrush hunkBrush = GetResourceBrush("BoughBrushDiffHunk");
            InlineCollection inlines = [];
            for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
            {
                HistoryDiffLineItem line = lines[lineIndex];
                string text = line.Text;
                if (lineIndex < lines.Count - 1)
                {
                    text += "\n";
                }
                Run run = new(text);
                // Context lines inherit Foreground so that they follow theme changes.
                if (line.IsAdded == true)
                {
                    run.Foreground = addedBrush;
                }
                else if (line.IsRemoved == true)
                {
                    run.Foreground = removedBrush;
                }
                else if (line.IsHunk == true)
                {
                    run.Foreground = hunkBrush;
                }
                inlines.Add(run);
            }

            Inlines = inlines;
            SelectionStart = selectionStart;
            SelectionEnd = selectionEnd;
            IsVisible = true;
        }

        private IBrush GetResourceBrush(string key)
        {
            if (this.TryFindResource(key, ActualThemeVariant, out object resource) == true)
            {
                if (resource is IBrush brush)
                {
                    return brush;
                }
            }
            return Foreground;
        }
    }
}
