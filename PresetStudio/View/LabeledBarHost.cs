using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static PresetStudio.View.VisualTreeSearch;

namespace PresetStudio.View
{
    internal sealed class LabeledBarHost
    {
        private readonly Grid host = new();

        private readonly Grid labelHost;
        private readonly TextBlock label = new()
        {
            Text = Texts.Preset,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        private FrameworkElement? row;
        private TextBlock? sourceLabel;
        private AdornerLayer? layer;
        private PresetBarAdorner? adorner;
        private Thickness rowMargin;

        public FrameworkElement? Target { get; private set; }

        public LabeledBarHost(FrameworkElement bar, double labelHeight, double labelTop)
        {
            labelHost = new Grid { Height = labelHeight, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, labelTop, 0, 0) };
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(bar, 1);
            labelHost.Children.Add(label);
            host.Children.Add(labelHost);
            host.Children.Add(bar);
        }

        public void Attach(FrameworkElement target, FrameworkElement content)
        {
            sourceLabel = FindLabel(content, target);
            var newRow = sourceLabel is null ? target : FindRow(sourceLabel, target) ?? target;
            if (AdornerLayer.GetAdornerLayer(newRow) is not { } targetLayer)
                return;

            Target = target;
            row = newRow;
            rowMargin = newRow.Margin;
            layer = targetLayer;
            adorner = new PresetBarAdorner(newRow, host);
            layer.Add(adorner);

            if (sourceLabel is { } source)
            {
                label.FontFamily = source.FontFamily;
                label.FontSize = source.FontSize;
                label.FontWeight = source.FontWeight;
                label.Foreground = source.Foreground;
            }
        }

        public void Detach()
        {
            row?.Margin = rowMargin;

            if (adorner is not null)
            {
                layer?.Remove(adorner);
                adorner.Release();
            }

            Target = null;
            row = null;
            sourceLabel = null;
            layer = null;
            adorner = null;
        }

        public void Update()
        {
            if (Target is not { } target || row is null)
                return;

            var margin = new Thickness(rowMargin.Left, rowMargin.Top + host.DesiredSize.Height, rowMargin.Right, rowMargin.Bottom);
            if (row.Margin != margin)
                row.Margin = margin;

            try
            {
                var columnWidth = Math.Max(0, target.TranslatePoint(default, row).X);
                if (Math.Abs(host.ColumnDefinitions[0].Width.Value - columnWidth) >= 0.5)
                    host.ColumnDefinitions[0].Width = new GridLength(columnWidth);

                if (sourceLabel is { IsVisible: true } source && row.IsAncestorOf(source))
                {
                    var bounds = source.TransformToAncestor(row).TransformBounds(new Rect(source.RenderSize));
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    var left = Math.Max(0, bounds.Left + bounds.Width / 2 - label.DesiredSize.Width / 2);
                    if (Math.Abs(label.Margin.Left - left) >= 0.5)
                        label.Margin = new Thickness(left, 0, 0, 0);
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static FrameworkElement? FindRow(TextBlock source, FrameworkElement target)
        {
            var current = VisualTreeHelper.GetParent(source);
            while (current is Visual visual && !visual.IsAncestorOf(target))
                current = VisualTreeHelper.GetParent(current);

            return current as FrameworkElement;
        }

        private static TextBlock? FindLabel(FrameworkElement content, FrameworkElement target)
        {
            try
            {
                var position = target.TranslatePoint(default, content);
                TextBlock? best = null;
                var bestDistance = double.MaxValue;
                foreach (var textBlock in FindDescendants<TextBlock>(content))
                {
                    if (!textBlock.IsVisible || target.IsAncestorOf(textBlock) || string.IsNullOrWhiteSpace(textBlock.Text))
                        continue;

                    var textPosition = textBlock.TranslatePoint(default, content);
                    if (textPosition.X >= position.X
                        || textPosition.Y < position.Y - 8
                        || textPosition.Y > position.Y + target.ActualHeight)
                    {
                        continue;
                    }

                    var distance = Math.Abs(textPosition.Y - position.Y);
                    if (distance < bestDistance)
                    {
                        best = textBlock;
                        bestDistance = distance;
                    }
                }

                return best;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }
}
