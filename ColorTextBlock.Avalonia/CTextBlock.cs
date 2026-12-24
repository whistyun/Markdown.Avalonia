
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Metadata;
using Avalonia.Rendering.Composition;
using Avalonia.Utilities;
using Avalonia.VisualTree;
using ColorTextBlock.Avalonia.Geometries;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

namespace ColorTextBlock.Avalonia
{
    /// <summary>
    /// TextBlock to enables character-by-character decoration.
    /// </summary>
    // 文字ごとの装飾を可能とするTextBlock
    public class CTextBlock : Control, ITextPointerHandleable
    {
        /// <summary>
        /// Use for adjusting vertical position between CTextBlocks. e.g. between a list marker and a list item.
        /// </summary>
        // リストマーカーと項目の縦位置の調整といった、CTextBlock間で文字の位置調整に使用します。
        private static readonly StyledProperty<double> BaseHeightProperty =
            AvaloniaProperty.Register<CTextBlock, double>("BaseHeight");

        /// <summary>
        /// Use to indicate the height of each lines. If this value is NaN, the height is calculated by content.
        /// </summary>
        /// <seealso cref="LineHeight"/>
        // 一行の高さ指定の為に使用します。指定がない(NaN)の場合、コンテンツによって行の高さが決まります。
        public static readonly StyledProperty<double> LineHeightProperty =
            AvaloniaProperty.Register<CTextBlock, double>(nameof(LineHeight), defaultValue: Double.NaN);

        /// <summary>
        /// Line to line spacing.
        /// </summary>
        /// <seealso cref="LineSpacing"/>
        // 行間の幅
        public static readonly StyledProperty<double> LineSpacingProperty =
            AvaloniaProperty.Register<CTextBlock, double>(nameof(LineSpacing), defaultValue: 0);

        /// <summary>
        /// The brush of background.
        /// </summary>
        /// <seealso cref="Background"/>
        public static readonly StyledProperty<IBrush?> BackgroundProperty =
            Border.BackgroundProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// The brush of characters.
        /// </summary>
        /// <seealso cref="Foreground"/>
        public static readonly StyledProperty<IBrush?> ForegroundProperty =
            TextBlock.ForegroundProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// The font family of characters
        /// </summary>
        /// <seealso cref="FontFamily"/>
        public static readonly StyledProperty<FontFamily> FontFamilyProperty =
            TextBlock.FontFamilyProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// The font weight of characters
        /// </summary>
        /// <seealso cref="FontWeight"/>
        public static readonly StyledProperty<FontWeight> FontWeightProperty =
            TextBlock.FontWeightProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// The font size of characters
        /// </summary>
        /// <seealso cref="FontSize"/>
        public static readonly StyledProperty<double> FontSizeProperty =
            TextBlock.FontSizeProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// The font style of characters
        /// </summary>
        /// <seealso cref="FontStyle"/>
        public static readonly StyledProperty<FontStyle> FontStyleProperty =
            TextBlock.FontStyleProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// Use to indicate the vertical position of text within line.
        /// For example, it is used to align text to the top or to the bottom.
        /// </summary>
        /// <seealso cref="TextVerticalAlignment"/>
        // テキストを上揃えで描画するか下揃えで描画するか指定します。
        public static readonly StyledProperty<TextVerticalAlignment> TextVerticalAlignmentProperty =
            AvaloniaProperty.Register<CTextBlock, TextVerticalAlignment>(
                nameof(TextVerticalAlignment),
                defaultValue: TextVerticalAlignment.Base,
                inherits: true);

        /// <summary>
        /// Use to indicate the mode of text wrapping.
        /// </summary>
        /// <seealso cref="TextWrapping"/>
        public static readonly StyledProperty<TextWrapping> TextWrappingProperty =
            AvaloniaProperty.Register<CTextBlock, TextWrapping>(nameof(TextWrapping), defaultValue: TextWrapping.Wrap);

        /// <summary>
        /// Contents to be displayed.
        /// </summary>
        /// <seealso cref="Content"/>
        public static readonly DirectProperty<CTextBlock, AvaloniaList<CInline>> ContentProperty =
            AvaloniaProperty.RegisterDirect<CTextBlock, AvaloniaList<CInline>>(
                nameof(Content),
                    o => o.Content,
                    (o, v) => o.Content = v);

        public static readonly StyledProperty<IBrush?> SelectionBrushProperty =
            SelectableTextBlock.SelectionBrushProperty.AddOwner<CTextBlock>();

        /// <summary>
        /// Horizontal text alignment.
        /// </summary>
        /// <seealso cref="TextAlignment"/>
        public static readonly StyledProperty<TextAlignment> TextAlignmentProperty =
            AvaloniaProperty.Register<CTextBlock, TextAlignment>(
                nameof(TextAlignment), defaultValue: TextAlignment.Left);

        static CTextBlock()
        {
            ClipToBoundsProperty.OverrideDefaultValue<CTextBlock>(true);

            AffectsRender<CTextBlock>(
                BackgroundProperty,
                TextBlock.ForegroundProperty,
                TextBlock.FontWeightProperty,
                TextBlock.FontSizeProperty,
                TextBlock.FontStyleProperty);
        }

        private double _computedBaseHeight;
        private AvaloniaList<CInline> _content;
        private Size _constraint;
        private Size _measured;
        private readonly List<CGeometry> _metries;
        private readonly List<LineInfo> _lines;
        private readonly List<CInlineUIContainer> _containers;
        private CGeometry? _entered;
        private CGeometry? _pressed;
        private string? _text;
        private bool _measureRequested;

        private TextPointer? _beginSelect;
        private List<CGeometry> _intermediates = new();
        private TextPointer? _endSelect;


        public Selection? Selection =>
            _beginSelect is PhysicalTextPointer beginPhysical && _endSelect is PhysicalTextPointer endPhysical ?
                new Selection(beginPhysical.Index, endPhysical.Index) :
                null;

        /// <summary>
        /// The brush of background.
        /// </summary>
        public IBrush? Background
        {
            get { return GetValue(BackgroundProperty); }
            set { SetValue(BackgroundProperty, value); }
        }

        /// <summary>
        /// The brush of characters.
        /// </summary>
        public IBrush? Foreground
        {
            get { return GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        /// <summary>
        /// The font family of characters
        /// </summary>
        public FontFamily FontFamily
        {
            get { return GetValue(FontFamilyProperty); }
            set { SetValue(FontFamilyProperty, value); }
        }

        /// <summary>
        /// The font size of characters
        /// </summary>
        public double FontSize
        {
            get { return GetValue(FontSizeProperty); }
            set { SetValue(FontSizeProperty, value); }
        }

        /// <summary>
        /// The font style of characters
        /// </summary>
        public FontStyle FontStyle
        {
            get { return GetValue(FontStyleProperty); }
            set { SetValue(FontStyleProperty, value); }
        }

        /// <summary>
        /// The font weight of characters
        /// </summary>
        public FontWeight FontWeight
        {
            get { return GetValue(FontWeightProperty); }
            set { SetValue(FontWeightProperty, value); }
        }

        /// <summary>
        /// Use to indicate the mode of text wrapping.
        /// </summary>
        public TextWrapping TextWrapping
        {
            get { return GetValue(TextWrappingProperty); }
            set { SetValue(TextWrappingProperty, value); }
        }

        /// <summary>
        /// Horizontal text alignment.
        /// </summary>
        public TextAlignment TextAlignment
        {
            get { return GetValue(TextAlignmentProperty); }
            set { SetValue(TextAlignmentProperty, value); }
        }

        /// <summary>
        /// Use to indicate the vertical position of text within line.
        /// For example, it is used to align text to the top or to the bottom.
        /// </summary>
        public TextVerticalAlignment TextVerticalAlignment
        {
            get { return GetValue(TextVerticalAlignmentProperty); }
            set { SetValue(TextVerticalAlignmentProperty, value); }
        }

        /// <summary>
        /// Use to indicate the height of each lines. If this value is NaN, the height is calculated by content.
        /// </summary>
        public double LineHeight
        {
            get { return GetValue(LineHeightProperty); }
            set { SetValue(LineHeightProperty, value); }
        }

        /// <summary>
        /// Line to line spacing.
        /// </summary>
        public double LineSpacing
        {
            get { return GetValue(LineSpacingProperty); }
            set { SetValue(LineSpacingProperty, value); }
        }

        /// <summary>
        /// Contents to be displayed.
        /// </summary>
        [Content]
        public AvaloniaList<CInline> Content
        {

            get => _content;
            set
            {
                var olds = _content;

                if (SetAndRaise(ContentProperty, ref _content, value))
                {
                    olds.CollectionChanged -= ContentCollectionChangedd;

                    DetachChildren(olds);
                    AttachChildren(_content);

                    _content.CollectionChanged += ContentCollectionChangedd;
                }
            }
        }

        /// <summary>
        /// Textual presentation of content.
        /// </summary>
        public string Text
        {
            get => _text ??= String.Join("", Content.Select(c => c.AsString()));
        }

        public IBrush? SelectionBrush
        {
            get => GetValue(SelectionBrushProperty);
            set => SetValue(SelectionBrushProperty, value);
        }


        public CTextBlock()
        {
            _content = new AvaloniaList<CInline>();
            _content.CollectionChanged += ContentCollectionChangedd;

            _metries = new List<CGeometry>();
            _lines = new List<LineInfo>();
            _containers = new List<CInlineUIContainer>();

            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        }

        public CTextBlock(string text) : this()
        {
            _content.Add(new CRun() { Text = text });
        }

        public CTextBlock(params CInline[] inlines) : this((IEnumerable<CInline>)inlines)
        {
        }

        public CTextBlock(IEnumerable<CInline> inlines) : this()
        {
            _content.AddRange(inlines);
        }

        #region pointer event

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);

            if (_entered is not null)
            {
                _entered.OnMouseLeave?.Invoke(this);
                _entered = null;
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);

            Point point = e.GetPosition(this);

            if (_entered is not null)
            {
                var relX = point.X - _entered.Left;
                var relY = point.Y - _entered.Top;

                if (!isEntered(_entered))
                {
                    _entered.OnMouseLeave?.Invoke(this);
                    _entered = null;
                }
                else return;
            }

            foreach (CGeometry metry in _metries)
            {
                if (isEntered(metry))
                {
                    metry.OnMouseEnter?.Invoke(this);
                    _entered = metry;
                    break;
                }
            }

            bool isEntered(CGeometry metry)
            {
                var relX = point.X - metry.Left;
                var relY = point.Y - metry.Top;

                return 0 <= relX && relX <= metry.Width
                    && 0 <= relY && relY <= metry.Height;
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                Point point = e.GetPosition(this);

                foreach (CGeometry metry in _metries)
                {
                    if ((metry.OnMousePressed is not null || metry.OnMouseReleased is not null) && isEntered(metry))
                    {
                        metry.OnMousePressed?.Invoke(this);
                        _pressed = metry;
                        e.Handled = true;
                        return;
                    }
                }

                bool isEntered(CGeometry metry)
                {
                    var relX = point.X - metry.Left;
                    var relY = point.Y - metry.Top;

                    return 0 <= relX && relX <= metry.Width
                        && 0 <= relY && relY <= metry.Height;
                }
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);

            if (_pressed is not null && e.InitialPressMouseButton == MouseButton.Left)
            {
                e.Handled = true;
                _pressed.OnMouseReleased?.Invoke(this);

                Point point = e.GetPosition(this);
                var relX = point.X - _pressed.Left;
                var relY = point.Y - _pressed.Top;

                if (0 <= relX && relX <= _pressed.Width
                    && 0 <= relY && relY <= _pressed.Height)
                {
                    _pressed.OnClick?.Invoke(this);
                }

                _pressed = null;
            }
        }

        #endregion

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            switch (change.Property.Name)
            {
                case nameof(Content):
                case nameof(TextBlock.FontSize):
                case nameof(TextBlock.FontStyle):
                case nameof(TextBlock.FontWeight):
                case nameof(TextWrapping):
                case nameof(Bounds):
                case nameof(TextVerticalAlignment):
                case nameof(LineHeight):
                case nameof(LineSpacing):
                    OnMeasureSourceChanged();
                    break;

                case nameof(BaseHeightProperty):
                    if (_computedBaseHeight != GetValue(BaseHeightProperty))
                    {
                        _measureRequested = true;
                        InvalidateMeasure();
                        InvalidateArrange();
                    }
                    break;
            }
        }

        public void ObserveBaseHeightOf(CTextBlock target)
        {
            if (target is not null)
                this.Bind(BaseHeightProperty, target.GetBindingObservable(BaseHeightProperty));
        }

        private void ContentCollectionChangedd(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Reset:
                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems is not null)
                        DetachChildren(e.OldItems.Cast<CInline>());
                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (e.OldItems is not null)
                        DetachChildren(e.OldItems.Cast<CInline>());

                    if (e.NewItems is not null)
                        AttachChildren(e.NewItems.Cast<CInline>());
                    break;

                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems is not null)
                        AttachChildren(e.NewItems.Cast<CInline>());
                    break;
            }
        }

        /// <summary>
        /// Add CInline to LogicalChildren to inherit the value of AvaloniaProperty.
        /// And add Control, which is haved by CInlineUIContainer, to VisualChildren.
        /// </summary>
        private void AttachChildren(IEnumerable<CInline> newItems)
        {
            foreach (CInline item in newItems)
            {
                LogicalChildren.Add(item);
                AttachForVisual(item);
            }

            void AttachForVisual(CInline item)
            {
                if (item is CInlineUIContainer container)
                {
                    var content = container.Content;
                    if (content is null) return;

                    var visparent = content.GetVisualParent();
                    if (visparent is CTextBlock cblock)
                    {
                        cblock.VisualChildren.Remove(content);
                        cblock.LogicalChildren.Remove(content);
                    }
                    else if (visparent is object)
                    {
                        Debug.Print("Control has another parent");
                        return;
                    }

                    VisualChildren.Add(content);
                    LogicalChildren.Add(content);

                    _containers.Add(container);
                }
                else if (item is CSpan span)
                    foreach (var child in span.Content)
                        AttachForVisual(child);
            }
        }

        /// <summary>
        /// Remove CInline to LogicalChildren to inherit the value of AvaloniaProperty.
        /// And remove Control, which is haved by CInlineUIContainer, to VisualChildren.
        /// </summary>
        private void DetachChildren(IEnumerable<CInline> removeItems)
        {
            foreach (CInline item in removeItems)
            {
                LogicalChildren.Remove(item);
                DetachForVisual(item);
            }

            void DetachForVisual(CInline item)
            {
                if (item is CInlineUIContainer container)
                {
                    var content = container.Content;
                    if (content is null) return;

                    VisualChildren.Remove(content);
                    LogicalChildren.Remove(content);

                    _containers.Remove(container);
                }
                else if (item is CSpan span)
                    foreach (var child in span.Content)
                        DetachForVisual(child);
            }
        }

        internal void OnMeasureSourceChanged()
        {
            SetValue(BaseHeightProperty, default);
            _measureRequested = true;
            InvalidateMeasure();
            InvalidateArrange();
        }

        private void RepaintRequested()
        {
            InvalidateVisual();
        }

        /// <summary>
        /// Check to see if the arrangement size is different from the size of measuring.
        /// </summary>
        // 配置領域が寸法計算時に与えられた領域より広すぎるもしくは狭すぎないか確認します。
        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_measured.Width > finalSize.Width)
            {
                finalSize = finalSize.WithWidth(Math.Ceiling(_measured.Width));
            }
            foreach (var container in _containers)
            {
                var indicator = container.Indicator;
                if (indicator is null) continue;

                indicator.Control.Arrange(new Rect(indicator.Left, indicator.Top, indicator.Width, indicator.Height));
            }
            if (AreClose(_constraint.Width, finalSize.Width))
            {
                return finalSize;
            }

            _constraint = new Size(finalSize.Width, Double.PositiveInfinity);
            _measured = UpdateGeometry();

            return finalSize;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (_measured.Width == 0d || !AreClose(availableSize.Width, _constraint.Width) || _measureRequested)
            {
                _measureRequested = false;
                _constraint = availableSize;
                _measured = UpdateGeometry();
            }

            InvalidateArrange();

            return _measured;
        }

        private static bool AreClose(double v1, double v2)
        {
            if (v1 == v2) return true;
            double eps = (Math.Abs(v1) + Math.Abs(v2) + 10.0) * 2.2204460492503131e-016;
            double diff = Math.Abs(v1 - v2);
            return diff < eps;
        }

        private Size UpdateGeometry()
        {
            _metries.Clear();
            _lines.Clear();

            double entireWidth = _constraint.Width;
            if (Double.IsInfinity(_constraint.Width) && Bounds.Width != 0)
                entireWidth = Bounds.Width;


            double width = 0;
            double height = 0;

            // measure & split by linebreak
            var reqHeight = GetValue(BaseHeightProperty);
            var entireLineHeight = LineHeight;
            {
                LineInfo? now = null;

                double remainWidth = entireWidth;

                foreach (CInline inline in Content)
                {
                    IEnumerable<CGeometry> inlineGeometry =
                        inline.Measure(
                            (TextWrapping == TextWrapping.NoWrap) ? Double.PositiveInfinity : entireWidth,
                            (TextWrapping == TextWrapping.NoWrap) ? Double.PositiveInfinity : remainWidth);

                    foreach (CGeometry metry in inlineGeometry)
                    {
                        if (now is null)
                        {
                            _lines.Add(now = new LineInfo());
                            if (_lines.Count == 1)
                                now.RequestBaseHeight = reqHeight;
                        }

                        if (now.Add(metry))
                        {
                            if (!Double.IsNaN(entireLineHeight))
                                now.OverwriteHeight(entireLineHeight);

                            width = Math.Max(width, now.Width);
                            height += now.Height;

                            now = null;
                            remainWidth = entireWidth;
                        }
                        else remainWidth -= metry.Width;
                    }
                }

                if (now is not null)
                {
                    if (!Double.IsNaN(entireLineHeight))
                        now.OverwriteHeight(entireLineHeight);

                    width = Math.Max(width, now.Width);
                    height += now.Height;
                }
            }

            if (_lines.Count > 0)
            {
                _computedBaseHeight = _lines[0].BaseHeight;
                SetValue(BaseHeightProperty, _lines[0].BaseHeight);
            }

            var lineSpc = LineSpacing;
            height += lineSpc * (_lines.Count - 1);

            // set position
            {
                var topOffset = 0d;
                var leftOffset = 0d;

                foreach (LineInfo lineInf in _lines)
                {
                    lineInf.Top = topOffset;

                    switch (TextAlignment)
                    {
                        case TextAlignment.Left:
                            leftOffset = 0d;
                            break;
                        case TextAlignment.Center:
                            leftOffset = (entireWidth - lineInf.Width) / 2;
                            break;
                        case TextAlignment.Right:
                            leftOffset = entireWidth - lineInf.Width;
                            break;
                    }

                    foreach (CGeometry metry in lineInf.Metries)
                    {
                        metry.Left = leftOffset;
                        switch (metry.TextVerticalAlignment)
                        {
                            case TextVerticalAlignment.Top:
                                metry.Top = topOffset;
                                break;
                            case TextVerticalAlignment.Center:
                                metry.Top = topOffset + (lineInf.Height - metry.Height) / 2;
                                break;
                            case TextVerticalAlignment.Bottom:
                                metry.Top = topOffset + lineInf.Height - metry.Height;
                                break;
                            case TextVerticalAlignment.Base:
                                metry.Top = topOffset + lineInf.BaseHeight - metry.BaseHeight;
                                break;
                        }

                        leftOffset += metry.Width;

                        _metries.Add(metry);
                        metry.Arranged();
                    }

                    topOffset += lineInf.Height + lineSpc;
                }
            }

            foreach (CGeometry metry in _metries) metry.RepaintRequested += RepaintRequested;

            if (_beginSelect is PhysicalTextPointer beginPhysical && _endSelect is PhysicalTextPointer endPhysical)
            {
                Select(beginPhysical.Index, endPhysical.Index);
            }

            return new Size(width, height);
        }

        public override void Render(DrawingContext context)
        {
            if (Background is not null)
            {
                context.FillRectangle(Background, new Rect(0, 0, Bounds.Width, Bounds.Height));
            }

            // The backgrounds of the runs are painted before the selection, otherwise a run
            // with its own background (inline code for example) would hide the selection.
            foreach (var metry in _metries)
            {
                metry.RenderBackground(context);
            }

            IBrush select = SelectionBrush ?? Brushes.Cyan;
            List<Rect>? fillAfter = null;

            if (TryGetSelectionRange(out int selBegin, out int selEnd))
            {
                fillAfter = new List<Rect>();

                int offset = 0;
                foreach (var metry in _metries)
                {
                    int length = metry.CaretLength;
                    int metryBegin = offset;
                    int metryEnd = offset + length;
                    offset = metryEnd;

                    if (metryEnd <= selBegin || metryBegin >= selEnd)
                        continue;

                    // The part of the run that is selected, as an offset inside the run.
                    int from = Math.Max(selBegin, metryBegin) - metryBegin;
                    int to = Math.Min(selEnd, metryEnd) - metryBegin;

                    Rect rct;
                    if (from <= 0 && to >= length)
                    {
                        rct = new Rect(metry.Left, metry.Top, metry.Width, metry.Height);
                    }
                    else
                    {
                        double left = metry.Left + GetOffsetDistance(metry, from);
                        double right = metry.Left + GetOffsetDistance(metry, to);
                        rct = new Rect(left, metry.Top, right - left, metry.Height);
                    }

                    if (IsTextGeometry(metry))
                    {
                        context.FillRectangle(select, rct);
                    }
                    else
                    {
                        fillAfter.Add(rct);
                    }
                }
            }

            foreach (var metry in _metries)
            {
                metry.Render(context);
            }

            if (fillAfter is not null)
            {
                if (select is ISolidColorBrush colorBrush)
                {
                    var selectFill = new SolidColorBrush(colorBrush.Color, .5);
                    foreach (var fillRct in fillAfter)
                    {
                        context.FillRectangle(selectFill, fillRct);
                    }
                }
                else
                {
                    foreach (var fillRct in fillAfter)
                    {
                        var pen = new Pen(select, 2);
                        var rct = new Rect(fillRct.Left - 1, fillRct.Top - 1, fillRct.Width + 2, fillRct.Height + 2);
                        context.DrawRectangle(pen, rct);
                    }
                }
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new CTextBlockAutomationPeer(this);
        }

        public void Select(int begin, int end)
        {
            int beginBack = begin;
            int endBack = end;

            TextPointer beginPointer = LogicalTextPointer.Home;
            TextPointer endPointer = LogicalTextPointer.End;
            for (var i = 0; i < _metries.Count; ++i)
            {
                var metry = _metries[i];
                var caretLength = metry.CaretLength;

                if (begin < caretLength || (i == _metries.Count - 1 && begin == caretLength))
                {
                    beginPointer = metry.CalcuatePointerFrom(begin).Wrap(this, beginBack - begin);
                    begin = Int32.MaxValue;
                }
                else begin -= caretLength;

                if (end < caretLength || (i == _metries.Count - 1 && end == caretLength))
                {
                    endPointer = metry.CalcuatePointerFrom(end).Wrap(this, endBack - end);
                    if (endPointer is PhysicalTextPointer endPhysical && endBack != endPhysical.Index)
                        throw new Exception();
                    end = Int32.MaxValue;
                }
                else end -= caretLength;
            }

            ComplementIntermediate(beginPointer, endPointer);
            InvalidateVisual();
        }

        public void Select(TextPointer begin, TextPointer end)
        {
            // The selection is always stored from the earlier to the later position, so that
            // the painted highlight and the copied text always cover the same range.
            if (begin is PhysicalTextPointer beginPhysical
                && end is PhysicalTextPointer endPhysical
                && beginPhysical.Index > endPhysical.Index)
            {
                (begin, end) = (end, begin);
            }

            ComplementIntermediate(begin, end);
            InvalidateVisual();
        }

        private void ComplementIntermediate(TextPointer beginPointer, TextPointer endPointer)
        {
            _beginSelect = beginPointer;
            _endSelect = endPointer;
            _intermediates.Clear();

            var beginPhysical = _beginSelect as PhysicalTextPointer;
            var endPhysical = _endSelect as PhysicalTextPointer;

            if (beginPhysical is null || endPhysical is null)
                return;

            bool bgn = false;
            bool end = false;

            foreach (var metry in _metries)
            {
                bool hitB = false;
                bool hitE = false;
                bgn |= (hitB = ReferenceEquals(metry, beginPhysical.Geometry));
                end |= (hitE = ReferenceEquals(metry, endPhysical.Geometry));

                if (bgn && end) break;

                if (hitB | hitE) continue;

                if (bgn | end)
                {
                    _intermediates.Add(metry);
                }
            }
        }

        /// <summary>
        /// The selected range, as offsets into the text of the block.
        /// <para>
        /// The offsets are the position of the pointers in the text, so they are independent
        /// of the run the pointer belongs to: a paragraph that mixes inline styles is split
        /// into several runs and every run has its own geometry.
        /// </para>
        /// </summary>
        private bool TryGetSelectionRange(out int begin, out int end)
        {
            begin = 0;
            end = 0;

            var beginPhysical = _beginSelect as PhysicalTextPointer;
            var endPhysical = _endSelect as PhysicalTextPointer;

            if (beginPhysical is null || endPhysical is null)
                return false;

            begin = Math.Min(beginPhysical.Index, endPhysical.Index);
            end = Math.Max(beginPhysical.Index, endPhysical.Index);

            return true;
        }

        /// <summary>
        /// The text of a run between two offsets, counted from the start of the run.
        /// </summary>
        private static string GetGeometryText(CGeometry metry, int from, int to)
        {
            if (metry is TextLineGeometry tlg)
            {
                return tlg.Text.Substring(tlg.Line.FirstTextSourceIndex + from, to - from);
            }

            if (metry is DecoratorGeometry dg)
            {
                var buffer = new StringBuilder();

                int offset = 0;
                foreach (var target in dg.Targets)
                {
                    int length = target.CaretLength;
                    int targetBegin = offset;
                    int targetEnd = offset + length;
                    offset = targetEnd;

                    if (targetEnd <= from || targetBegin >= to)
                        continue;

                    buffer.Append(GetGeometryText(
                        target,
                        Math.Max(from, targetBegin) - targetBegin,
                        Math.Min(to, targetEnd) - targetBegin));
                }

                return buffer.ToString();
            }

            return string.Empty;
        }

        /// <summary>
        /// The distance between the left edge of a run and the given offset inside that run.
        /// </summary>
        private static double GetOffsetDistance(CGeometry metry, int offset)
        {
            if (metry is TextLineGeometry tlg)
            {
                return tlg.Line.GetDistanceFromCharacterHit(
                    new CharacterHit(tlg.Line.FirstTextSourceIndex + offset));
            }

            if (metry is DecoratorGeometry dg)
            {
                double distance = 0;

                int acc = 0;
                foreach (var target in dg.Targets)
                {
                    int length = target.CaretLength;

                    if (offset <= acc + length)
                        return distance + GetOffsetDistance(target, offset - acc);

                    acc += length;
                    distance += target.Width;
                }

                return distance;
            }

            return 0;
        }

        /// <summary>
        /// Whether the run paints text. A run that only holds a control or a line break
        /// marker must not be painted with the selection brush.
        /// </summary>
        private static bool IsTextGeometry(CGeometry metry)
        {
            if (metry is TextLineGeometry)
                return true;

            if (metry is DecoratorGeometry dg)
                return dg.Targets.Any(IsTextGeometry);

            return false;
        }


        public void ClearSelection()
        {
            _beginSelect = null;
            _endSelect = null;
            _intermediates.Clear();
            InvalidateVisual();
        }

        public TextPointer CalcuatePointerFrom(double x, double y)
        {
            if (y < 0)
            {
                return GetBegin();
            }

            int indexAdd = 0;
            foreach (var line in _lines)
            {
                if (y <= line.Top + line.Height)
                {
                    foreach (var target in line.Metries)
                    {
                        if (x <= target.Left + target.Width)
                        {
                            return target.CalcuatePointerFrom(x, y)
                                         .Wrap(this, indexAdd);
                        }
                        else
                        {
                            indexAdd += target.CaretLength;
                        }
                    }
                }
                else
                {
                    indexAdd += line.Metries.Sum(t => t.CaretLength);
                }
            }

            return GetEnd();
        }

        public TextPointer CalcuatePointerFrom(int index)
        {
            if (index < 0)
                throw new ArgumentOutOfRangeException(nameof(index));

            foreach (var metry in _metries)
            {
                var caretLength = metry.CaretLength;

                if (index < caretLength)
                {
                    return metry.CalcuatePointerFrom(index);
                }
                else index -= caretLength;
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }

        public TextPointer GetBegin()
        {
            if (_metries.Count != 0)
            {
                return _metries[0].GetBegin().Wrap(this, 0);
            }
            else
            {
                return LogicalTextPointer.Home;
            }
        }

        public TextPointer GetEnd()
        {
            if (_metries.Count != 0)
            {
                var pointer = _metries[_metries.Count - 1].GetEnd();

                int indexAdd = _metries.Take(_metries.Count - 1).Sum(t => t.CaretLength);
                return pointer.Wrap(this, indexAdd);
            }
            else
            {
                return LogicalTextPointer.End;
            }
        }

        public string GetSelectedText()
        {
            if (!TryGetSelectionRange(out int selBegin, out int selEnd))
                return string.Empty;

            var buffer = new StringBuilder();

            int offset = 0;
            foreach (var metry in _metries)
            {
                int length = metry.CaretLength;
                int metryBegin = offset;
                int metryEnd = offset + length;
                offset = metryEnd;

                if (metryEnd <= selBegin || metryBegin >= selEnd)
                    continue;

                // The part of the run that is selected, as an offset inside the run.
                int from = Math.Max(selBegin, metryBegin) - metryBegin;
                int to = Math.Min(selEnd, metryEnd) - metryBegin;

                buffer.Append(GetGeometryText(metry, from, to));
            }

            return buffer.ToString();
        }
    }




    public class Selection
    {
        public int From { get; }
        public int To { get; }
        public Selection(int f, int t)
        {
            From = f;
            To = t;
        }
    }

    class LineInfo
    {
        public List<CGeometry> Metries = new();

        public double RequestBaseHeight;
        private double BaseHeight1;
        private double BaseHeight2;

        private double _height;
        private double _dheightTop;
        private double _dheightBtm;

        public double Top { get; internal set; }
        public double Width { private set; get; }
        public double Height => Math.Max(_height, _dheightTop + _dheightBtm);
        public double BaseHeight => Math.Max(RequestBaseHeight, BaseHeight1 != 0 ? BaseHeight1 : BaseHeight2);

        public bool Add(CGeometry metry)
        {
            Metries.Add(metry);

            Width += metry.Width;

            switch (metry.TextVerticalAlignment)
            {
                case TextVerticalAlignment.Base:
                    Max(ref BaseHeight1, metry.BaseHeight);
                    Max(ref _dheightTop, metry.BaseHeight);
                    Max(ref _dheightBtm, metry.Height - metry.BaseHeight);
                    break;

                case TextVerticalAlignment.Top:
                    Max(ref BaseHeight1, metry.BaseHeight);
                    Max(ref _height, metry.Height);
                    break;

                case TextVerticalAlignment.Center:
                    Max(ref BaseHeight1, metry.Height / 2);
                    Max(ref _height, metry.Height);
                    break;

                case TextVerticalAlignment.Bottom:
                    Max(ref BaseHeight2, metry.BaseHeight);
                    Max(ref _height, metry.Height);
                    break;

                default:
                    Throw("sorry library manager forget to modify.");
                    break;
            }

            return metry.LineBreak;
        }

        public void OverwriteHeight(double height)
        {
            _height = height;
            _dheightBtm = _dheightTop = 0;
        }

        private static void Max(ref double v1, double v2) => v1 = Math.Max(v1, v2);
        private static void Throw(string msg) => throw new InvalidOperationException(msg);
    }
}
