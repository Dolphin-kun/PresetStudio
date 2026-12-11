using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PresetStudio.Model;
using PresetStudio.Settings;
using PresetStudio.ViewModel;
using static PresetStudio.View.VisualTreeSearch;

namespace PresetStudio.View
{
    /// <summary>
    /// アイテム編集のエフェクト一覧の上に出す、エフェクトのプリセットのバー（映像・音声で共通）
    /// </summary>
    internal partial class ItemEditorEffectBar : UserControl
    {
        public event Action? AddRequested;

        /// <summary>ダブルクリック。編集中のアイテムに追加する</summary>
        public event Action<object>? ApplyRequested;

        /// <summary>右クリックメニューでエフェクトを選んで追加する（テンプレートの中の順番）</summary>
        public event Action<object, IReadOnlyList<int>>? ApplyPartRequested;

        /// <summary>マウスを乗せた・クリックした。映像はアニメーション、音声は再生する</summary>
        public event Action<object, bool>? PreviewRequested;

        /// <summary>マウスが離れた</summary>
        public event Action<object>? PreviewEnded;

        public event Action<MouseWheelEventArgs>? WheelPassed;

        public event Action<IReadOnlyList<object>>? RealizedEntriesChanged;

        public IEnumerable? ItemsSource
        {
            get => EffectList.ItemsSource;
            set => EffectList.ItemsSource = value;
        }

        public string AddToolTip
        {
            get => AddButton.ToolTip as string ?? string.Empty;
            set => AddButton.ToolTip = value;
        }

        private object? pressedEntry;

        private Point pressedPoint;

        public ItemEditorEffectBar()
        {
            InitializeComponent();
            ((INotifyCollectionChanged)EffectList.Items).CollectionChanged += (_, _) => ScheduleReport();
            EffectList.AddHandler(PreviewMouseMoveEvent, new MouseEventHandler(EffectList_PreviewMouseMove), true);
            IsVisibleChanged += (_, _) => ScheduleReport();
            UpdatePreviewBackground(null, null);
            System.ComponentModel.PropertyChangedEventManager.AddHandler(PresetStudioSettings.Default, UpdatePreviewBackground, nameof(PresetStudioSettings.PreviewBackground));
        }

        private void UpdatePreviewBackground(object? sender, System.ComponentModel.PropertyChangedEventArgs? e) =>
            Resources["PreviewBackgroundBrush"] = PresetStudioSettings.Default.PreviewBackground;

        private void AddButton_Click(object sender, RoutedEventArgs e) => AddRequested?.Invoke();

        private void EffectList_Loaded(object sender, RoutedEventArgs e)
        {
            if (EffectList.ItemContainerStyle is not null)
                return;

            EffectList.ItemContainerStyle = new Style(typeof(ListBoxItem), EffectList.TryFindResource(typeof(ListBoxItem)) as Style)
            {
                Setters =
                {
                    new Setter(MarginProperty, new Thickness(0)),
                    new Setter(PaddingProperty, new Thickness(0)),
                    new Setter(BorderThicknessProperty, new Thickness(0)),
                    new EventSetter(MouseEnterEvent, new MouseEventHandler(Item_MouseEnter)),
                    new EventSetter(MouseLeaveEvent, new MouseEventHandler(Item_MouseLeave)),
                },
            };
        }

        private void Item_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: { } entry })
                PreviewRequested?.Invoke(entry, false);
        }

        private void Item_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: { } entry })
                PreviewEnded?.Invoke(entry);
        }

        private void EffectList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var entry = FindEntry(e.OriginalSource);
            List<string> labels = entry switch
            {
                EffectPreset effect => [.. effect.Template.Effects.Select(x => x.Label)],
                AudioEffectPreset audio => [.. audio.Template.Effects.Select(x => x.Label)],
                _ => [],
            };
            if (entry is null || labels.Count == 0 || EffectList.ContextMenu is not { } menu)
            {
                e.Handled = true;
                return;
            }

            // チェックしても閉じないようにして、まとめて選んでから追加できるようにする
            var checks = labels.Select(label => new MenuItem { Header = label, IsCheckable = true, IsChecked = true, StaysOpenOnClick = true }).ToList();
            var add = new MenuItem { Header = Texts.AddCheckedEffects };
            add.Click += (_, _) =>
            {
                var indices = checks.Select((check, index) => (check, index)).Where(x => x.check.IsChecked).Select(x => x.index).ToList();
                if (indices.Count > 0)
                    ApplyPartRequested?.Invoke(entry, indices);
            };
            foreach (var check in checks)
                check.Click += (_, _) => add.IsEnabled = checks.Any(x => x.IsChecked);

            menu.Items.Clear();
            menu.Items.Add(add);
            menu.Items.Add(new Separator());
            foreach (var check in checks)
                menu.Items.Add(check);
        }

        private void EffectList_ScrollChanged(object sender, ScrollChangedEventArgs e) => ReportRealizedEntries();

        private void ScheduleReport() => Dispatcher.BeginInvoke(ReportRealizedEntries, DispatcherPriority.Loaded);

        private void ReportRealizedEntries()
        {
            var entries = IsVisible
                ? FindDescendants<ListBoxItem>(EffectList).Select(item => item.DataContext).Where(entry => entry is EffectPreset or AudioEffectPreset).ToList()
                : [];
            RealizedEntriesChanged?.Invoke(entries);
        }

        private void EffectList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var entry = FindEntry(e.OriginalSource);
            pressedEntry = e.ClickCount == 1 ? entry : null;
            pressedPoint = e.GetPosition(EffectList);
            if (entry is null)
                return;

            // ほかのタブと同じく、追加はダブルクリック。クリックはプレビュー
            if (e.ClickCount == 1)
            {
                PreviewRequested?.Invoke(entry, true);
            }
            else if (e.ClickCount == 2)
            {
                EffectList.SelectedItem = null;
                ApplyRequested?.Invoke(entry);
            }
        }

        private void EffectList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (pressedEntry is not { } entry || e.LeftButton != MouseButtonState.Pressed)
                return;

            var delta = e.GetPosition(EffectList) - pressedPoint;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            pressedEntry = null;
            if (PresetStudioViewModel.CreateDragData(entry) is { } data)
                DragDrop.DoDragDrop(EffectList, data.ToDataObject(), DragDropEffects.Copy);
        }

        private void EffectList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => pressedEntry = null;

        private void EffectList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.None && FindDescendants<ScrollViewer>(EffectList).FirstOrDefault() is { ScrollableWidth: > 0 } viewer)
            {
                viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta);
                return;
            }

            WheelPassed?.Invoke(e);
        }

        private object? FindEntry(object source)
        {
            for (var element = source as DependencyObject; element is not null && element != EffectList; element = VisualTreeHelper.GetParent(element))
            {
                // 再生位置のバーは自分で操作を受けるので、カードのクリックとして扱わない
                if (element is ButtonBase or ScrollBar or PlaybackBar)
                    return null;

                if (element is ListBoxItem item)
                    return item.DataContext is EffectPreset or AudioEffectPreset ? item.DataContext : null;
            }

            return null;
        }
    }
}
