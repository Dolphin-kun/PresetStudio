using System.Collections.ObjectModel;

namespace PresetStudio.Model
{
    internal static class ListOrder
    {
        /// <summary>
        /// source を target の前（after が true なら後ろ）へ移動する。
        /// </summary>
        public static bool Move<T>(ObservableCollection<T> list, T source, T target, bool after)
        {
            var from = list.IndexOf(source);
            var to = list.IndexOf(target);
            if (from < 0 || to < 0 || from == to)
                return false;

            if (after)
                to++;
            if (from < to)
                to--;
            if (from == to)
                return false;

            list.Move(from, to);
            return true;
        }

        public static void SortBy<T>(ObservableCollection<T> list, Func<T, string> key, IComparer<string> comparer)
        {
            var sorted = list.OrderBy(key, comparer).ToList();
            for (var i = 0; i < sorted.Count; i++)
            {
                var index = list.IndexOf(sorted[i]);
                if (index != i)
                    list.Move(index, i);
            }
        }
    }
}
