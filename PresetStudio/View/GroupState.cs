using System.Windows;

namespace PresetStudio.View
{
    public static class GroupState
    {
        public static readonly DependencyProperty KeyProperty =
            DependencyProperty.RegisterAttached("Key", typeof(string), typeof(GroupState), new PropertyMetadata(null));

        public static string? GetKey(DependencyObject obj) => (string?)obj.GetValue(KeyProperty);

        public static void SetKey(DependencyObject obj, string? value) => obj.SetValue(KeyProperty, value);
    }
}
