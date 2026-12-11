using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Settings;

namespace PresetStudio.Model
{
    /// <summary>
    /// YMM4 本体のコマンド（メニューやショートカットと同じもの）を呼び出す
    /// </summary>
    internal static class Ymm4Commands
    {
        private static WeakReference<IInputElement>? cachedTarget;

        /// <summary>タイムラインで選んでいるアイテムを、YMM4 の「テンプレートに登録」で登録する</summary>
        public static bool CanSaveTemplate() =>
            GetCommand(CommandType.SaveTemplate) is { } command && FindTarget(command) is { } target && CanExecute(command, target);

        public static void SaveTemplate()
        {
            if (GetCommand(CommandType.SaveTemplate) is { } command && FindTarget(command) is { } target && CanExecute(command, target))
                command.Execute(null, target);
        }

        private static bool CanExecute(RoutedCommand command, IInputElement target)
        {
            try
            {
                return command.CanExecute(null, target);
            }
            catch
            {
                return false;
            }
        }

        private static RoutedCommand? GetCommand(CommandType type)
        {
            try
            {
                return SettingsBase<CommandSettings>.Default.GetCommand(type);
            }
            catch
            {
                return null;
            }
        }

        // コマンドを受け付ける場所はメイン ウィンドウか、その中のどこか。受け付ける要素を一度だけ探して覚えておく
        private static IInputElement? FindTarget(RoutedCommand command)
        {
            if (cachedTarget?.TryGetTarget(out var cached) == true && cached is DependencyObject element && PresentationSource.FromDependencyObject(element) is not null)
                return cached;

            if (Application.Current?.MainWindow is not { } window)
                return null;

            return Remember(FindBindingOwner(window, command) ?? window);
        }

        private static UIElement? FindBindingOwner(Window window, RoutedCommand command)
        {
            try
            {
                var stack = new Stack<DependencyObject>();
                stack.Push(window);
                while (stack.Count > 0)
                {
                    var current = stack.Pop();
                    if (current is UIElement element && element.CommandBindings.Cast<CommandBinding>().Any(binding => binding.Command == command))
                        return element;

                    if (current is not Visual)
                        continue;

                    for (var i = VisualTreeHelper.GetChildrenCount(current) - 1; i >= 0; i--)
                        stack.Push(VisualTreeHelper.GetChild(current, i));
                }
            }
            catch
            {
            }

            return null;
        }

        private static IInputElement Remember(IInputElement target)
        {
            cachedTarget = new WeakReference<IInputElement>(target);
            return target;
        }
    }
}
