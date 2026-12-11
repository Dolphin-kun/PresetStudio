using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PresetStudio.Model;
using PresetStudio.Settings;
using PresetStudio.ViewModel;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using static PresetStudio.View.VisualTreeSearch;

namespace PresetStudio.View
{
    public partial class PresetStudioView : UserControl
    {
        private const double VisiblePrefetchMargin = 300;

        private readonly HashSet<ListBox> hookedLists = [];

        public PresetStudioView()
        {
            InitializeComponent();
            KeepFontToggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.KeepFont)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            KeepFontSizeToggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.KeepFontSize)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            ShowInItemEditorMenuItem.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.ShowInItemEditor)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            ShowInItemEditorMenuItem.Click += (_, _) => PresetStudioSettings.Default.Save();
            ShowEffectsInItemEditorMenuItem.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.ShowEffectsInItemEditor)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            ShowEffectsInItemEditorMenuItem.Click += (_, _) => PresetStudioSettings.Default.Save();
            ShowAudioEffectsInItemEditorMenuItem.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.ShowEffectsInItemEditor)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            ShowAudioEffectsInItemEditorMenuItem.Click += (_, _) => PresetStudioSettings.Default.Save();
            ReplaceEffectsToggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.ReplaceEffects)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            SelectEffectsOnSaveMenuItem.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(PresetStudioSettings.SelectEffectsOnSave)) { Source = PresetStudioSettings.Default, Mode = BindingMode.TwoWay });
            SelectEffectsOnSaveMenuItem.Click += (_, _) => PresetStudioSettings.Default.Save();
            UpdatePreviewBackground(null, null);
            System.ComponentModel.PropertyChangedEventManager.AddHandler(PresetStudioSettings.Default, UpdatePreviewBackground, nameof(PresetStudioSettings.PreviewBackground));

            var tachieRatio = PresetStudioSettings.Default.TachieSplitRatio;
            TachieTopRow.Height = new GridLength(tachieRatio, GridUnitType.Star);
            TachieBottomRow.Height = new GridLength(1 - tachieRatio, GridUnitType.Star);

            dragStarter = new DragStarter(this, entry =>
            {
                if (DataContext is not PresetStudioViewModel)
                    return null;

                RestorePressedSelection(entry);
                return PresetStudioViewModel.CreateDragData(entry);
            });
            dragStarter.DragFinished += () =>
            {
                pressedSelection = null;
                HideInsertionMark();
            };
            AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(PresetPointer_Down), true);

            AllowDrop = true;
            DragOver += Reorder_DragOver;
            Drop += Reorder_Drop;
            DragLeave += (_, _) => HideInsertionMark();
        }

        private void UpdatePreviewBackground(object? sender, System.ComponentModel.PropertyChangedEventArgs? e) =>
            Resources["PreviewBackgroundBrush"] = PresetStudioSettings.Default.PreviewBackground;

        private void TachieSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            var total = TachieTopRow.ActualHeight + TachieBottomRow.ActualHeight;
            if (total <= 0)
                return;

            PresetStudioSettings.Default.TachieSplitRatio = TachieTopRow.ActualHeight / total;
            PresetStudioSettings.Default.Save();
        }

        // クリック（ボタンを離したとき）で開くと、離した操作が下の一覧まで届いてすぐ閉じてしまうので、押したときに開いて止める
        private void SettingsButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Button { ContextMenu: { } menu } button)
                return;

            e.Handled = true;
            menu.DataContext = DataContext;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private InsertionAdorner? insertionMark;

        private void Reorder_DragOver(object sender, DragEventArgs e)
        {
            if (GetImportFiles(e) is { } files)
            {
                e.Effects = files.Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
                return;
            }

            if (PresetDragData.GetEntry(e.Data) is null)
                return;

            if (FindFolderTarget(e) is { } folderTarget)
            {
                ShowInsertionMark(folderTarget.Element, isAfter: false, isInside: true);
                e.Effects = DragDropEffects.Move;
            }
            else if (FindReorderTarget(e) is { } target)
            {
                ShowInsertionMark(target.Container, target.IsAfter);
                e.Effects = DragDropEffects.Move;
            }
            else
            {
                HideInsertionMark();
                e.Effects = DragDropEffects.None;
            }

            e.Handled = true;
        }

        private void Reorder_Drop(object sender, DragEventArgs e)
        {
            if (GetImportFiles(e) is { } files)
            {
                e.Handled = true;
                if (files.Count > 0 && DataContext is PresetStudioViewModel importer)
                {
                    // ドロップ元のアプリを待たせないよう、ドロップが終わってから取り込む
                    Dispatcher.BeginInvoke(() => importer.ImportPresetFiles(files), DispatcherPriority.Background);
                }
                return;
            }

            if (PresetDragData.GetEntry(e.Data) is not { } source)
                return;

            HideInsertionMark();
            e.Handled = true;
            if (FindFolderTarget(e) is { } folderTarget && DataContext is PresetStudioViewModel mover)
            {
                e.Effects = DragDropEffects.Move;
                mover.MoveToFolder(source, folderTarget.Folder);
                return;
            }

            if (FindReorderTarget(e) is not { } target || DataContext is not PresetStudioViewModel viewModel)
                return;

            e.Effects = DragDropEffects.Move;
            viewModel.Reorder(source, target.Entry, target.IsAfter);
        }

        /// <summary>テキストタブに落とされたファイルのうち、取り込める JSON。ファイルのドラッグでなければ null</summary>
        private static List<string>? GetImportFiles(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return null;

            // タブの中身は TabItem の子ではなく TabControl の下に表示されるので、選ばれているタブで判断する
            if (FindAncestor<TabControl>(e.OriginalSource as DependencyObject) is not { SelectedItem: TabItem { Tag: "Text" } })
                return [];

            return e.Data.GetData(DataFormats.FileDrop) is string[] paths ? [.. paths.Where(PresetImporter.CanImport)] : [];
        }

        /// <summary>プリセットをフォルダの上か「上のフォルダへ」ボタンに落としたときの、移す先のフォルダ</summary>
        private (UIElement Element, string Folder)? FindFolderTarget(DragEventArgs e)
        {
            if (PresetDragData.GetEntry(e.Data) is not TextStylePreset source || DataContext is not PresetStudioViewModel viewModel)
                return null;

            var element = e.OriginalSource as DependencyObject;
            if (FindAncestor<Button>(element) is { } button && button == UpFolderButton)
                return viewModel.ParentFolder is { } parent && viewModel.CanMoveToFolder(source, parent) ? (button, parent) : null;

            if (FindAncestor<ListBoxItem>(element) is { DataContext: FolderEntry folder } container)
                return viewModel.CanMoveToFolder(source, folder.Path) ? (container, folder.Path) : null;

            return null;
        }

        private (ListBoxItem Container, object Entry, bool IsAfter)? FindReorderTarget(DragEventArgs e)
        {
            if (PresetDragData.GetEntry(e.Data) is not { } source || DataContext is not PresetStudioViewModel viewModel)
                return null;

            var element = e.OriginalSource as DependencyObject;
            while (element is not null and not ListBoxItem)
                element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

            if (element is not ListBoxItem { DataContext: { } entry } container || !viewModel.CanReorder(source, entry))
                return null;

            // 一覧は横に並べて折り返すので、項目の左右どちら側に落としたかで前後を決める
            var isAfter = e.GetPosition(container).X > container.ActualWidth / 2;
            return (container, entry, isAfter);
        }

        private void ShowInsertionMark(UIElement container, bool isAfter, bool isInside = false)
        {
            if (insertionMark is { } current && current.AdornedElement == container && current.IsAfter == isAfter && current.IsInside == isInside)
                return;

            HideInsertionMark();
            if (AdornerLayer.GetAdornerLayer(container) is not { } layer)
                return;

            insertionMark = new InsertionAdorner(container, isAfter, isInside);
            layer.Add(insertionMark);
        }

        private void HideInsertionMark()
        {
            if (insertionMark is not { } mark)
                return;

            insertionMark = null;
            AdornerLayer.GetAdornerLayer(mark.AdornedElement)?.Remove(mark);
        }

        private void TabControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not TabControl tabs)
                return;

            var hidden = PresetStudioSettings.Default.HiddenTabs;
            foreach (var tab in tabs.Items.OfType<TabItem>())
                tab.Visibility = hidden.Contains(GetTabKey(tab)) ? Visibility.Collapsed : Visibility.Visible;

            if (tabs.Items.OfType<TabItem>().All(tab => tab.Visibility != Visibility.Visible) && tabs.Items.OfType<TabItem>().FirstOrDefault() is { } first)
                first.Visibility = Visibility.Visible;

            EnsureVisibleSelection(tabs);
        }

        private void TabControl_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not TabControl tabs || e.OriginalSource is not DependencyObject source)
                return;

            var element = source;
            while (element is not null and not TabItem)
                element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

            if (element is not TabItem clicked || ItemsControl.ItemsControlFromItemContainer(clicked) != tabs)
                return;

            var menu = new ContextMenu { PlacementTarget = clicked };
            var tabItems = tabs.Items.OfType<TabItem>().ToList();
            foreach (var tab in tabItems)
            {
                var isVisible = tab.Visibility == Visibility.Visible;
                var item = new MenuItem
                {
                    Header = tab.Header,
                    IsCheckable = true,
                    IsChecked = isVisible,
                    IsEnabled = !isVisible || tabItems.Count(other => other.Visibility == Visibility.Visible) > 1,
                };
                item.Click += (_, _) => SetTabVisible(tabs, tab, item.IsChecked);
                menu.Items.Add(item);
            }

            menu.IsOpen = true;
            e.Handled = true;
        }

        private static void SetTabVisible(TabControl tabs, TabItem tab, bool isVisible)
        {
            tab.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            var hidden = PresetStudioSettings.Default.HiddenTabs;
            var key = GetTabKey(tab);
            hidden.Remove(key);
            if (!isVisible)
                hidden.Add(key);

            PresetStudioSettings.Default.Save();
            EnsureVisibleSelection(tabs);
        }

        private static void EnsureVisibleSelection(TabControl tabs)
        {
            if (tabs.SelectedItem is TabItem { Visibility: Visibility.Visible })
                return;

            tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(tab => tab.Visibility == Visibility.Visible);
        }

        private static string GetTabKey(TabItem tab) => tab.Tag as string ?? string.Empty;

        private readonly DragStarter dragStarter;
        // Ctrl / Shift で選んだ項目のどれかを押すと、一覧は押した瞬間に選択を 1 つにしてしまう。
        // そのままドラッグしたときは押す前の選択に戻して、選んだものをまとめて動かせるようにする
        private (ListBox List, List<object> Items)? pressedSelection;

        private void RememberPressedSelection(MouseButtonEventArgs e)
        {
            pressedSelection = null;
            if (e.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None || DragStarter.FindEntry(e.OriginalSource as DependencyObject) is not { } entry)
                return;

            if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not { IsSelected: true } container
                || ItemsControl.ItemsControlFromItemContainer(container) is not ListBox { SelectedItems.Count: > 1 } list)
                return;

            List<object> items = [.. list.SelectedItems.Cast<object>()];
            if (items.Contains(entry))
                pressedSelection = (list, items);
        }

        private void RestorePressedSelection(object entry)
        {
            if (pressedSelection is not { } pressed || !pressed.Items.Contains(entry))
                return;

            pressedSelection = null;
            if (pressed.List.SelectedItems.Count == pressed.Items.Count)
                return;

            pressed.List.SelectedItems.Clear();
            foreach (var item in pressed.Items)
                pressed.List.SelectedItems.Add(item);
        }

        private void PresetPointer_Down(object sender, MouseButtonEventArgs e)
        {
            RememberPressedSelection(e);

            // Alt を押しながらなら、フォントとサイズ以外を適用する（ApplyPreset 側で見る）
            if (e.ClickCount == 2
                && (Keyboard.Modifiers & ~ModifierKeys.Alt) == ModifierKeys.None
                && DragStarter.FindEntry(e.OriginalSource as DependencyObject) is TextStylePreset preset
                && DataContext is PresetStudioViewModel viewModel)
            {
                viewModel.ApplyByDoubleClick(preset);
            }
        }

        private void ThumbnailList_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not ListBox list)
                return;

            if (hookedLists.Add(list))
            {
                ((INotifyCollectionChanged)list.Items).CollectionChanged += (_, _) =>
                    Dispatcher.BeginInvoke(() => ReportVisibleItems(list), DispatcherPriority.Loaded);
            }

            ReportVisibleItems(list);
        }

        private bool isRestoringGroup;

        private void GroupExpander_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not Expander expander)
                return;

            // 仮想化でコンテナが別のグループに使い回されたときも状態を合わせる
            if (expander.Tag is null)
            {
                expander.Tag = true;
                expander.DataContextChanged += (_, _) => RestoreGroupState(expander);
            }
            RestoreGroupState(expander);
        }

        private void RestoreGroupState(Expander expander)
        {
            if (GetGroupKey(expander) is not { } key)
                return;

            isRestoringGroup = true;
            try
            {
                expander.IsExpanded = !PresetStudioSettings.Default.CollapsedGroups.Contains(key);
            }
            finally
            {
                isRestoringGroup = false;
            }
        }

        private void GroupExpander_Toggled(object sender, RoutedEventArgs e)
        {
            if (isRestoringGroup || !ReferenceEquals(e.OriginalSource, sender) || sender is not Expander expander || GetGroupKey(expander) is not { } key)
                return;

            var collapsed = PresetStudioSettings.Default.CollapsedGroups;
            var changed = expander.IsExpanded ? collapsed.Remove(key) : !collapsed.Contains(key);
            if (!expander.IsExpanded && changed)
                collapsed.Add(key);
            if (changed)
                PresetStudioSettings.Default.Save();

            if (expander.IsExpanded && FindAncestor<ListBox>(expander) is { } list)
                Dispatcher.BeginInvoke(() => ReportVisibleItems(list), DispatcherPriority.Loaded);
        }

        private static string? GetGroupKey(FrameworkElement element)
        {
            if (element.DataContext is not CollectionViewGroup group || FindAncestor<ListBox>(element) is not { } list)
                return null;

            return GroupState.GetKey(list) is { } listKey ? listKey + "/" + group.Name : null;
        }

        private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
        {
            while (element is not null)
            {
                if (element is T found)
                    return found;
                element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
            return null;
        }

        private void VariantDot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: TextStylePreset variant } element
                || FindAncestor<ListBoxItem>(element)?.DataContext is not TextStylePreset preset
                || DataContext is not PresetStudioViewModel viewModel)
                return;

            viewModel.ShowVariant(preset, variant);
            e.Handled = true;
        }

        private void ChangeDotColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: TextStylePreset variant })
                return;

            var (cancelled, color) = ColorInputWindow.Show(variant.DotColor ?? variant.Item.FontColor, Window.GetWindow(this));
            if (!cancelled)
                PresetStudioViewModel.SetDotColor(variant, color);
        }

        private void UseTextColorForDot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: TextStylePreset variant })
                PresetStudioViewModel.SetDotColor(variant, null);
        }

        private readonly HashSet<ListBox> pendingVisibleReports = [];

        // サイズ変更やスクロールで何回も呼ばれても、見えているカードを探すのは落ち着いてから 1 回だけ
        private void ThumbnailList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (sender is not ListBox list || !pendingVisibleReports.Add(list))
                return;

            Dispatcher.BeginInvoke(() =>
            {
                pendingVisibleReports.Remove(list);
                ReportVisibleItems(list);
            }, DispatcherPriority.Background);
        }

        private void ThumbnailList_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is ListBox list)
                Dispatcher.BeginInvoke(() => ReportVisibleItems(list), DispatcherPriority.Loaded);
        }

        private void ReportVisibleItems(ListBox list)
        {
            if (DataContext is not PresetStudioViewModel viewModel)
                return;

            var items = new List<IPreviewItem>();
            if (list.IsVisible && list.ActualHeight > 0)
            {
                var viewport = new Rect(0, -VisiblePrefetchMargin, list.ActualWidth, list.ActualHeight + VisiblePrefetchMargin * 2);
                foreach (var container in FindDescendants<ListBoxItem>(list))
                {
                    if (!container.IsVisible || !IsInViewport(container, list, viewport))
                        continue;

                    switch (container.DataContext)
                    {
                        case TextStylePreset preset:
                            items.Add(preset.Current);
                            break;
                        case IPreviewItem item:
                            items.Add(item);
                            break;
                    }
                }
            }

            viewModel.UpdateVisibleItems(list, items);
        }

        private static bool IsInViewport(FrameworkElement element, Visual ancestor, Rect viewport)
        {
            try
            {
                return viewport.IntersectsWith(element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize)));
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private void FavoriteButton_Click(object sender, RoutedEventArgs e) =>
            Dispatcher.BeginInvoke(PresetLibrary.NotifyFavoriteChanged, DispatcherPriority.Background);

        private void TemplateItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is PlaybackBar)
                return;

            if (e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && sender is ListBoxItem { DataContext: TemplatePreset template } && DataContext is PresetStudioViewModel viewModel)
                viewModel.ToggleTemplateAudio(template);
        }

        private void TemplateItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is PlaybackBar || sender is not ListBoxItem item || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.AddTemplateCommand.CanExecute(item.DataContext))
                viewModel.AddTemplateCommand.Execute(item.DataContext);
        }

        private void ThumbnailList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;

            for (var element = e.OriginalSource as DependencyObject; element is not null && element != sender; element = VisualTreeHelper.GetParent(element))
            {
                if (element is ListBoxItem { DataContext: TextStylePreset })
                    return;
            }

            (ThumbnailSize.GetLayout((DependencyObject)sender) as ThumbnailLayout)?.ChangeScale(e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        }

        private void PresetTab_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.XButton1 || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.GoUpFolderCommand.CanExecute(null))
                viewModel.GoUpFolderCommand.Execute(null);

            e.Handled = true;
        }

        private void FolderItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBoxItem item || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.OpenFolderCommand.CanExecute(item.DataContext))
                viewModel.OpenFolderCommand.Execute(item.DataContext);
        }

        private void TemplateFolderItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBoxItem item || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.OpenTemplateFolderCommand.CanExecute(item.DataContext))
                viewModel.OpenTemplateFolderCommand.Execute(item.DataContext);
            e.Handled = true;
        }

        private void TemplateTab_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.XButton1 || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.GoUpTemplateFolderCommand.CanExecute(null))
                viewModel.GoUpTemplateFolderCommand.Execute(null);

            e.Handled = true;
        }

        private void EffectItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBoxItem item || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.AddEffectCommand.CanExecute(item.DataContext))
                viewModel.AddEffectCommand.Execute(item.DataContext);
        }

        private void PreviewItem_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: IPreviewItem target } && DataContext is PresetStudioViewModel viewModel)
                viewModel.StartPreviewAnimation(target);
        }

        private void PreviewItem_MouseLeave(object sender, MouseEventArgs e)
        {
            if (DataContext is PresetStudioViewModel viewModel)
                viewModel.StopPreviewAnimation();
        }

        private void PresetItem_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is FrameworkElement { ContextMenu: { } menu } && menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.Tag is "PartMenu") is { } partMenu)
                TextStylePartMenu.Fill(partMenu, PartMenuItem_Click);
        }

        private void PartMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem { Tag: TextStyleParts parts } && TextStylePartMenu.FindPreset(sender) is { } preset && DataContext is PresetStudioViewModel viewModel)
                viewModel.ApplyPresetParts(preset, parts);
        }

        private void MenuButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Button { ContextMenu: { } menu } button)
                return;

            e.Handled = true;
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void RuleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.RuleImages.SetSelected(list.SelectedItems.Cast<object>());
        }

        private void FontTab_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true && DataContext is PresetStudioViewModel viewModel)
                viewModel.Fonts.Refresh();
        }

        private void FontItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;

            for (var element = e.OriginalSource as DependencyObject; element is not null && element != sender; element = VisualTreeHelper.GetParent(element))
            {
                if (element is System.Windows.Controls.Primitives.ButtonBase)
                    return;
            }

            if (Keyboard.Modifiers == ModifierKeys.None && sender is ListBoxItem { DataContext: FontEntry entry } && DataContext is PresetStudioViewModel viewModel)
                viewModel.Fonts.Apply(entry);
        }

        private void FontList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.Fonts.SetSelected(list.SelectedItems.Cast<object>());
        }

        private void FontFavoriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is PresetStudioViewModel viewModel)
                Dispatcher.BeginInvoke(viewModel.Fonts.SaveFavorites, DispatcherPriority.Background);
        }

        private void TachieTab_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is not true || DataContext is not PresetStudioViewModel viewModel)
                return;

            // 表示が切り替わる途中で一覧を入れ替えると ComboBox の選択が外れることがあるため、レイアウトが終わってから更新する
            Dispatcher.BeginInvoke(() =>
            {
                viewModel.Tachie.RefreshCharacters();
                viewModel.Tachie.RebuildEntries();
            }, DispatcherPriority.Loaded);
        }

        private void FaceEditor_PropertyEditorAttributeCreated(object? sender, PropertyEditorAttributeCreatedArgs e)
        {
            if (e.PropertyEditorAttribute is IPropertyEditorForTachieParameterAttribute attribute && DataContext is PresetStudioViewModel { Tachie.SelectedCharacter: { } character })
                attribute.CharacterParameter = character.TachieCharacterParameter;
        }

        private void FaceEditor_EndEdit(object? sender, EventArgs e)
        {
            if (DataContext is PresetStudioViewModel viewModel)
                viewModel.Tachie.ApplyEditingToSelection();
        }

        private void FacePartItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: FacePartOption option } item && DataContext is PresetStudioViewModel viewModel)
            {
                viewModel.Tachie.SelectPart(option);
                item.IsSelected = false;
            }
        }

        private void TachieList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.Tachie.SetSelected(list.SelectedItems.Cast<object>());
        }

        private void TachieItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || Keyboard.Modifiers != ModifierKeys.None || sender is not ListBoxItem { DataContext: IPreviewItem entry } || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (viewModel.Tachie.ApplyCommand.CanExecute(entry))
                viewModel.Tachie.ApplyCommand.Execute(entry);
        }

        private void RuleTab_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true && DataContext is PresetStudioViewModel viewModel)
                viewModel.RuleImages.Refresh();
        }

        private void RuleItem_MouseEnter(object sender, MouseEventArgs e)
        {
            if (DataContext is not PresetStudioViewModel viewModel || sender is not ListBoxItem item)
                return;

            switch (item.DataContext)
            {
                case RuleImagePreset rule:
                    viewModel.StopPreviewAnimation();
                    viewModel.RuleImages.StartAnimation(rule);
                    break;
                case TransitionPreset transition:
                    viewModel.RuleImages.StopAnimation();
                    viewModel.StartPreviewAnimation(transition);
                    break;
            }
        }

        private void RuleItem_MouseLeave(object sender, MouseEventArgs e)
        {
            if (DataContext is not PresetStudioViewModel viewModel)
                return;

            viewModel.RuleImages.StopAnimation();
            viewModel.StopPreviewAnimation();
        }

        private void RuleItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: ITransitionEntry entry } && DataContext is PresetStudioViewModel viewModel && viewModel.RuleImages.ApplyCommand.CanExecute(entry))
                viewModel.RuleImages.ApplyCommand.Execute(entry);
        }

        private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.SetSelectedEntries(list.SelectedItems.Cast<object>());
        }

        private void AudioEffectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.AudioEffects.SetSelected(list.SelectedItems.Cast<object>());
        }

        private void AudioEffectItem_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: AudioEffectPreset preset } && DataContext is PresetStudioViewModel viewModel)
                viewModel.AudioEffects.RequestWaveform(preset);
        }

        private void AudioEffectItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is PlaybackBar || sender is not ListBoxItem { DataContext: AudioEffectPreset preset } || DataContext is not PresetStudioViewModel viewModel)
                return;

            if (e.ClickCount == 2)
            {
                if (viewModel.AudioEffects.AddEffectCommand.CanExecute(preset))
                    viewModel.AudioEffects.AddEffectCommand.Execute(preset);
                return;
            }

            if (e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && viewModel.AudioEffects.PlayCommand.CanExecute(preset))
                viewModel.AudioEffects.PlayCommand.Execute(preset);
        }

        private void EffectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.SetSelectedEffects(list.SelectedItems.Cast<object>());
        }

        private void TemplateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && DataContext is PresetStudioViewModel viewModel)
                viewModel.SetSelectedTemplates(list.SelectedItems.Cast<object>());
        }

        private void ListItem_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

        private void PresetItem_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;

            if (sender is not ListBoxItem { DataContext: TextStylePreset preset } || DataContext is not PresetStudioViewModel viewModel)
                return;

            viewModel.MoveVariant(preset, e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        }
    }
}
