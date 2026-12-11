using System.Windows;
using System.Windows.Controls;

namespace PresetStudio.View
{
    /// <summary>
    /// カードを左から並べて折り返すパネル。
    /// WrapPanel は幅が変わるたびに全部のカードを中身ごと測り直すので、ウィンドウのサイズ変更が重くなる。
    /// カードの大きさは幅に関係なく決まるので、測るときは常に無制限で測り、並べ直すだけにする
    /// </summary>
    internal sealed class CardWrapPanel : Panel
    {
        private static readonly Size unlimited = new(double.PositiveInfinity, double.PositiveInfinity);

        protected override Size MeasureOverride(Size availableSize)
        {
            double lineWidth = 0, lineHeight = 0, width = 0, height = 0;
            foreach (UIElement child in InternalChildren)
            {
                // 同じ大きさで測るときは、中身が変わっていなければ測り直されない
                child.Measure(unlimited);
                var size = child.DesiredSize;
                if (lineWidth > 0 && lineWidth + size.Width > availableSize.Width)
                {
                    width = Math.Max(width, lineWidth);
                    height += lineHeight;
                    lineWidth = 0;
                    lineHeight = 0;
                }

                lineWidth += size.Width;
                lineHeight = Math.Max(lineHeight, size.Height);
            }

            return new Size(Math.Max(width, lineWidth), height + lineHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0, y = 0, lineHeight = 0;
            foreach (UIElement child in InternalChildren)
            {
                var size = child.DesiredSize;
                if (x > 0 && x + size.Width > finalSize.Width)
                {
                    x = 0;
                    y += lineHeight;
                    lineHeight = 0;
                }

                child.Arrange(new Rect(new Point(x, y), size));
                x += size.Width;
                lineHeight = Math.Max(lineHeight, size.Height);
            }

            return finalSize;
        }
    }
}
