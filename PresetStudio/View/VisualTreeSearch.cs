using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Views;

namespace PresetStudio.View
{
    internal static class VisualTreeSearch
    {
        /// <summary>見た目の木をたどって T を探す。見つけた要素の中までは探さない</summary>
        public static IEnumerable<T> FindDescendants<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                {
                    yield return match;
                    continue;
                }

                foreach (var descendant in FindDescendants<T>(child))
                    yield return descendant;
            }
        }
    }

    /// <summary>
    /// アイテム編集パネル（PropertiesEditor）で、グループ（「テキスト」「映像エフェクト」など）の表示を探す。
    /// パネルやグループの一覧が作り直されたときは探し直す
    /// </summary>
    internal sealed class PropertyGroupFinder(ItemEditorView view)
    {
        private PropertiesEditor? editor;
        private ItemsControl? groupsControl;

        public PropertiesEditor? FindEditor()
        {
            if (editor is null || !view.IsAncestorOf(editor))
            {
                editor = VisualTreeSearch.FindDescendants<PropertiesEditor>(view).FirstOrDefault();
                groupsControl = null;
            }

            return editor;
        }

        public FrameworkElement? FindGroupContainer(object group)
        {
            if (FindEditor() is not { } current)
                return null;

            if (groupsControl is null || groupsControl.ItemsSource != current.Groups || !current.IsAncestorOf(groupsControl))
                groupsControl = VisualTreeSearch.FindDescendants<ItemsControl>(current).FirstOrDefault(control => control.ItemsSource == current.Groups);

            return groupsControl?.ItemContainerGenerator.ContainerFromItem(group) as FrameworkElement;
        }
    }
}
