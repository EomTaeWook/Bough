using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Bough.App.Services;
using Bough.App.ViewModels.Models;

namespace Bough.App.Views
{
    // Draws only the lines on the screen, so the size of the diff does not change the time and the memory for drawing.
    // The lines are always drawn from the top of the screen: the positions of a very long diff are too large to be drawn exactly.
    public class DiffPreviewTextBlock : Control, ILogicalScrollable
    {
        public static readonly StyledProperty<string> DiffTextProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, string>(nameof(DiffText), string.Empty);
        public static readonly StyledProperty<bool> IsUnifiedDiffProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, bool>(nameof(IsUnifiedDiff));
        public static readonly StyledProperty<bool> IsPlainTextProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, bool>(nameof(IsPlainText));
        public static readonly StyledProperty<bool> SelectWholeLinesProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, bool>(nameof(SelectWholeLines));
        public static readonly StyledProperty<bool> HasSelectionProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, bool>(nameof(HasSelection));
        public static readonly StyledProperty<bool> HasSelectedChangeLinesProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, bool>(nameof(HasSelectedChangeLines));
        public static readonly StyledProperty<double> LineHeightProperty = AvaloniaProperty.Register<DiffPreviewTextBlock, double>(nameof(LineHeight), 22);
        public static readonly StyledProperty<Thickness> PaddingProperty = Decorator.PaddingProperty.AddOwner<DiffPreviewTextBlock>();
        public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<DiffPreviewTextBlock>();
        public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<DiffPreviewTextBlock>();
        public static readonly StyledProperty<IBrush> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<DiffPreviewTextBlock>();
        public static readonly StyledProperty<IBrush> SelectionBrushProperty = SelectableTextBlock.SelectionBrushProperty.AddOwner<DiffPreviewTextBlock>();
        public static readonly StyledProperty<IBrush> SelectionForegroundBrushProperty = SelectableTextBlock.SelectionForegroundBrushProperty.AddOwner<DiffPreviewTextBlock>();

        private const int _maximumSegmentLength = 1024;
        private const double _minimumNumberWidth = 34;
        private const double _numberPadding = 5;
        private const double _clickTolerance = 3;
        private const double _scrollStep = 50;
        // These characters would start another line inside one line of the diff.
        private const string _lineBreakCharacters = "\r\v\f\u0085\u2028\u2029";
        private readonly Dictionary<int, List<DiffPreviewSegment>> _longLines = [];
        private readonly float[] _characterWidths = new float[char.MaxValue + 1];
        private readonly Dictionary<int, float> _pairWidths = [];
        private List<DiffPreviewLine> _lines = [];
        private double _textWidth;
        private double _previousNumberWidth;
        private double _currentNumberWidth;
        private Size _viewport;
        private Vector _offset;
        // The selection runs from the anchor to the active position, which follows the pointer or the keys.
        private int _anchorPosition;
        private int _activePosition;
        private int _anchorLineIndex = -1;
        private int _anchorWordStart = -1;
        private int _anchorWordEnd = -1;
        private double _verticalMoveLeft = double.NaN;
        private Point _pointerPressPosition;
        private bool _pointerPressed;
        private bool _pointerMoved;
        private bool _pointerExtendSelection;

        static DiffPreviewTextBlock()
        {
            FocusableProperty.OverrideDefaultValue<DiffPreviewTextBlock>(true);
            ClipToBoundsProperty.OverrideDefaultValue<DiffPreviewTextBlock>(true);
            AffectsRender<DiffPreviewTextBlock>(ForegroundProperty, SelectionBrushProperty, SelectionForegroundBrushProperty);
        }

        public DiffPreviewTextBlock()
        {
            ActualThemeVariantChanged += (sender, eventArgs) => InvalidateVisual();
        }

        public event EventHandler ScrollInvalidated;

        public string DiffText
        {
            get { return GetValue(DiffTextProperty); }
            set { SetValue(DiffTextProperty, value); }
        }

        public bool IsUnifiedDiff
        {
            get { return GetValue(IsUnifiedDiffProperty); }
            set { SetValue(IsUnifiedDiffProperty, value); }
        }

        // Without line numbers. The pointer and the keys select characters as in a text box, not lines.
        public bool IsPlainText
        {
            get { return GetValue(IsPlainTextProperty); }
            set { SetValue(IsPlainTextProperty, value); }
        }

        public bool SelectWholeLines
        {
            get { return GetValue(SelectWholeLinesProperty); }
            set { SetValue(SelectWholeLinesProperty, value); }
        }

        public bool HasSelection
        {
            get { return GetValue(HasSelectionProperty); }
            private set { SetValue(HasSelectionProperty, value); }
        }

        public bool HasSelectedChangeLines
        {
            get { return GetValue(HasSelectedChangeLinesProperty); }
            private set { SetValue(HasSelectedChangeLinesProperty, value); }
        }

        public double LineHeight
        {
            get { return GetValue(LineHeightProperty); }
            set { SetValue(LineHeightProperty, value); }
        }

        public Thickness Padding
        {
            get { return GetValue(PaddingProperty); }
            set { SetValue(PaddingProperty, value); }
        }

        public FontFamily FontFamily
        {
            get { return GetValue(FontFamilyProperty); }
            set { SetValue(FontFamilyProperty, value); }
        }

        public double FontSize
        {
            get { return GetValue(FontSizeProperty); }
            set { SetValue(FontSizeProperty, value); }
        }

        public IBrush Foreground
        {
            get { return GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        public IBrush SelectionBrush
        {
            get { return GetValue(SelectionBrushProperty); }
            set { SetValue(SelectionBrushProperty, value); }
        }

        public IBrush SelectionForegroundBrush
        {
            get { return GetValue(SelectionForegroundBrushProperty); }
            set { SetValue(SelectionForegroundBrushProperty, value); }
        }

        public bool CanHorizontallyScroll { get; set; }

        public bool CanVerticallyScroll { get; set; }

        public bool IsLogicalScrollEnabled { get { return ScrollsItself; } }

        public Size ScrollSize { get { return new Size(_scrollStep, _scrollStep); } }

        public Size PageScrollSize { get { return _viewport; } }

        public Size Viewport { get { return _viewport; } }

        public Size Extent
        {
            get
            {
                if (_lines.Count == 0)
                {
                    return default;
                }
                return new Size(NumberWidth + Padding.Left + _textWidth + Padding.Right, Padding.Top + _lines.Count * LineHeight + Padding.Bottom);
            }
        }

        public Vector Offset
        {
            get { return _offset; }
            set
            {
                Vector offset = CoerceOffset(value);
                if (offset == _offset)
                {
                    return;
                }
                _offset = offset;
                InvalidateVisual();
                RaiseScrollInvalidated(EventArgs.Empty);
            }
        }

        // False for a control that is as tall and as wide as its text, so that a parent scrolls it.
        protected virtual bool ScrollsItself { get { return true; } }

        // A caret that the keys move.
        protected virtual bool HasCaret { get { return IsPlainText; } }

        // The numbers stay on the left while the text scrolls sideways.
        private double NumberWidth
        {
            get
            {
                if (IsPlainText == true)
                {
                    return 0;
                }
                return _previousNumberWidth + _currentNumberWidth + 1;
            }
        }

        private int SelectionStart { get { return Math.Min(_anchorPosition, _activePosition); } }

        private int SelectionEnd { get { return Math.Max(_anchorPosition, _activePosition); } }

        public void RaiseScrollInvalidated(EventArgs eventArgs)
        {
            ScrollInvalidated?.Invoke(this, eventArgs);
        }

        // The whole control is always on the screen. The lines are brought into view by the offset.
        public bool BringIntoView(Control target, Rect targetRect)
        {
            return false;
        }

        public Control GetControlInDirection(NavigationDirection direction, Control from)
        {
            return null;
        }

        public string GetShownText()
        {
            if (_lines.Count == 0)
            {
                return string.Empty;
            }
            return GetText(0, DiffText.Length);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new DiffPreviewAutomationPeer(this);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DiffTextProperty)
            {
                ReadLines();
                return;
            }
            if (change.Property == IsUnifiedDiffProperty)
            {
                ReadLines();
                return;
            }
            if (change.Property == SelectWholeLinesProperty)
            {
                ResetSelection();
                return;
            }
            if (change.Property == FontFamilyProperty)
            {
                MeasureLines();
                return;
            }
            if (change.Property == FontSizeProperty)
            {
                MeasureLines();
                return;
            }
            if (change.Property == IsPlainTextProperty)
            {
                UpdateScroll();
                return;
            }
            if (change.Property == LineHeightProperty)
            {
                UpdateScroll();
                return;
            }
            if (change.Property == PaddingProperty)
            {
                UpdateScroll();
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs eventArgs)
        {
            base.OnAttachedToVisualTree(eventArgs);
            MeasureLines();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (ScrollsItself == true)
            {
                return base.MeasureOverride(availableSize);
            }
            return Extent;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (ScrollsItself == false)
            {
                return finalSize;
            }
            if (_viewport != finalSize)
            {
                _viewport = finalSize;
                UpdateScroll();
            }
            return finalSize;
        }

        // For a control that its parent scrolls.
        protected void SetVisiblePart(Rect part)
        {
            if (_viewport == part.Size)
            {
                if (_offset == part.Position)
                {
                    return;
                }
            }
            _viewport = part.Size;
            _offset = part.Position;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (ScrollsItself == true)
            {
                DrawVisiblePart(context);
                return;
            }
            using (context.PushTransform(Matrix.CreateTranslation(_offset.X, _offset.Y)))
            {
                DrawVisiblePart(context);
            }
        }

        private void DrawVisiblePart(DrawingContext context)
        {
            // An empty place has to take the pointer too.
            context.FillRectangle(Brushes.Transparent, new Rect(_viewport));

            double scale = LayoutHelper.GetLayoutScale(this);
            double numberWidth = NumberWidth;
            int firstLine = Math.Max(0, GetLineIndexAt(0));
            int lastLine = Math.Min(_lines.Count - 1, GetLineIndexAt(_viewport.Height));
            using (context.PushClip(new Rect(numberWidth, 0, Math.Max(0, _viewport.Width - numberWidth), _viewport.Height)))
            {
                for (int index = firstLine; index <= lastLine; index++)
                {
                    double top = GetLineTop(index, scale);
                    double bottom = GetLineTop(index + 1, scale);
                    DrawLineBackground(context, index, new Rect(0, top, _viewport.Width, bottom - top), -_offset.X);
                    DrawLine(context, index, top, bottom);
                }
                DrawCaret(context, scale);
            }
            if (IsPlainText == true)
            {
                return;
            }

            double borderLeft = LayoutHelper.RoundLayoutValue(numberWidth - 1, scale);
            context.FillRectangle(GetResourceBrush("BoughBrushRaised"), new Rect(0, 0, borderLeft, _viewport.Height));
            context.FillRectangle(GetResourceBrush("BoughBrushBorder"), new Rect(borderLeft, 0, LayoutHelper.RoundLayoutValue(1, scale), _viewport.Height));
            IBrush numberBrush = GetResourceBrush("BoughBrushTextSubtle");
            for (int index = firstLine; index <= lastLine; index++)
            {
                double top = GetLineTop(index, scale);
                DrawNumber(context, _lines[index].PreviousNumber, _previousNumberWidth, top, numberBrush);
                DrawNumber(context, _lines[index].CurrentNumber, _previousNumberWidth + _currentNumberWidth, top, numberBrush);
            }
        }

        // The left side of the text moves when the text scrolls sideways.
        protected virtual void DrawLineBackground(DrawingContext context, int lineIndex, Rect bounds, double textLeft)
        {
        }

        protected override void OnGotFocus(FocusChangedEventArgs eventArgs)
        {
            base.OnGotFocus(eventArgs);
            InvalidateVisual();
        }

        protected override void OnLostFocus(FocusChangedEventArgs eventArgs)
        {
            base.OnLostFocus(eventArgs);
            InvalidateVisual();
            // The button for the selected lines takes the focus.
            if (SelectWholeLines == true)
            {
                return;
            }
            if (ContextMenu != null)
            {
                if (ContextMenu.IsOpen == true)
                {
                    return;
                }
            }
            SetSelection(_activePosition, _activePosition);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs eventArgs)
        {
            base.OnPointerPressed(eventArgs);
            eventArgs.Handled = true;
            Point position = GetPointerPosition(eventArgs);
            if (eventArgs.GetCurrentPoint(this).Properties.IsLeftButtonPressed == false)
            {
                return;
            }
            // Without a line there is nothing to select, and a drag would look for one.
            if (_lines.Count == 0)
            {
                return;
            }

            bool extendSelection = (eventArgs.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift;
            if (position.X < NumberWidth)
            {
                SelectLine(GetLineIndexAt(position.Y), extendSelection);
                return;
            }

            _pointerPressPosition = position;
            _pointerPressed = true;
            _pointerMoved = false;
            _pointerExtendSelection = extendSelection;
            eventArgs.Pointer.Capture(this);
            if (IsPlainText == true)
            {
                SelectPlainText(GetTextPosition(position), eventArgs.ClickCount, extendSelection);
                return;
            }
            if (extendSelection == true)
            {
                return;
            }
            int textPosition = GetTextPosition(position);
            SetSelection(textPosition, textPosition);
        }

        protected override void OnPointerMoved(PointerEventArgs eventArgs)
        {
            base.OnPointerMoved(eventArgs);
            if (_pointerPressed == false)
            {
                return;
            }

            Point position = GetPointerPosition(eventArgs);
            if (_pointerMoved == false)
            {
                if (IsNearPress(position) == true)
                {
                    return;
                }
                _pointerMoved = true;
            }

            int textPosition = GetTextPosition(position);
            SelectTo(textPosition);
            if (new Rect(NumberWidth, 0, Math.Max(0, _viewport.Width - NumberWidth), _viewport.Height).Contains(position) == false)
            {
                ShowPosition(textPosition);
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs eventArgs)
        {
            base.OnPointerReleased(eventArgs);
            Point position = GetPointerPosition(eventArgs);
            if (eventArgs.InitialPressMouseButton == MouseButton.Right)
            {
                CollapseSelectionOutside(GetTextPosition(position));
                return;
            }
            if (_pointerPressed == false)
            {
                return;
            }

            _pointerPressed = false;
            eventArgs.Pointer.Capture(null);
            if (IsPlainText == true)
            {
                return;
            }
            if (_pointerExtendSelection == true)
            {
                SelectLine(GetLineIndexAt(position.Y), true);
                return;
            }
            if (_pointerMoved == true)
            {
                _anchorLineIndex = -1;
                ExtendSelectionToWholeLines();
                return;
            }
            SelectLine(GetLineIndexAt(position.Y), false);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs eventArgs)
        {
            base.OnPointerCaptureLost(eventArgs);
            _pointerPressed = false;
        }

        protected override void OnKeyDown(KeyEventArgs eventArgs)
        {
            base.OnKeyDown(eventArgs);
            if (eventArgs.Handled == true)
            {
                return;
            }
            PlatformHotkeyConfiguration keymap = Application.Current?.PlatformSettings?.HotkeyConfiguration;
            if (keymap == null)
            {
                return;
            }
            if (Matches(keymap.Copy, eventArgs) == true)
            {
                Copy();
                eventArgs.Handled = true;
                return;
            }
            if (Matches(keymap.SelectAll, eventArgs) == true)
            {
                SelectAll();
                eventArgs.Handled = true;
                return;
            }
            if (HasCaret == false)
            {
                return;
            }
            eventArgs.Handled = MoveByKey(keymap, eventArgs);
        }

        public void SelectAll()
        {
            _anchorLineIndex = -1;
            if (_lines.Count == 0)
            {
                return;
            }
            SetSelection(_lines[0].Start, _lines[_lines.Count - 1].NextStart);
        }

        public async void Copy()
        {
            if (HasSelection == false)
            {
                return;
            }
            string text = GetText(SelectionStart, SelectionEnd);
            IClipboard clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard == null)
            {
                return;
            }
            try
            {
                await clipboard.SetTextAsync(text);
            }
            catch (Exception)
            {
                // Another program can keep the clipboard. The text stays selected, so the user can copy again.
            }
        }

        public void SelectLine(int lineIndex, bool extendSelection)
        {
            if (lineIndex < 0)
            {
                return;
            }
            if (lineIndex >= _lines.Count)
            {
                return;
            }
            if (extendSelection == false)
            {
                _anchorLineIndex = lineIndex;
            }
            if (_anchorLineIndex < 0)
            {
                _anchorLineIndex = lineIndex;
            }
            SetSelection(_lines[Math.Min(_anchorLineIndex, lineIndex)].Start, _lines[Math.Max(_anchorLineIndex, lineIndex)].NextStart);
            Focus();
        }

        public IReadOnlyList<int> GetSelectedChangeOffsets()
        {
            if (SelectWholeLines == false)
            {
                return Array.Empty<int>();
            }
            if (IsUnifiedDiff == false)
            {
                return Array.Empty<int>();
            }
            if (TryGetSelectedLines(out int firstLine, out int lastLine) == false)
            {
                return Array.Empty<int>();
            }

            List<int> offsets = [];
            for (int index = firstLine; index <= lastLine; index++)
            {
                if (IsChangeLine(index) == true)
                {
                    offsets.Add(_lines[index].Start);
                }
            }
            return offsets.AsReadOnly();
        }

        protected void ReadLines()
        {
            _lines = CreateLines();
            if (ScrollsItself == true)
            {
                _offset = default;
            }
            ResetSelection();
            MeasureLines();
        }

        protected virtual List<DiffPreviewLine> CreateLines()
        {
            string text = DiffText;
            if (string.IsNullOrEmpty(text) == true)
            {
                return [];
            }
            return DiffPreviewLineReader.Read(text, IsUnifiedDiff);
        }

        protected virtual void MeasureLines()
        {
            _longLines.Clear();
            // The first emoji of the text can load another font, which also changes the ones measured before it.
            MeasureTextWidth();
            _textWidth = Math.Ceiling(MeasureTextWidth());
            int previousNumber = 0;
            int currentNumber = 0;
            foreach (DiffPreviewLine line in _lines)
            {
                previousNumber = Math.Max(previousNumber, line.PreviousNumber);
                currentNumber = Math.Max(currentNumber, line.CurrentNumber);
            }
            _previousNumberWidth = 0;
            if (IsUnifiedDiff == true)
            {
                _previousNumberWidth = MeasureNumberWidth(previousNumber);
            }
            _currentNumberWidth = MeasureNumberWidth(currentNumber);
            UpdateScroll();
        }

        // Adding up the widths of the characters is much faster than a layout of every line.
        private double MeasureTextWidth()
        {
            Array.Fill(_characterWidths, float.NaN);
            _pairWidths.Clear();
            double textWidth = 0;
            string text = DiffText;
            foreach (DiffPreviewLine line in _lines)
            {
                double width = 0;
                for (int position = line.Start; position < line.End; position++)
                {
                    width += GetCharacterWidth(text, position);
                }
                textWidth = Math.Max(textWidth, width);
            }
            return textWidth;
        }

        protected double GetDigitWidth()
        {
            return GetCharacterWidth("0", 0);
        }

        private double MeasureNumberWidth(int number)
        {
            double width = number.ToString(CultureInfo.InvariantCulture).Length * GetDigitWidth();
            return Math.Ceiling(Math.Max(_minimumNumberWidth, width + 2 * _numberPadding));
        }

        private double GetCharacterWidth(string text, int position)
        {
            char character = text[position];
            float width = _characterWidths[character];
            if (float.IsNaN(width) == false)
            {
                return width;
            }
            if (char.IsSurrogate(character) == true)
            {
                return GetPairWidth(text, position);
            }

            char measuredCharacter = GetMeasuredCharacter(character);
            if (measuredCharacter == character)
            {
                width = (float)MeasureWidth(character.ToString());
            }
            else
            {
                width = (float)GetCharacterWidth(measuredCharacter.ToString(), 0);
            }
            _characterWidths[character] = width;
            return width;
        }

        // Emoji and rare characters take two positions. The first one stands for both.
        private float GetPairWidth(string text, int position)
        {
            if (char.IsSurrogatePair(text, position) == false)
            {
                return 0;
            }
            int codePoint = char.ConvertToUtf32(text, position);
            if (_pairWidths.TryGetValue(codePoint, out float width) == true)
            {
                return width;
            }
            width = (float)MeasureWidth(text.Substring(position, 2));
            _pairWidths.Add(codePoint, width);
            return width;
        }

        // The syllables and the ideographs of a font have one width, and there are too many to measure each.
        private static char GetMeasuredCharacter(char character)
        {
            if (character >= '\uAC00' && character <= '\uD7A3')
            {
                return '\uAC00';
            }
            if (character >= '\u3400' && character <= '\u9FFF')
            {
                return '\u4E00';
            }
            if (_lineBreakCharacters.Contains(character) == true)
            {
                return ' ';
            }
            return character;
        }

        private double MeasureWidth(string text)
        {
            using TextLayout layout = new(text, new Typeface(FontFamily), FontSize);
            return layout.WidthIncludingTrailingWhitespace;
        }

        private Vector CoerceOffset(Vector offset)
        {
            Size extent = Extent;
            double largestX = Math.Max(0, extent.Width - _viewport.Width);
            double largestY = Math.Max(0, extent.Height - _viewport.Height);
            return new Vector(Math.Clamp(offset.X, 0, largestX), Math.Clamp(offset.Y, 0, largestY));
        }

        private Point GetPointerPosition(PointerEventArgs eventArgs)
        {
            Point position = eventArgs.GetPosition(this);
            if (ScrollsItself == true)
            {
                return position;
            }
            return position - _offset;
        }

        private void UpdateScroll()
        {
            if (ScrollsItself == false)
            {
                InvalidateMeasure();
                InvalidateVisual();
                return;
            }
            _offset = CoerceOffset(_offset);
            InvalidateVisual();
            RaiseScrollInvalidated(EventArgs.Empty);
        }

        // Rounded to the pixels of the screen, so that the text stays sharp and the selection has no gaps.
        private double GetLineTop(int lineIndex, double scale)
        {
            return LayoutHelper.RoundLayoutValue(Padding.Top + lineIndex * LineHeight - _offset.Y, scale);
        }

        private List<DiffPreviewSegment> GetSegments(int lineIndex)
        {
            DiffPreviewLine line = _lines[lineIndex];
            if (line.End - line.Start <= _maximumSegmentLength)
            {
                return [new DiffPreviewSegment(line.Start, line.End, 0)];
            }
            if (_longLines.TryGetValue(lineIndex, out List<DiffPreviewSegment> segments) == true)
            {
                return segments;
            }

            segments = [];
            string text = DiffText;
            int start = line.Start;
            double startLeft = 0;
            double left = 0;
            for (int position = line.Start; position < line.End; position++)
            {
                if (position - start >= _maximumSegmentLength)
                {
                    if (CanSplitBefore(text[position]) == true)
                    {
                        segments.Add(new DiffPreviewSegment(start, position, startLeft));
                        start = position;
                        startLeft = left;
                    }
                }
                left += GetCharacterWidth(text, position);
            }
            segments.Add(new DiffPreviewSegment(start, line.End, startLeft));
            _longLines.Add(lineIndex, segments);
            return segments;
        }

        // A mark that belongs to the character before it stays with that character.
        private static bool CanSplitBefore(char character)
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(character))
            {
                case UnicodeCategory.Surrogate:
                    return char.IsHighSurrogate(character);
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.Format:
                    return false;
                default:
                    return true;
            }
        }

        private TextLayout CreateLayout(DiffPreviewSegment segment, IBrush brush)
        {
            Typeface typeface = new(FontFamily);
            List<ValueSpan<TextRunProperties>> selected = null;
            int start = Math.Max(SelectionStart, segment.Start);
            int end = Math.Min(SelectionEnd, segment.End);
            if (start < end)
            {
                if (SelectionForegroundBrush != null)
                {
                    selected = [new ValueSpan<TextRunProperties>(start - segment.Start, end - start, new GenericTextRunProperties(typeface, FontSize, null, SelectionForegroundBrush))];
                }
            }
            return new TextLayout(GetDrawnText(segment), typeface, FontSize, brush, lineHeight: LineHeight, textStyleOverrides: selected);
        }

        private string GetDrawnText(DiffPreviewSegment segment)
        {
            string text = DiffText.Substring(segment.Start, segment.End - segment.Start);
            if (text.AsSpan().IndexOfAny(_lineBreakCharacters) < 0)
            {
                return text;
            }
            StringBuilder drawn = new(text);
            foreach (char character in _lineBreakCharacters)
            {
                drawn.Replace(character, ' ');
            }
            return drawn.ToString();
        }

        private void DrawLine(DrawingContext context, int lineIndex, double top, double bottom)
        {
            DiffPreviewLine line = _lines[lineIndex];
            IBrush brush = GetLineBrush(lineIndex);
            double origin = NumberWidth + Padding.Left - _offset.X;
            List<DiffPreviewSegment> segments = GetSegments(lineIndex);
            for (int index = 0; index < segments.Count; index++)
            {
                DiffPreviewSegment segment = segments[index];
                double left = origin + segment.Left;
                if (left > _viewport.Width)
                {
                    return;
                }
                if (index + 1 < segments.Count)
                {
                    if (origin + segments[index + 1].Left < NumberWidth)
                    {
                        continue;
                    }
                }

                using TextLayout layout = CreateLayout(segment, brush);
                DrawSelection(context, line, segment, layout, left, top, bottom);
                layout.Draw(context, new Point(left, top));
            }
        }

        private void DrawSelection(DrawingContext context, DiffPreviewLine line, DiffPreviewSegment segment, TextLayout layout, double left, double top, double bottom)
        {
            if (SelectionBrush == null)
            {
                return;
            }
            int start = Math.Max(SelectionStart, segment.Start);
            int end = Math.Min(SelectionEnd, segment.End);
            if (start < end)
            {
                foreach (Rect selected in layout.HitTestTextRange(start - segment.Start, end - start))
                {
                    context.FillRectangle(SelectionBrush, new Rect(left + selected.X, top, selected.Width, bottom - top));
                }
            }
            if (segment.End != line.End)
            {
                return;
            }
            // The end of a line is shown as one more character. Otherwise a selected empty line would not be visible.
            if (SelectionStart > line.End)
            {
                return;
            }
            if (SelectionEnd <= line.End)
            {
                return;
            }
            context.FillRectangle(SelectionBrush, new Rect(left + layout.WidthIncludingTrailingWhitespace, top, GetCharacterWidth(" ", 0), bottom - top));
        }

        private void DrawCaret(DrawingContext context, double scale)
        {
            if (HasCaret == false)
            {
                return;
            }
            if (IsFocused == false)
            {
                return;
            }
            if (HasSelection == true)
            {
                return;
            }
            if (_lines.Count == 0)
            {
                return;
            }
            int lineIndex = GetLineIndex(_activePosition);
            double left = Math.Floor(Padding.Left + GetLeft(lineIndex, _activePosition) - _offset.X);
            double top = GetLineTop(lineIndex, scale);
            context.FillRectangle(Foreground, new Rect(left, top, 1, LineHeight));
        }

        private void DrawNumber(DrawingContext context, int number, double right, double top, IBrush brush)
        {
            if (number == 0)
            {
                return;
            }
            using TextLayout layout = new(number.ToString(CultureInfo.InvariantCulture), new Typeface(FontFamily), FontSize, brush, lineHeight: LineHeight);
            layout.Draw(context, new Point(right - _numberPadding - layout.Width, top));
        }

        protected virtual IBrush GetLineBrush(int lineIndex)
        {
            if (IsUnifiedDiff == false)
            {
                return Foreground;
            }
            switch (DiffText[_lines[lineIndex].Start])
            {
                case '+':
                    return GetResourceBrush("BoughBrushDiffAdded");
                case '-':
                    return GetResourceBrush("BoughBrushDiffRemoved");
                default:
                    return GetResourceBrush("BoughBrushText");
            }
        }

        protected IBrush GetResourceBrush(string key)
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

        // The line under a point, which is past the last line when the point is below the text.
        private int GetLineIndexAt(double top)
        {
            return (int)Math.Floor((top + _offset.Y - Padding.Top) / LineHeight);
        }

        private int GetTextPosition(Point point)
        {
            if (_lines.Count == 0)
            {
                return 0;
            }
            int lineIndex = Math.Clamp(GetLineIndexAt(point.Y), 0, _lines.Count - 1);
            return GetTextPosition(lineIndex, point.X + _offset.X - NumberWidth - Padding.Left);
        }

        private int GetTextPosition(int lineIndex, double left)
        {
            List<DiffPreviewSegment> segments = GetSegments(lineIndex);
            DiffPreviewSegment segment = segments[Math.Max(0, segments.FindLastIndex(item => item.Left <= left))];
            using TextLayout layout = CreateLayout(segment, Foreground);
            return Math.Clamp(segment.Start + layout.HitTestPoint(new Point(left - segment.Left, 1)).TextPosition, segment.Start, segment.End);
        }

        // The distance of a position from the start of its line.
        private double GetLeft(int lineIndex, int position)
        {
            DiffPreviewSegment segment = GetSegment(lineIndex, position);
            int column = Math.Clamp(position, segment.Start, segment.End) - segment.Start;
            if (column == 0)
            {
                return segment.Left;
            }
            using TextLayout layout = CreateLayout(segment, Foreground);
            return segment.Left + layout.HitTestTextPosition(column).X;
        }

        private DiffPreviewSegment GetSegment(int lineIndex, int position)
        {
            List<DiffPreviewSegment> segments = GetSegments(lineIndex);
            return segments[Math.Max(0, segments.FindLastIndex(item => item.Start <= position))];
        }

        // The last line that starts at or before the position.
        private int GetLineIndex(int position)
        {
            int lower = 0;
            int upper = _lines.Count;
            while (lower < upper)
            {
                int middle = lower + (upper - lower) / 2;
                if (_lines[middle].Start <= position)
                {
                    lower = middle + 1;
                }
                else
                {
                    upper = middle;
                }
            }
            return Math.Max(0, lower - 1);
        }

        private bool TryGetSelectedLines(out int firstLine, out int lastLine)
        {
            firstLine = 0;
            lastLine = -1;
            if (HasSelection == false)
            {
                return false;
            }
            if (_lines.Count == 0)
            {
                return false;
            }
            firstLine = GetLineIndex(SelectionStart);
            // A position in a header that is not shown belongs to the next line.
            if (_lines[firstLine].NextStart <= SelectionStart)
            {
                firstLine++;
            }
            lastLine = GetLineIndex(SelectionEnd - 1);
            return firstLine <= lastLine;
        }

        private string GetText(int start, int end)
        {
            if (IsUnifiedDiff == false)
            {
                return DiffText.Substring(start, end - start);
            }
            StringBuilder text = new();
            for (int index = GetLineIndex(start); index < _lines.Count; index++)
            {
                DiffPreviewLine line = _lines[index];
                if (line.Start >= end)
                {
                    break;
                }
                int from = Math.Max(start, line.Start);
                int to = Math.Min(end, line.NextStart);
                if (from < to)
                {
                    text.Append(DiffText, from, to - from);
                }
            }
            return text.ToString();
        }

        private void ResetSelection()
        {
            _anchorLineIndex = -1;
            _pointerPressed = false;
            int start = 0;
            if (_lines.Count > 0)
            {
                start = _lines[0].Start;
            }
            SetSelection(start, start);
        }

        private void SetSelection(int anchorPosition, int activePosition)
        {
            _verticalMoveLeft = double.NaN;
            _anchorPosition = anchorPosition;
            _activePosition = activePosition;
            HasSelection = anchorPosition != activePosition;
            HasSelectedChangeLines = ContainsChangeLine();
            InvalidateVisual();
        }

        private bool ContainsChangeLine()
        {
            if (SelectWholeLines == false)
            {
                return false;
            }
            if (IsUnifiedDiff == false)
            {
                return false;
            }
            if (TryGetSelectedLines(out int firstLine, out int lastLine) == false)
            {
                return false;
            }
            for (int index = firstLine; index <= lastLine; index++)
            {
                if (IsChangeLine(index) == true)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsChangeLine(int lineIndex)
        {
            return DiffText[_lines[lineIndex].Start] != ' ';
        }

        private void ExtendSelectionToWholeLines()
        {
            if (SelectWholeLines == false)
            {
                return;
            }
            if (TryGetSelectedLines(out int firstLine, out int lastLine) == false)
            {
                return;
            }
            // A later Shift+click goes on from the line where the drag started.
            _anchorLineIndex = firstLine;
            if (_anchorPosition > _activePosition)
            {
                _anchorLineIndex = lastLine;
            }
            SetSelection(_lines[firstLine].Start, _lines[lastLine].NextStart);
        }

        private void CollapseSelectionOutside(int position)
        {
            if (position >= SelectionStart)
            {
                if (position <= SelectionEnd)
                {
                    return;
                }
            }
            SetSelection(position, position);
        }

        private bool IsNearPress(Point position)
        {
            if (Math.Abs(position.X - _pointerPressPosition.X) > _clickTolerance)
            {
                return false;
            }
            return Math.Abs(position.Y - _pointerPressPosition.Y) <= _clickTolerance;
        }

        private void SelectTo(int position)
        {
            if (IsPlainText == false)
            {
                if (_pointerExtendSelection == true)
                {
                    SelectLine(GetLineIndex(position), true);
                    return;
                }
            }
            if (_anchorWordStart < 0)
            {
                SetSelection(_anchorPosition, position);
                return;
            }
            // A drag after a double click selects whole words.
            if (position < _anchorWordStart)
            {
                SetSelection(_anchorWordEnd, GetWordStart(position));
                return;
            }
            SetSelection(_anchorWordStart, Math.Max(_anchorWordEnd, GetWordEnd(position)));
        }

        private void SelectPlainText(int position, int clickCount, bool extendSelection)
        {
            _anchorWordStart = -1;
            _anchorWordEnd = -1;
            if (clickCount == 2)
            {
                _anchorWordStart = GetWordStart(position);
                _anchorWordEnd = GetWordEnd(position);
                SetSelection(_anchorWordStart, _anchorWordEnd);
                return;
            }
            if (clickCount == 3)
            {
                SelectAll();
                _pointerPressed = false;
                return;
            }
            if (extendSelection == true)
            {
                SetSelection(_anchorPosition, position);
                return;
            }
            SetSelection(position, position);
        }

        private static bool Matches(IEnumerable<KeyGesture> gestures, KeyEventArgs eventArgs)
        {
            return gestures.Any(gesture => gesture.Matches(eventArgs));
        }

        private bool MoveByKey(PlatformHotkeyConfiguration keymap, KeyEventArgs eventArgs)
        {
            if (_lines.Count == 0)
            {
                return false;
            }
            DiffPreviewLine line = _lines[GetLineIndex(_activePosition)];
            int documentEnd = _lines[_lines.Count - 1].NextStart;
            if (Matches(keymap.MoveCursorToTheStartOfDocument, eventArgs) == true)
            {
                return MoveTo(0, false);
            }
            if (Matches(keymap.MoveCursorToTheEndOfDocument, eventArgs) == true)
            {
                return MoveTo(documentEnd, false);
            }
            if (Matches(keymap.MoveCursorToTheStartOfDocumentWithSelection, eventArgs) == true)
            {
                return MoveTo(0, true);
            }
            if (Matches(keymap.MoveCursorToTheEndOfDocumentWithSelection, eventArgs) == true)
            {
                return MoveTo(documentEnd, true);
            }
            if (Matches(keymap.MoveCursorToTheStartOfLine, eventArgs) == true)
            {
                return MoveTo(line.Start, false);
            }
            if (Matches(keymap.MoveCursorToTheEndOfLine, eventArgs) == true)
            {
                return MoveTo(line.End, false);
            }
            if (Matches(keymap.MoveCursorToTheStartOfLineWithSelection, eventArgs) == true)
            {
                return MoveTo(line.Start, true);
            }
            if (Matches(keymap.MoveCursorToTheEndOfLineWithSelection, eventArgs) == true)
            {
                return MoveTo(line.End, true);
            }

            bool extendSelection = (eventArgs.KeyModifiers & keymap.SelectionModifiers) != 0;
            bool wholeWord = (eventArgs.KeyModifiers & keymap.WholeWordTextActionModifiers) != 0;
            switch (eventArgs.Key)
            {
                case Key.Left:
                    if (wholeWord == true)
                    {
                        return MoveTo(GetPreviousWord(_activePosition), extendSelection);
                    }
                    if (extendSelection == false && HasSelection == true)
                    {
                        return MoveTo(SelectionStart, false);
                    }
                    return MoveTo(GetPreviousPosition(_activePosition), extendSelection);
                case Key.Right:
                    if (wholeWord == true)
                    {
                        return MoveTo(GetNextWord(_activePosition), extendSelection);
                    }
                    if (extendSelection == false && HasSelection == true)
                    {
                        return MoveTo(SelectionEnd, false);
                    }
                    return MoveTo(GetNextPosition(_activePosition), extendSelection);
                case Key.Up:
                    return MoveVertically(-1, extendSelection);
                case Key.Down:
                    return MoveVertically(1, extendSelection);
                default:
                    return false;
            }
        }

        private bool MoveTo(int position, bool extendSelection)
        {
            int anchorPosition = position;
            if (extendSelection == true)
            {
                anchorPosition = _anchorPosition;
            }
            SetSelection(anchorPosition, position);
            ShowPosition(position);
            return true;
        }

        // Moving through a short line keeps the distance from the left for the next line.
        private bool MoveVertically(int lineCount, bool extendSelection)
        {
            int lineIndex = GetLineIndex(_activePosition);
            double left = _verticalMoveLeft;
            if (double.IsNaN(left) == true)
            {
                left = GetLeft(lineIndex, _activePosition);
            }
            MoveTo(GetTextPosition(Math.Clamp(lineIndex + lineCount, 0, _lines.Count - 1), left), extendSelection);
            _verticalMoveLeft = left;
            return true;
        }

        private void ShowPosition(int position)
        {
            if (ScrollsItself == false)
            {
                return;
            }
            int lineIndex = GetLineIndex(position);
            double left = GetLeft(lineIndex, position);
            double top = lineIndex * LineHeight;
            double smallestX = Math.Clamp(NumberWidth + Padding.Left + left + Padding.Right - _viewport.Width, 0, left);
            double smallestY = Math.Clamp(Padding.Top + top + LineHeight + Padding.Bottom - _viewport.Height, 0, top);
            Offset = new Vector(Math.Clamp(_offset.X, smallestX, left), Math.Clamp(_offset.Y, smallestY, top));
        }

        private int GetPreviousPosition(int position)
        {
            int lineIndex = GetLineIndex(position);
            DiffPreviewLine line = _lines[lineIndex];
            if (position > line.End)
            {
                return line.End;
            }
            if (position == line.Start)
            {
                if (lineIndex == 0)
                {
                    return position;
                }
                return _lines[lineIndex - 1].End;
            }
            DiffPreviewSegment segment = GetSegment(lineIndex, position - 1);
            using TextLayout layout = CreateLayout(segment, Foreground);
            CharacterHit previous = layout.TextLines[0].GetPreviousCaretCharacterHit(new CharacterHit(position - segment.Start));
            return segment.Start + previous.FirstCharacterIndex;
        }

        private int GetNextPosition(int position)
        {
            int lineIndex = GetLineIndex(position);
            DiffPreviewLine line = _lines[lineIndex];
            if (position >= line.End)
            {
                return line.NextStart;
            }
            DiffPreviewSegment segment = GetSegment(lineIndex, position);
            using TextLayout layout = CreateLayout(segment, Foreground);
            CharacterHit next = layout.TextLines[0].GetNextCaretCharacterHit(new CharacterHit(position - segment.Start));
            return segment.Start + next.FirstCharacterIndex + next.TrailingLength;
        }

        private int GetWordStart(int position)
        {
            DiffPreviewLine line = _lines[GetLineIndex(position)];
            int start = Math.Min(position, line.End);
            if (start == line.End)
            {
                if (start == line.Start)
                {
                    return start;
                }
                start--;
            }
            int kind = GetWordKind(DiffText[start]);
            while (start > line.Start && GetWordKind(DiffText[start - 1]) == kind)
            {
                start--;
            }
            return start;
        }

        private int GetWordEnd(int position)
        {
            DiffPreviewLine line = _lines[GetLineIndex(position)];
            int end = Math.Min(position, line.End);
            if (end == line.End)
            {
                return end;
            }
            int kind = GetWordKind(DiffText[end]);
            while (end < line.End && GetWordKind(DiffText[end]) == kind)
            {
                end++;
            }
            return end;
        }

        private int GetPreviousWord(int position)
        {
            DiffPreviewLine line = _lines[GetLineIndex(position)];
            if (position == line.Start)
            {
                return GetPreviousPosition(position);
            }
            int start = Math.Min(position, line.End);
            while (start > line.Start && GetWordKind(DiffText[start - 1]) == 0)
            {
                start--;
            }
            if (start == line.Start)
            {
                return start;
            }
            return GetWordStart(start - 1);
        }

        private int GetNextWord(int position)
        {
            DiffPreviewLine line = _lines[GetLineIndex(position)];
            if (position >= line.End)
            {
                return line.NextStart;
            }
            int end = GetWordEnd(position);
            while (end < line.End && GetWordKind(DiffText[end]) == 0)
            {
                end++;
            }
            return end;
        }

        // Zero for spaces, one for letters and digits, two for the other characters.
        private static int GetWordKind(char character)
        {
            if (char.IsWhiteSpace(character) == true)
            {
                return 0;
            }
            if (char.IsLetterOrDigit(character) == true)
            {
                return 1;
            }
            if (character == '_')
            {
                return 1;
            }
            if (char.IsSurrogate(character) == true)
            {
                return 1;
            }
            return 2;
        }
    }
}
