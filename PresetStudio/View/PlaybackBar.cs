using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PresetStudio.Preview;

namespace PresetStudio.View
{
    /// <summary>
    /// 音を鳴らしているカードの下端に出す、細い再生位置のバー。クリック・ドラッグで再生位置を動かせる。
    /// DataContext が鳴らしているもの（AudioEffectPreviewer.PlayingKey）のときだけ表示する
    /// </summary>
    internal sealed class PlaybackBar : FrameworkElement
    {
        private const double BarHeight = 3;
        private const double HoverBarHeight = 5;

        // バーは細いが、つかみやすいように当たり判定は少し高くとる
        private const double HitHeight = 10;

        private static readonly Brush TrackBrush = CreateTrackBrush();

        private bool isActive;

        public PlaybackBar()
        {
            Height = HitHeight;
            VerticalAlignment = VerticalAlignment.Bottom;
            Cursor = Cursors.Hand;
            Loaded += (_, _) =>
            {
                AudioEffectPreviewer.PlaybackChanged += OnPlaybackChanged;
                AudioEffectPreviewer.ProgressChanged += OnProgressChanged;
                OnPlaybackChanged();
            };
            Unloaded += (_, _) =>
            {
                AudioEffectPreviewer.PlaybackChanged -= OnPlaybackChanged;
                AudioEffectPreviewer.ProgressChanged -= OnProgressChanged;
            };
            DataContextChanged += (_, _) => OnPlaybackChanged();
        }

        private static Brush CreateTrackBrush()
        {
            var brush = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80));
            brush.Freeze();
            return brush;
        }

        private void OnPlaybackChanged()
        {
            var active = DataContext is not null && ReferenceEquals(AudioEffectPreviewer.PlayingKey, DataContext);
            if (active == isActive)
                return;

            isActive = active;
            IsHitTestVisible = active;
            if (!active && IsMouseCaptured)
                ReleaseMouseCapture();
            InvalidateVisual();
        }

        private void OnProgressChanged()
        {
            if (isActive)
                InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (!isActive || ActualWidth <= 0)
                return;

            var height = IsMouseOver || IsMouseCaptured ? HoverBarHeight : BarHeight;
            var top = ActualHeight - height;
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            drawingContext.DrawRectangle(TrackBrush, null, new Rect(0, top, ActualWidth, height));
            drawingContext.DrawRectangle(SystemColors.HighlightBrush, null, new Rect(0, top, ActualWidth * AudioEffectPreviewer.Progress, height));
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!isActive)
                return;

            // カードの選択やクリックでの再生・停止に渡さない
            e.Handled = true;
            CaptureMouse();
            SeekTo(e.GetPosition(this));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (IsMouseCaptured)
                SeekTo(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!IsMouseCaptured)
                return;

            e.Handled = true;
            ReleaseMouseCapture();
            InvalidateVisual();
        }

        private void SeekTo(Point point)
        {
            if (ActualWidth <= 0)
                return;

            AudioEffectPreviewer.Seek(Math.Clamp(point.X / ActualWidth, 0, 1));
            InvalidateVisual();
        }
    }
}
