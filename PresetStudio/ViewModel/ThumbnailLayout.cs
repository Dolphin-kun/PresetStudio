using PresetStudio.Settings;
using YukkuriMovieMaker.Commons;

namespace PresetStudio.ViewModel
{
    internal sealed class ThumbnailLayout(string key, bool followsPreviewOnly = false) : Bindable
    {
        private const double MinScale = 0.5;
        private const double MaxScale = 2;
        private const double ScaleStep = 0.1;

        private static PresetStudioSettings Settings => PresetStudioSettings.Default;

        public bool IsPreviewOnly => followsPreviewOnly && Settings.IsPreviewOnly;

        public bool ShowsLabels => !IsPreviewOnly;

        public double Scale => Settings.ThumbnailScales.TryGetValue(key, out var scale) ? scale : Settings.ThumbnailScale;

        public double Width => (IsPreviewOnly ? 120 : 160) * Scale;

        public double Height => (IsPreviewOnly ? 67.5 : 90) * Scale;

        public double CardFooterHeight => Math.Max(30, 40 * Scale);

        public double PresetCardFooterHeight => Math.Max(60, 56 * Scale);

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
