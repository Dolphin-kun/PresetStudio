using System.Reflection;
using System.Windows;
using PresetStudio.Model;
using YukkuriMovieMaker.ItemEditor;
using YukkuriMovieMaker.Player.Audio;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;

namespace PresetStudio.Preview
{
    /// <summary>
    /// 音声を含むテンプレートのプレビュー中に、その音を鳴らす
    /// </summary>
    internal static class TemplateAudioPreview
    {
        private const double MaxSeconds = 30;

        // YMM4 がタイムラインの音を混ぜるのに使う型。公開されていないので名前で探す
        private static readonly Type? timelineSourceType =
            typeof(TimelineSourceAndDevices).Assembly.GetType("YukkuriMovieMaker.Player.Audio.TimelineSource");

        private static int generation;

        // 音を作っている途中のテンプレート。作り終わるまで PlayingKey には入らないので、もう一度のクリックで止められるように覚えておく
        private static TemplatePreset? pending;

        public static bool HasAudio(TemplatePreset template) =>
            timelineSourceType is not null && template.Template.Items.OfType<IAudioItem>().Any();

        public static bool IsActive(TemplatePreset template) =>
            ReferenceEquals(pending, template) || ReferenceEquals(AudioEffectPreviewer.PlayingKey, template);

        public static void Start(TemplatePreset template, PreviewVideoInfo videoInfo)
        {
            Stop();
            var id = Interlocked.Increment(ref generation);
            pending = template;
            var items = template.Template.Items.ToList();
            var thread = new Thread(() =>
            {
                try
                {
                    var samples = Render(items, videoInfo, id);
                    Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        if (id != Volatile.Read(ref generation))
                            return;

                        pending = null;
                        if (samples is { Length: > 0 })
                            AudioEffectPreviewer.Play(template, samples, videoInfo.Hz);
                    });
                }
                catch
                {
                    Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        if (id == Volatile.Read(ref generation))
                            pending = null;
                    });
                }
            })
            {
                IsBackground = true,
                Name = "PresetStudio.TemplateAudio",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public static void Stop()
        {
            Interlocked.Increment(ref generation);
            pending = null;
            if (AudioEffectPreviewer.PlayingKey is TemplatePreset)
                AudioEffectPreviewer.Stop();
        }

        private static float[]? Render(IReadOnlyList<IItem> source, PreviewVideoInfo videoInfo, int id)
        {
            var items = PresetPreviewRenderer.CreatePreviewItems(source, string.Empty);
            var timeline = new Timeline("PresetStudioAudioPreview", videoInfo.Width, videoInfo.Height, videoInfo.FPS, videoInfo.Hz, new TimelineVerticalLine());
            var scenes = new Scenes(isUndoEnabled: false);
            scenes.AddScene(timeline);
            timeline.Items = [.. items];
            timeline.RefreshTimelineLengthAndMaxLayer();

            var seconds = Math.Min(MaxSeconds, (double)timeline.Length / Math.Max(1, videoInfo.FPS));
            if (seconds <= 0)
                return null;

            using var stream = (AudioStreamBase)Activator.CreateInstance(
                timelineSourceType!,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                [scenes.AllScenes.First()],
                null)!;

            var total = (int)(seconds * videoInfo.Hz) * 2;
            var buffer = new float[total];
            var read = 0;
            stream.Seek(TimeSpan.Zero);
            while (read < total && id == Volatile.Read(ref generation))
            {
                var count = stream.Read(buffer, read, Math.Min(4096, total - read));
                if (count <= 0)
                    break;
                read += count;
            }

            if (id != Volatile.Read(ref generation))
                return null;

            Array.Resize(ref buffer, read - read % 2);
            return buffer;
        }
    }
}
