using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace PresetStudio.View
{
    /// <summary>
    /// 並び替えのドラッグ中に、挿入する位置を項目の左端か右端の線で示す。
    /// フォルダへ入れるときは、項目全体を枠で囲んで示す。
    /// </summary>
    internal sealed class InsertionAdorner : Adorner
    {
        private const double Thickness = 3;

        public bool IsAfter { get; }

        public bool IsInside { get; }

        public InsertionAdorner(UIElement element, bool isAfter, bool isInside = false) : base(element)
        {
            IsAfter = isAfter;
            IsInside = isInside;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var size = AdornedElement.RenderSize;
            if (IsInside)
            {
                var fill = SystemColors.HighlightBrush.Clone();
                fill.Opacity = 0.2;
                fill.Freeze();
                var border = new Pen(SystemColors.HighlightBrush, 2);
                drawingContext.DrawRectangle(fill, border, new Rect(1, 1, Math.Max(0, size.Width - 2), Math.Max(0, size.Height - 2)));
                return;
            }

            var x = IsAfter ? size.Width - Thickness / 2 : Thickness / 2;
            var pen = new Pen(SystemColors.HighlightBrush, Thickness);
            drawingContext.DrawLine(pen, new Point(x, 0), new Point(x, size.Height));
        }
    }
}
