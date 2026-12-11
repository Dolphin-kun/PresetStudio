using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PresetStudio.View
{
    /// <summary>
    /// パターンの〇を折り返して並べるパネル。入りきらないときはページに分け、最後の枠に隠れている数（+N）を出す。
    /// 表示中のパターン（CurrentIndex）があるページを出すので、Ctrl + ホイールで切り替えると次のページへ進む
    /// </summary>
    internal sealed class PatternDotPanel : Panel
    {
        public static readonly DependencyProperty CurrentIndexProperty = DependencyProperty.Register(
            nameof(CurrentIndex), typeof(int), typeof(PatternDotPanel),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

        /// <summary>表示中のパターンの位置（〇の並びの中の順番）</summary>
        public int CurrentIndex
        {
            get => (int)GetValue(CurrentIndexProperty);
            set => SetValue(CurrentIndexProperty, value);
        }

        private int firstShown;
        private int shownCount;
        private int hiddenCount;
        private int columns = 1;
        private Size cell = new(16, 16);

        public PatternDotPanel()
        {
            // 隠した〇はパネルの外に置くので、はみ出た分は切る
            ClipToBounds = true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var count = InternalChildren.Count;
            var width = 0.0;
            var height = 0.0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                width = Math.Max(width, child.DesiredSize.Width);
                height = Math.Max(height, child.DesiredSize.Height);
            }

            if (count == 0 || width <= 0 || height <= 0)
            {
                firstShown = shownCount = hiddenCount = 0;
                return default;
            }

            cell = new Size(width, height);
            columns = double.IsInfinity(availableSize.Width) ? count : Math.Max(1, (int)(availableSize.Width / width));
            var rows = double.IsInfinity(availableSize.Height) ? (count + columns - 1) / columns : Math.Max(1, (int)(availableSize.Height / height));
            var capacity = columns * rows;

            if (count <= capacity)
            {
                firstShown = 0;
                shownCount = count;
                hiddenCount = 0;
            }
            else
            {
                // 最後の 1 枠を「+N」に使い、残りの枠ごとにページを分ける。1 枠しかなければ表示中の〇だけ出す
                var pageSize = capacity >= 2 ? capacity - 1 : 1;
                var current = Math.Clamp(CurrentIndex, 0, count - 1);
                firstShown = current / pageSize * pageSize;
                shownCount = Math.Min(pageSize, count - firstShown);
                hiddenCount = capacity >= 2 ? count - shownCount : 0;
            }

            var slots = shownCount + (hiddenCount > 0 ? 1 : 0);
            var usedColumns = Math.Min(slots, columns);
            var usedRows = (slots + columns - 1) / columns;
            return new Size(usedColumns * width, usedRows * height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            for (var i = 0; i < InternalChildren.Count; i++)
            {
                var slot = i - firstShown;
                var rect = slot >= 0 && slot < shownCount
                    ? new Rect(slot % columns * cell.Width, slot / columns * cell.Height, cell.Width, cell.Height)
                    : new Rect(finalSize.Width + cell.Width, 0, cell.Width, cell.Height);
                InternalChildren[i].Arrange(rect);
            }

            InvalidateVisual();
            return finalSize;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (hiddenCount <= 0)
                return;

            var text = new FormattedText(
                "+" + hiddenCount.ToString(CultureInfo.CurrentCulture),
                CultureInfo.CurrentUICulture,
                FlowDirection,
                new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                9,
                SystemColors.GrayTextBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);

            var slot = shownCount;
            var left = slot % columns * cell.Width;
            var top = slot / columns * cell.Height;
            drawingContext.DrawText(text, new Point(left + (cell.Width - text.Width) / 2, top + (cell.Height - text.Height) / 2));
        }
    }
}
