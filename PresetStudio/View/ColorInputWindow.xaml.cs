using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PresetStudio.View
{
    /// <summary>
    /// 色を選ぶ。リセットのボタン（既定は「文字色を使う」）を選ぶと null を返す。
    /// </summary>
    internal partial class ColorInputWindow : Window
    {
        private bool usesTextColor;

        private ColorInputWindow(Color initial, string? title, string? resetText, string? label)
        {
            InitializeComponent();
            Picker.Value = initial;
            if (title is not null)
                Title = title;
            if (resetText is not null)
                ResetButton.Content = resetText;
            if (label is not null)
                Label.Text = label;
            Loaded += (_, _) => OkButton.Focus();
        }

        /// <returns>キャンセルなら Cancelled が true。Color が null なら文字色に戻す</returns>
        public static (bool Cancelled, Color? Color) Show(Color initial, Window? owner = null, string? title = null, string? resetText = null, string? label = null)
        {
            var window = new ColorInputWindow(initial, title, resetText, label)
            {
                Owner = owner ?? Application.Current?.MainWindow,
            };

            if (window.ShowDialog() != true)
                return (true, null);

            return (false, window.usesTextColor ? null : window.Picker.Value);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }

            base.OnPreviewKeyDown(e);
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            usesTextColor = true;
            DialogResult = true;
        }

        private void OkButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
