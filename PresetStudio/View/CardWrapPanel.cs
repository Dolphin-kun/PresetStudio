using System.Windows;
using System.Windows.Controls;

namespace PresetStudio.View
{
    internal sealed class CardWrapPanel : Panel
    {
        private static readonly Size unlimited = new(double.PositiveInfinity, double.PositiveInfinity);

        protected override Size MeasureOverride(Size availableSize)
        {
            double lineWidth = 0, lineHeight = 0, width = 0, height = 0;
            foreach (UIElement child in InternalChildren)
            {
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
