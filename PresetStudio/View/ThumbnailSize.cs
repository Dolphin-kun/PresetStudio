using System.Windows;

namespace PresetStudio.View
{
    public static class ThumbnailSize
    {
        public static readonly DependencyProperty LayoutProperty =
            DependencyProperty.RegisterAttached("Layout", typeof(object), typeof(ThumbnailSize), new PropertyMetadata(null));

        public static object? GetLayout(DependencyObject obj) => obj.GetValue(LayoutProperty);

        public static void SetLayout(DependencyObject obj, object? value) => obj.SetValue(LayoutProperty, value);
    }
}
