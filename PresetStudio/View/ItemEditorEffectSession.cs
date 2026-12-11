using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PresetStudio.Model;
using PresetStudio.Preview;
using PresetStudio.Settings;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Project.Items;
using YukkuriMovieMaker.Settings;
using YukkuriMovieMaker.ViewModels;
using YukkuriMovieMaker.Views;
using static PresetStudio.View.VisualTreeSearch;

namespace PresetStudio.View
{
    internal enum EffectKind
    {
        Video,
        Audio,
    }

    /// <summary>
    /// アイテム編集のエフェクト一覧の上に、エフェクトのプリセット（プラグインのテンプレートと YMM4 のエフェクトテンプレート）を並べる。
    /// 映像エフェクトと音声エフェクトで 1 つずつ作る
    /// </summary>
    internal sealed class ItemEditorEffectSession
    {
        private static readonly DependencyProperty VideoSessionProperty =
            DependencyProperty.RegisterAttached("VideoEffectSession", typeof(ItemEditorEffectSession), typeof(ItemEditorEffectSession));

        private static readonly DependencyProperty AudioSessionProperty =
            DependencyProperty.RegisterAttached("AudioEffectSession", typeof(ItemEditorEffectSession), typeof(ItemEditorEffectSession));

        private static readonly NaturalComparer nameComparer = new();
        private static readonly PreviewVideoInfo previewVideoInfo = new(1920, 1080, 30, 48000);
        private const int PeakColumns = 160;

        // 開き直すたびにサムネイルや波形を作り直さないよう、テンプレートごとの表示用の項目は使い回す
        private static readonly ConditionalWeakTable<EffectTemplate<IVideoEffect>, EffectPreset> videoPresets = [];
        private static readonly ConditionalWeakTable<EffectTemplate<IAudioEffect>, AudioEffectPreset> audioPresets = [];

        // エフェクトの処理は同時に 1 つずつ
        private static readonly SemaphoreSlim audioProcessing = new(1, 1);

        private readonly ItemEditorView view;
        private readonly EffectKind kind;
        private readonly ItemEditorEffectBar bar = new();
        private readonly ObservableCollection<object> entries = [];
        private readonly HashSet<object> pending = [with(ReferenceEqualityComparer.Instance)];
        private volatile HashSet<object> wanted = [with(ReferenceEqualityComparer.Instance)];
        private readonly List<INotifyPropertyChanged> watchedTemplates = [];
        private readonly PropertyGroupFinder groupFinder;
        private FrameworkElement? container;
        private Thickness containerMargin;
        private AdornerLayer? layer;
        private PresetBarAdorner? adorner;
        private RenderWorker? thumbnailWorker;
        private RenderWorker? animationWorker;
        private PreviewAnimation? animation;
        private object? cachedGroupItems;
        private object? cachedGroups;
        private object? cachedGroup;
        private FrameworkElement? cachedGroupContainer;
        private FrameworkElement? cachedSelector;
        private int sampleGeneration;

        private ItemEditorEffectSession(ItemEditorView view, EffectKind kind)
        {
            this.view = view;
            groupFinder = new PropertyGroupFinder(view);
            this.kind = kind;
        }

        private static DependencyProperty GetProperty(EffectKind kind) => kind == EffectKind.Video ? VideoSessionProperty : AudioSessionProperty;

        public static bool IsAttached(ItemEditorView view, EffectKind kind) => view.GetValue(GetProperty(kind)) is not null;

        public static void Attach(ItemEditorView view, EffectKind kind)
        {
            var session = new ItemEditorEffectSession(view, kind);
            view.SetValue(GetProperty(kind), session);
            session.Start();
        }

        private static PresetStudioSettings Settings => PresetStudioSettings.Default;

        private static EffectSettings YmmSettings => SettingsBase<EffectSettings>.Default;

        private bool IsVideo => kind == EffectKind.Video;

        private INotifyCollectionChanged UserTemplates => IsVideo ? Settings.EffectTemplates : Settings.AudioEffectTemplates;

        private INotifyCollectionChanged YmmTemplates => IsVideo ? YmmSettings.EffectTemplate : YmmSettings.AudioEffectTemplate;

        // wanted は丸ごと差し替えるので、そのときどきの中身で答える
        private bool IsWanted(IPreviewItem item) => wanted.Contains(item);

        private void Start()
        {
            bar.ItemsSource = entries;
            bar.AddToolTip = IsVideo ? Texts.AddVideoEffectTemplateToolTip : Texts.AddAudioEffectTemplateToolTip;
            ThumbnailCache.Register(this, IsWanted);
            bar.AddRequested += AddTemplate;
            bar.ApplyRequested += entry => Apply(entry, null);
            bar.ApplyPartRequested += Apply;
            bar.PreviewRequested += StartPreview;
            bar.PreviewEnded += EndPreview;
            bar.WheelPassed += PassWheel;
            bar.RealizedEntriesChanged += RenderThumbnails;
            UserTemplates.CollectionChanged += Templates_CollectionChanged;
            YmmTemplates.CollectionChanged += Templates_CollectionChanged;
            Settings.EffectPreviewImages.CollectionChanged += PreviewImages_CollectionChanged;
            Settings.PropertyChanged += Settings_PropertyChanged;
            RebuildEntries();

            view.Unloaded += View_Unloaded;
            view.LayoutUpdated += View_LayoutUpdated;
            Update();
        }

        private void View_Unloaded(object sender, RoutedEventArgs e)
        {
            view.Unloaded -= View_Unloaded;
            view.LayoutUpdated -= View_LayoutUpdated;
            UserTemplates.CollectionChanged -= Templates_CollectionChanged;
            YmmTemplates.CollectionChanged -= Templates_CollectionChanged;
            Settings.EffectPreviewImages.CollectionChanged -= PreviewImages_CollectionChanged;
            Settings.PropertyChanged -= Settings_PropertyChanged;
            ThumbnailCache.Unregister(this);
            UnwatchTemplates();
            StopPreview();

            try
            {
                Detach();
            }
            catch
            {
            }

            thumbnailWorker?.Dispose();
            thumbnailWorker = null;
            animationWorker?.Dispose();
            animationWorker = null;
            view.ClearValue(GetProperty(kind));
        }

        private void View_LayoutUpdated(object? sender, EventArgs e) => Update();

        private void Templates_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildEntries();

        private void Template_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is not (nameof(EffectTemplate<>.Name) or null))
                return;

            switch (sender)
            {
                case EffectTemplate<IVideoEffect> video when videoPresets.TryGetValue(video, out var preset):
                    preset.RefreshName();
                    break;
                case EffectTemplate<IAudioEffect> audio when audioPresets.TryGetValue(audio, out var preset):
                    preset.RefreshName();
                    break;
            }

            RebuildEntries();
        }

        private void PreviewImages_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (IsVideo)
                ResetThumbnails();
        }

        private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (IsVideo && e.PropertyName is nameof(PresetStudioSettings.EffectPreviewImagePath))
                ResetThumbnails();

            if (!IsVideo && e.PropertyName is nameof(PresetStudioSettings.AudioEffectSamplePath))
                ResetThumbnails();

            if (e.PropertyName is nameof(PresetStudioSettings.ShowEffectsInItemEditor))
                Update();
        }

        private void UnwatchTemplates()
        {
            foreach (var template in watchedTemplates)
                template.PropertyChanged -= Template_PropertyChanged;
            watchedTemplates.Clear();
        }

        private void Watch(INotifyPropertyChanged template)
        {
            template.PropertyChanged += Template_PropertyChanged;
            watchedTemplates.Add(template);
        }

        private void RebuildEntries()
        {
            UnwatchTemplates();
            entries.Clear();
            if (IsVideo)
            {
                foreach (var template in Settings.EffectTemplates)
                {
                    Watch(template);
                    entries.Add(videoPresets.GetValue(template, key => new EffectPreset(key, EffectSource.User, Texts.PluginName)));
                }

                foreach (var template in YmmSettings.EffectTemplate.OrderBy(template => template.Name ?? string.Empty, nameComparer))
                {
                    Watch(template);
                    entries.Add(videoPresets.GetValue(template, key => new EffectPreset(key, EffectSource.Template, Texts.EffectTemplateSource)));
                }
            }
            else
            {
                foreach (var template in Settings.AudioEffectTemplates)
                {
                    Watch(template);
                    entries.Add(audioPresets.GetValue(template, key => new AudioEffectPreset(key, EffectSource.User, Texts.PluginName)));
                }

                foreach (var template in YmmSettings.AudioEffectTemplate.OrderBy(template => template.Name ?? string.Empty, nameComparer))
                {
                    Watch(template);
                    entries.Add(audioPresets.GetValue(template, key => new AudioEffectPreset(key, EffectSource.Template, Texts.EffectTemplateSource)));
                }
            }
        }

        private void ResetThumbnails()
        {
            StopPreview();
            sampleGeneration++;
            foreach (var entry in entries)
            {
                switch (entry)
                {
                    case EffectPreset effect:
                        effect.PreviewImage = null;
                        break;
                    case AudioEffectPreset audio:
                        audio.Peaks = null;
                        break;
                }
            }

            RenderThumbnails([.. wanted]);
        }

        private void PassWheel(MouseWheelEventArgs e)
        {
            DependencyObject? element = container;
            while (element is not null and not ScrollViewer)
                element = VisualTreeHelper.GetParent(element);

            if (element is ScrollViewer viewer)
            {
                viewer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = viewer,
                });
            }
        }

        private void Update()
        {
            var target = FindEffectSelector();
            if (target != container)
            {
                Detach();
                if (target is not null)
                    AttachTo(target);
            }

            if (container is null)
                return;

            var margin = new Thickness(containerMargin.Left, containerMargin.Top + bar.DesiredSize.Height, containerMargin.Right, containerMargin.Bottom);
            if (container.Margin != margin)
                container.Margin = margin;
        }

        /// <summary>エフェクトの一覧（VideoEffectSelector / AudioEffectSelector）を探す。グループが閉じているなどで見えなければ null</summary>
        private FrameworkElement? FindEffectSelector()
        {
            if (!Settings.ShowEffectsInItemEditor || !view.IsVisible || view.DataContext is not ItemEditorViewModel viewModel)
                return null;

            var items = viewModel.Items.Value;
            if (items.Count == 0 || !items.All(item => IsVideo ? item is IVideoItem : item is IAudioItem))
                return null;

            if (groupFinder.FindEditor() is not { } editor)
                return null;

            var groups = editor.Groups;
            if (!ReferenceEquals(cachedGroupItems, items) || !ReferenceEquals(cachedGroups, groups))
            {
                var listType = IsVideo ? typeof(ImmutableList<IVideoEffect>) : typeof(ImmutableList<IAudioEffect>);
                cachedGroupItems = items;
                cachedGroups = groups;
                cachedGroup = groups.FirstOrDefault(group => group.Items.Any(pair =>
                    pair.EditableProperty is { Property.PropertyType: var type } && type == listType));
                cachedGroupContainer = null;
                cachedSelector = null;
            }

            if (cachedGroup is null)
                return null;

            if (groupFinder.FindGroupContainer(cachedGroup) is not { } groupContainer)
                return null;

            // 一覧はグループを開いたときに作られるので、見つかるまで探し直す
            if (!ReferenceEquals(cachedGroupContainer, groupContainer) || cachedSelector is null || !cachedSelector.IsLoaded)
            {
                cachedGroupContainer = groupContainer;
                cachedSelector = IsVideo
                    ? FindDescendants<VideoEffectSelector>(groupContainer).FirstOrDefault()
                    : FindDescendants<AudioEffectSelector>(groupContainer).FirstOrDefault();
            }

            return cachedSelector is { IsVisible: true } selector ? selector : null;
        }

        private void AttachTo(FrameworkElement target)
        {
            if (AdornerLayer.GetAdornerLayer(target) is not { } targetLayer)
                return;

            container = target;
            containerMargin = target.Margin;
            layer = targetLayer;
            adorner = new PresetBarAdorner(target, bar);
            layer.Add(adorner);
        }

        private void Detach()
        {
            container?.Margin = containerMargin;

            if (adorner is not null)
            {
                layer?.Remove(adorner);
                adorner.Release();
            }

            container = null;
            layer = null;
            adorner = null;
        }

        private void AddTemplate()
        {
            if (view.DataContext is not ItemEditorViewModel viewModel)
                return;

            var owner = Window.GetWindow(view);
            var items = viewModel.Items.Value;
            if (IsVideo && items.OfType<IVideoItem>().FirstOrDefault() is { } videoItem)
                EffectTemplateSaver.Save(videoItem, owner, StopPreview);
            else if (!IsVideo && items.OfType<IAudioItem>().FirstOrDefault() is { } audioItem)
                EffectTemplateSaver.Save(audioItem, owner, StopPreview);
        }

        /// <param name="indices">追加するエフェクト（テンプレートの中の順番）。null ならすべて</param>
        private void Apply(object entry, IReadOnlyList<int>? indices)
        {
            if (view.DataContext is not ItemEditorViewModel viewModel)
                return;

            var targets = viewModel.Items.Value;
            if (targets.Count == 0)
                return;

            viewModel.BeginEditCommand.Execute();
            foreach (var target in targets)
            {
                switch (entry)
                {
                    case EffectPreset effect when target is IVideoItem videoItem:
                        VoiceJimaku.AddEffects(videoItem, Pick(effect.Template.CreateEffects(), indices));
                        break;
                    case AudioEffectPreset audio when target is IAudioItem audioItem:
                        audioItem.AudioEffects = audioItem.AudioEffects.AddRange(Pick(audio.Template.CreateEffects(), indices));
                        break;
                }
            }
            viewModel.EndEditCommand.Execute();
        }

        private static IEnumerable<T> Pick<T>(IEnumerable<T> effects, IReadOnlyList<int>? indices) =>
            indices is null ? effects : effects.Where((_, index) => indices.Contains(index));

        private void StartPreview(object entry, bool isClick)
        {
            switch (entry)
            {
                // 映像はマウスを乗せる・クリックでアニメーション（クリックは最初から）
                case EffectPreset effect:
                    if (!isClick && animation?.Target == effect)
                        return;

                    StopPreview();
                    try
                    {
                        animationWorker ??= new RenderWorker(previewVideoInfo, "PresetStudio item editor effect animation");
                    }
                    catch
                    {
                        return;
                    }

                    var imagePath = GetImagePath(effect);
                    var effects = effect.Template.CreateEffects();
                    animation = new PreviewAnimation(animationWorker, effect, () => PresetPreviewRenderer.CreateEffectPreviewItems(effects, previewVideoInfo.FPS, imagePath));
                    break;

                // 音声はクリックで再生・停止（マウスを乗せただけでは鳴らさない）
                case AudioEffectPreset audio when isClick:
                    _ = ToggleAudioAsync(audio);
                    break;
            }
        }

        private void EndPreview(object entry)
        {
            if (entry is EffectPreset effect && animation?.Target == effect)
                StopPreview();
        }

        private void StopPreview()
        {
            if (animation is not { } current)
                return;

            animation = null;
            current.Dispose();
            if (current.Target is EffectPreset { PreviewImage: null } effect)
                RenderThumbnail(effect);
        }

        private static string GetImagePath(EffectPreset effect) =>
            EffectPreviewImageStore.GetPath(EntryKeys.Get(effect)) ?? EffectSampleImage.GetPath();

        private async Task ToggleAudioAsync(AudioEffectPreset audio)
        {
            if (ReferenceEquals(AudioEffectPreviewer.PlayingKey, audio))
            {
                AudioEffectPreviewer.Stop();
                return;
            }

            AudioEffectPreviewer.Stop();
            var sample = AudioEffectPreviewer.GetSample();
            if (await ProcessAsync(audio, sample) is not { Length: > 0 } samples)
                return;

            audio.Peaks ??= AudioEffectPreviewer.GetPeaks(samples, PeakColumns);
            try
            {
                AudioEffectPreviewer.Play(audio, samples, sample.Hz);
            }
            catch
            {
            }
        }

        private static async Task<float[]?> ProcessAsync(AudioEffectPreset audio, AudioSample sample)
        {
            await audioProcessing.WaitAsync();
            try
            {
                var effects = audio.Template.CreateEffects().ToList();
                return await Task.Run(() =>
                {
                    try
                    {
                        return AudioEffectPreviewer.Process(effects, sample);
                    }
                    catch
                    {
                        return null;
                    }
                });
            }
            finally
            {
                audioProcessing.Release();
            }
        }

        private void RenderThumbnails(IReadOnlyList<object> realized)
        {
            wanted = new HashSet<object>(realized, ReferenceEqualityComparer.Instance);
            foreach (var entry in realized)
            {
                switch (entry)
                {
                    case EffectPreset effect:
                        ThumbnailCache.Touch(effect);
                        RenderThumbnail(effect);
                        break;
                    case AudioEffectPreset audio:
                        _ = RenderWaveformAsync(audio);
                        break;
                }
            }
        }

        private async Task RenderWaveformAsync(AudioEffectPreset audio)
        {
            if (audio.Peaks is not null || !pending.Add(audio))
                return;

            try
            {
                var generation = sampleGeneration;
                var samples = await ProcessAsync(audio, AudioEffectPreviewer.GetSample());
                if (generation == sampleGeneration && samples is not null && audio.Peaks is null)
                    audio.Peaks = AudioEffectPreviewer.GetPeaks(samples, PeakColumns);
            }
            finally
            {
                pending.Remove(audio);
            }
        }

        private void RenderThumbnail(EffectPreset effect)
        {
            // アニメーション中はその画像を出しているので、終わってから作る
            if (effect.PreviewImage is not null || animation?.Target == effect || pending.Contains(effect))
                return;

            try
            {
                thumbnailWorker ??= new RenderWorker(previewVideoInfo, "PresetStudio item editor effect thumbnail");
            }
            catch
            {
                return;
            }

            pending.Add(effect);
            _ = RenderThumbnailAsync(thumbnailWorker, effect);
        }

        private async Task RenderThumbnailAsync(RenderWorker targetWorker, EffectPreset effect)
        {
            try
            {
                var imagePath = GetImagePath(effect);
                var image = await targetWorker.Enqueue(renderer =>
                    effect.PreviewImage is null && wanted.Contains(effect)
                        ? renderer.Render(PresetPreviewRenderer.CreateEffectPreviewItems(effect.Template.CreateEffects(), previewVideoInfo.FPS, imagePath), null)
                        : null);

                if (image is not null && effect.PreviewImage is null && animation?.Target != effect)
                {
                    effect.PreviewImage = image;
                    ThumbnailCache.Add(effect);
                }
            }
            catch
            {
            }
            finally
            {
                pending.Remove(effect);
            }
        }
    }
}
