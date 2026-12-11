using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace PresetStudio.View
{
    internal sealed class PresetBarAdorner : Adorner
    {
        private readonly FrameworkElement child;
        private readonly bool placeBelow;

        public PresetBarAdorner(UIElement adornedElement, FrameworkElement child, bool placeBelow = false) : base(adornedElement)
        {
            this.child = child;
            this.placeBelow = placeBelow;
            AddVisualChild(child);
        }

        private double leftExtent;

        public double LeftExtent
        {
            get => leftExtent;
            set
            {
                if (Math.Abs(leftExtent - value) < 0.5)
                    return;

                leftExtent = value;
                InvalidateMeasure();
                InvalidateArrange();
            }
        }

        private double ChildWidth => AdornedElement.RenderSize.Width + leftExtent;

        public void Release() => RemoveVisualChild(child);

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => child;

        protected override Size MeasureOverride(Size constraint)
        {
            child.Measure(new Size(ChildWidth, double.PositiveInfinity));
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var height = child.DesiredSize.Height;
            var top = placeBelow ? AdornedElement.RenderSize.Height : -height;
            child.Arrange(new Rect(-leftExtent, top, ChildWidth, height));
            return finalSize;
        }
    }
}
