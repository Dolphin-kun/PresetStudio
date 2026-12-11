using PresetStudio.Settings;
using YukkuriMovieMaker.Commons;

namespace PresetStudio.ViewModel
{
    /// <summary>
    /// タブごとのプレビューの大きさ。拡大率はタブごとに覚えておく
    /// </summary>
    /// <param name="followsPreviewOnly">「プレビューのみ表示」に従うか。従うのはテキストタブだけで、ほかのタブはいつも名前を出す</param>
    internal sealed class ThumbnailLayout(string key, bool followsPreviewOnly = false) : Bindable
    {
        private const double MinScale = 0.5;
        private const double MaxScale = 2;
        private const double ScaleStep = 0.1;

        private static PresetStudioSettings Settings => PresetStudioSettings.Default;

        public bool IsPreviewOnly => followsPreviewOnly && Settings.IsPreviewOnly;

        public bool ShowsLabels => !IsPreviewOnly;

        // まだ一度も変えていないタブは、タブごとに分ける前の拡大率を引き継ぐ
        public double Scale => Settings.ThumbnailScales.TryGetValue(key, out var scale) ? scale : Settings.ThumbnailScale;

        public double Width => (IsPreviewOnly ? 120 : 160) * Scale;

        // プレビューは 16:9 で描くので、上下に余白が出ないよう同じ比率にする
        public double Height => (IsPreviewOnly ? 67.5 : 90) * Scale;

        public double CardFooterHeight => Math.Max(30, 40 * Scale);

        // テキストプリセットのカードは、タイトルの下にエフェクトを数行並べるので高くする
        public double PresetCardFooterHeight => Math.Max(60, 56 * Scale);

        // 〇の並ぶ範囲。残りをタイトルに使う
        public double DotAreaWidth => Width * 0.45;

        public double FolderIconSize => (IsPreviewOnly ? 56 : 80) * Scale;

        public void ChangeScale(int delta)
        {
            var scale = Math.Clamp(Math.Round(Scale + delta * ScaleStep, 1), MinScale, MaxScale);
            if (scale == Scale)
                return;

            Settings.ThumbnailScales[key] = scale;
            Refresh();
        }

        public void Refresh()
        {
            OnPropertyChanged(nameof(IsPreviewOnly));
            OnPropertyChanged(nameof(ShowsLabels));
            OnPropertyChanged(nameof(Scale));
            OnPropertyChanged(nameof(Width));
            OnPropertyChanged(nameof(Height));
            OnPropertyChanged(nameof(CardFooterHeight));
            OnPropertyChanged(nameof(PresetCardFooterHeight));
            OnPropertyChanged(nameof(DotAreaWidth));
            OnPropertyChanged(nameof(FolderIconSize));
        }
    }
}
