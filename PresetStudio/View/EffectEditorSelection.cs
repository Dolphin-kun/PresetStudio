using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Effects;

namespace PresetStudio.View
{
    /// <summary>
    /// YMM4 のアイテム編集にあるエフェクト一覧で、いま選んでいるエフェクトを読む
    /// </summary>
    internal static class EffectEditorSelection
    {
        public static IReadOnlyList<IVideoEffect> GetSelected(ImmutableList<IVideoEffect> effects) =>
            Find<VideoEffectSelector>(selector => ReferenceEquals(selector.Effects, effects)) is { } found
                ? Order(effects, found.SelectedEffects)
                : [];

        public static IReadOnlyList<IAudioEffect> GetSelected(ImmutableList<IAudioEffect> effects) =>
            Find<AudioEffectSelector>(selector => ReferenceEquals(selector.Effects, effects)) is { } found
                ? Order(effects, found.SelectedEffects)
                : [];

        // 選んだ順ではなく、アイテムに付いている順に並べる
        private static List<T> Order<T>(ImmutableList<T> effects, IEnumerable<T>? selected) where T : class
        {
            var set = new HashSet<T>(selected ?? [], ReferenceEqualityComparer.Instance);
            return [.. effects.Where(set.Contains)];
        }

        private static T? Find<T>(Func<T, bool> match) where T : DependencyObject
        {
            if (Application.Current is not { } app)
                return null;

            foreach (Window window in app.Windows)
            {
                try
                {
                    if (FindIn(window, match) is { } found)
                        return found;
                }
                catch
                {
                }
            }

            return null;
        }

        private static T? FindIn<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (current is T target && match(target))
                    return target;

                if (current is not Visual and not System.Windows.Media.Media3D.Visual3D)
                    continue;

                for (var i = VisualTreeHelper.GetChildrenCount(current) - 1; i >= 0; i--)
                    stack.Push(VisualTreeHelper.GetChild(current, i));
            }

            return null;
        }
    }
}
