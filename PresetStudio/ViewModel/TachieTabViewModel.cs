using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using PresetStudio.Model;
using PresetStudio.Settings;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;
using YmmJson = YukkuriMovieMaker.Json.Json;

namespace PresetStudio.ViewModel
{
    internal sealed class TachieTabViewModel : Bindable
    {
        private readonly Func<Timeline?> getTimeline;
        private readonly Func<IReadOnlyList<IItem>> getSelectedItems;
        private readonly Action recordUndo;
        private readonly Dictionary<string, FacePreset> defaultFaces = [];
        private IReadOnlyList<IPreviewItem> selectedEntries = [];

        public ObservableCollection<Character> Characters { get; } = [];

        public ObservableCollection<IPreviewItem> Entries { get; } = [];

        private bool isSyncingCharacters;

        private Character? selectedCharacter;
        public Character? SelectedCharacter
        {
            get => selectedCharacter;
            set
            {
                // 一覧の入れ替え中や、タブの切り替え・最小化で ComboBox が一時的に null を書き戻すことがある。
                // ユーザーが null を選ぶ手段はないので、選べるキャラクターがある間は無視して表示を元に戻す。
                if (value is null && (isSyncingCharacters || selectedCharacter is not null && Characters.Contains(selectedCharacter)))
                {
                    Dispatcher.CurrentDispatcher.BeginInvoke(() => OnPropertyChanged(nameof(SelectedCharacter)), DispatcherPriority.DataBind);
                    return;
                }

                if (!Set(ref selectedCharacter, value, nameof(SelectedCharacter), nameof(HasNoTachie)))
                    return;

                // ツールを閉じると VM が作り直されるので、選んだキャラクターは設定に保存して引き継ぐ
                if (value is not null && Settings.TachieCharacterName != value.Name)
                {
                    Settings.TachieCharacterName = value.Name;
                    Settings.Save();
                }
                RebuildEntries();
            }
        }

        public bool HasNoTachie => selectedCharacter is { } character && !CharacterProvider.HasTachie(character);

        private IPreviewItem? selectedEntry;
        public IPreviewItem? SelectedEntry
        {
            get => selectedEntry;
            set
            {
                if (!Set(ref selectedEntry, value))
                    return;

                BeginEdit(value as FacePreset);
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private FacePreset? editingSource;

        private ITachieFaceParameter? editingFace;
        public ITachieFaceParameter? EditingFace
        {
            get => editingFace;
            private set
            {
                Set(ref editingFace, value, nameof(EditingFace), nameof(IsEditing), nameof(ShowsPropertyEditor));
            }
        }

        public bool IsEditing => editingFace is not null;

        public ObservableCollection<FacePartOption> EditingParts { get; } = [];

        private bool hasParts;
        public bool HasParts { get => hasParts; private set => Set(ref hasParts, value, nameof(HasParts), nameof(ShowsPropertyEditor)); }

        public bool ShowsPropertyEditor => IsEditing && !hasParts;

        private int partsGeneration;

        public ActionCommand SaveEditingAsNewCommand { get; }

        public ActionCommand OverwriteEditingCommand { get; }

        public ActionCommand AddCommand { get; }

        public ActionCommand DeleteCommand { get; }

        public ActionCommand RenameCommand { get; }

        public ActionCommand ApplyCommand { get; }

        public ActionCommand ShowHiddenCommand { get; }

        private static PresetStudioSettings Settings => PresetStudioSettings.Default;

        public TachieTabViewModel(Func<Timeline?> getTimeline, Func<IReadOnlyList<IItem>> getSelectedItems, Action recordUndo)
        {
            this.getTimeline = getTimeline;
            this.getSelectedItems = getSelectedItems;
            this.recordUndo = recordUndo;

            SaveEditingAsNewCommand = new ActionCommand(_ => IsEditing, _ => SaveEditingAsNew());
            OverwriteEditingCommand = new ActionCommand(_ => IsEditing && editingSource is { IsDefault: false }, _ => OverwriteEditing());

            AddCommand = new ActionCommand(_ => GetSourceItem() is not null, _ => Add());
            DeleteCommand = new ActionCommand(
                parameter => GetTargets(parameter).Any(IsDeletable),
                parameter => Delete(GetTargets(parameter)));
            RenameCommand = new ActionCommand(
                parameter => GetTargets(parameter) is [var entry] && IsUserEntry(entry),
                parameter => Rename(GetTargets(parameter)[0]));
            ShowHiddenCommand = new ActionCommand(
                _ => selectedCharacter is { } character && EntryKeys.IsHidden(EntryKeys.GetDefaultFace(character.Name)),
                _ => ShowHidden());
            ApplyCommand = new ActionCommand(
                parameter => (parameter as IPreviewItem ?? SelectedEntry) is FacePreset or TachieItemPreset && getTimeline() is not null,
                parameter => Apply(parameter as IPreviewItem ?? SelectedEntry));

            CollectionViewSource.GetDefaultView(Entries).GroupDescriptions.Add(new PropertyGroupDescription(nameof(FacePreset.GroupLabel)));
            CollectionViewSource.GetDefaultView(EditingParts).GroupDescriptions.Add(new PropertyGroupDescription(nameof(FacePartOption.Group)));

            // VM は開き直すたびに作り直される。タブの表示切り替えを待たずに、保存しておいたキャラクターで一覧を用意しておく
            RefreshCharacters();
        }

        private void BeginEdit(FacePreset? face)
        {
            editingSource = face;
            EditingFace = face?.FaceParameter is { } parameter ? YmmJson.GetClone(parameter) : null;
            _ = LoadPartsAsync();
        }

        private async Task LoadPartsAsync()
        {
            var generation = ++partsGeneration;
            EditingParts.Clear();
            HasParts = false;
            if (editingSource is not { } source || editingFace is not { } face || CharacterProvider.Find(source.CharacterName, getTimeline()) is not { } character)
                return;

            var dispatcher = Dispatcher.CurrentDispatcher;
            var options = await FacePartProvider.CreateOptionsAsync(character, face);
            await dispatcher.InvokeAsync(() =>
            {
                if (generation != partsGeneration)
                    return;

                foreach (var option in options)
                    EditingParts.Add(option);
                HasParts = options.Count > 0;
            });

            foreach (var option in options)
            {
                if (generation != partsGeneration)
                    return;

                await option.LoadImageAsync();
            }
        }

        public void SelectPart(FacePartOption option)
        {
            if (editingFace is null || option.Apply(editingFace) is not { } face)
                return;

            EditingFace = face;
            foreach (var part in EditingParts)
                part.UpdateCurrent(face);
            ApplyEditingToSelection();
        }

        public void ApplyEditingToSelection()
        {
            if (getTimeline() is not { } timeline || editingSource is null || editingFace is null)
                return;

            if (ApplyFaceToSelection(timeline, CreateEditingPreset(editingSource.Name)))
                recordUndo();
        }

        private FacePreset CreateEditingPreset(string name) => new()
        {
            Name = name,
            CharacterName = editingSource?.CharacterName ?? string.Empty,
            FaceParameter = editingFace is null ? null : YmmJson.GetClone(editingFace),
            FaceEffects = CloneEffects(editingSource?.FaceEffects ?? []),
        };

        private void SaveEditingAsNew()
        {
            if (ShowNameInput(Texts.SaveAsNewFace, isTachie: false, string.Empty, editingSource?.Folder ?? string.Empty) is not { Name: var name } input)
                return;

            var preset = CreateEditingPreset(name);
            preset.Folder = input.Category;
            Settings.FacePresets.Add(preset);
            Settings.Save();
            RebuildEntries();
            SelectedEntry = preset;
        }

        private void OverwriteEditing()
        {
            if (editingSource is not { IsDefault: false } source || editingFace is null)
                return;

            if (!PresetLibrary.Confirm(string.Format(Texts.ConfirmOverwrite, source.Name)))
                return;

            source.FaceParameter = YmmJson.GetClone(editingFace);
            source.PreviewImage = null;
            Settings.Save();
            RebuildEntries();
        }

        private static bool IsDeletable(IPreviewItem entry) => entry is FacePreset or TachieItemPreset;

        private static bool IsUserEntry(IPreviewItem entry) => entry is FacePreset { IsDefault: false } or TachieItemPreset;

        public static bool CanReorder(object source, object target) => !ReferenceEquals(source, target) && (source, target) switch
        {
            (FacePreset { IsDefault: false }, FacePreset { IsDefault: false }) => true,
            (TachieItemPreset, TachieItemPreset) => true,
            _ => false,
        };

        public void Reorder(object source, object target, bool after)
        {
            var folderChanged = (source, target) switch
            {
                (FacePreset from, FacePreset to) => from.Folder != to.Folder,
                (TachieItemPreset from, TachieItemPreset to) => from.Folder != to.Folder,
                _ => false,
            };
            var moved = (source, target) switch
            {
                (FacePreset from, FacePreset to) => ListOrder.Move(Settings.FacePresets, from, to, after),
                (TachieItemPreset from, TachieItemPreset to) => ListOrder.Move(Settings.TachiePresets, from, to, after),
                _ => false,
            };
            if (folderChanged)
            {
                switch (source, target)
                {
                    case (FacePreset from, FacePreset to):
                        from.Folder = to.Folder;
                        break;
                    case (TachieItemPreset from, TachieItemPreset to):
                        from.Folder = to.Folder;
                        break;
                }

                // グループ分けは項目を入れ直さないと反映されない
                Settings.Save();
                RebuildEntries();
                SelectedEntry = (IPreviewItem)source;
                return;
            }

            if (!moved)
                return;

            // 一覧は保存順の部分集合なので、同じ移動をすれば選択を保ったまま並びが揃う
            ListOrder.Move(Entries, (IPreviewItem)source, (IPreviewItem)target, after);
            Settings.Save();
        }

        private void ShowHidden()
        {
            if (selectedCharacter is not { } character)
                return;

            Settings.HiddenEntries.Remove(EntryKeys.GetDefaultFace(character.Name));
            Settings.Save();
            RebuildEntries();
        }

        public void SetSelected(IEnumerable<object> items)
        {
            selectedEntries = [.. items.OfType<IPreviewItem>()];
            CommandManager.InvalidateRequerySuggested();
        }

        private List<IPreviewItem> GetTargets(object? parameter)
        {
            if (parameter is IPreviewItem target)
                return selectedEntries.Contains(target) ? [.. selectedEntries] : [target];

            if (selectedEntries.Count > 0)
                return [.. selectedEntries];

            return SelectedEntry is null ? [] : [SelectedEntry];
        }

        public void RefreshCharacters()
        {
            var characters = CharacterProvider.GetCharacters(getTimeline()).ToList();
            var name = selectedCharacter?.Name ?? Settings.TachieCharacterName;
            if (!characters.SequenceEqual(Characters))
            {
                // Clear して入れ直すと ComboBox の選択が外れるので、差分だけ入れ替える
                isSyncingCharacters = true;
                try
                {
                    for (var i = Characters.Count - 1; i >= 0; i--)
                    {
                        if (!characters.Contains(Characters[i]))
                            Characters.RemoveAt(i);
                    }

                    for (var i = 0; i < characters.Count; i++)
                    {
                        var index = Characters.IndexOf(characters[i]);
                        if (index < 0)
                            Characters.Insert(i, characters[i]);
                        else if (index != i)
                            Characters.Move(index, i);
                    }
                }
                finally
                {
                    isSyncingCharacters = false;
                }
            }

            var target = (selectedCharacter is not null && Characters.Contains(selectedCharacter) ? selectedCharacter : null)
                ?? Characters.FirstOrDefault(character => character.Name == name)
                ?? Characters.FirstOrDefault(CharacterProvider.HasTachie)
                ?? Characters.FirstOrDefault();

            if (ReferenceEquals(target, selectedCharacter))
                OnPropertyChanged(nameof(SelectedCharacter));
            else
                SelectedCharacter = target;
        }

        public void RebuildEntries()
        {
            Entries.Clear();
            if (selectedCharacter is not { } character)
                return;

            if (CharacterProvider.HasTachie(character) && !EntryKeys.IsHidden(EntryKeys.GetDefaultFace(character.Name)))
                Entries.Add(GetDefaultFace(character));
            // グループは最初に出てきた順に並ぶので、フォルダなしを先にしてフォルダ名順に並べる（OrderBy は安定なので中は保存順のまま）
            foreach (var face in Settings.FacePresets.Where(face => face.CharacterName == character.Name).OrderBy(face => face.Folder.Length > 0).ThenBy(face => face.Folder, StringComparer.CurrentCulture))
                Entries.Add(face);

            foreach (var tachie in Settings.TachiePresets.Where(tachie => tachie.CharacterName == character.Name).OrderBy(tachie => tachie.Folder.Length > 0).ThenBy(tachie => tachie.Folder, StringComparer.CurrentCulture))
                Entries.Add(tachie);
        }

        private FacePreset GetDefaultFace(Character character)
        {
            if (defaultFaces.TryGetValue(character.Name, out var cached) && ReferenceEquals(cached.FaceParameter, character.TachieDefaultFaceParameter))
                return cached;

            var face = new FacePreset
            {
                Name = Texts.DefaultFace,
                CharacterName = character.Name,
                FaceParameter = character.TachieDefaultFaceParameter,
                FaceEffects = character.TachieDefaultFaceEffects,
                IsDefault = true,
            };
            defaultFaces[character.Name] = face;
            return face;
        }

        private IItem? GetSourceItem() => getSelectedItems().FirstOrDefault(item => item switch
        {
            TachieFaceItem { Character: not null, TachieFaceParameter: not null } => true,
            VoiceItem { Character: not null, TachieFaceParameter: not null } => true,
            TachieItem { Character: not null } => true,
            _ => false,
        });

        private void Add()
        {
            if (GetSourceItem() is not { } item)
                return;

            var isTachie = item is TachieItem;
            var title = isTachie ? Texts.SaveTachieItem : Texts.SaveFace;
            if (ShowNameInput(title, isTachie, string.Empty, string.Empty) is not { Name: var name, Category: var folder })
                return;

            Character character;
            switch (item)
            {
                case TachieItem tachie:
                    character = tachie.Character;
                    var clone = (TachieItem)tachie.GetClone();
                    clone.Frame = 0;
                    clone.Layer = 0;
                    Settings.TachiePresets.Add(new TachieItemPreset { Name = name, CharacterName = character.Name, Item = clone, Folder = folder });
                    break;
                case TachieFaceItem face:
                    character = face.Character;
                    Settings.FacePresets.Add(CreateFacePreset(name, folder, character, face.TachieFaceParameter, face.TachieFaceEffects));
                    break;
                case VoiceItem voice:
                    character = voice.Character;
                    Settings.FacePresets.Add(CreateFacePreset(name, folder, character, voice.TachieFaceParameter, voice.TachieFaceEffects));
                    break;
                default:
                    return;
            }

            Settings.Save();
            if (selectedCharacter?.Name != character.Name)
                SelectedCharacter = Characters.FirstOrDefault(x => x.Name == character.Name) ?? selectedCharacter;
            RebuildEntries();
        }

        /// <summary>名前とフォルダを入れてもらう。フォルダ欄には同じ種類の既存のフォルダを候補に出す</summary>
        private static NameInputResult? ShowNameInput(string title, bool isTachie, string initialName, string initialFolder)
        {
            var entries = isTachie
                ? Settings.TachiePresets.Select(x => (x.Name, x.Folder))
                : Settings.FacePresets.Select(x => (x.Name, x.Folder));
            var list = entries.ToList();
            var folders = list.Select(x => x.Folder).Where(x => x.Length > 0).Distinct().Order(StringComparer.CurrentCulture).ToList();
            return NameInputViewModel.Show(
                title,
                Texts.NameLabel,
                initialName.Length == 0 ? list.DistinctBy(x => x.Name) : [],
                folders,
                initialName,
                initialFolder,
                categoryPlaceHolder: Texts.Folder);
        }

        private static FacePreset CreateFacePreset(string name, string folder, Character character, ITachieFaceParameter parameter, ImmutableList<IVideoEffect> effects) => new()
        {
            Name = name,
            Folder = folder,
            CharacterName = character.Name,
            FaceParameter = YmmJson.GetClone(parameter),
            FaceEffects = CloneEffects(effects),
        };

        private static ImmutableList<IVideoEffect> CloneEffects(IEnumerable<IVideoEffect> effects) =>
            [.. effects.Select(effect => YmmJson.GetClone(effect)).OfType<IVideoEffect>()];

        private void Delete(IReadOnlyList<IPreviewItem> entries)
        {
            var targets = entries.Where(IsDeletable).ToList();
            if (targets.Count == 0)
                return;

            var message = targets.Count == 1 ? string.Format(Texts.ConfirmDelete, GetName(targets[0])) : string.Format(Texts.ConfirmDeleteCount, targets.Count);
            if (targets.Any(target => target is FacePreset { IsDefault: true }))
                message += Environment.NewLine + Texts.HideBuiltInNote;
            if (!PresetLibrary.Confirm(message))
                return;

            foreach (var target in targets)
            {
                switch (target)
                {
                    case FacePreset { IsDefault: true } face:
                        EntryKeys.Hide(EntryKeys.GetDefaultFace(face.CharacterName));
                        break;
                    case FacePreset face:
                        Settings.FacePresets.Remove(face);
                        break;
                    case TachieItemPreset tachie:
                        Settings.TachiePresets.Remove(tachie);
                        break;
                }
            }

            Settings.Save();
            RebuildEntries();
        }

        private void Rename(IPreviewItem entry)
        {
            var (isTachie, currentFolder) = entry switch
            {
                FacePreset face => (false, face.Folder),
                TachieItemPreset tachie => (true, tachie.Folder),
                _ => (false, string.Empty),
            };
            if (ShowNameInput(Texts.Rename, isTachie, GetName(entry), currentFolder) is not { Name: var name, Category: var folder })
                return;

            switch (entry)
            {
                case FacePreset face:
                    face.Name = name;
                    face.Folder = folder;
                    break;
                case TachieItemPreset tachie:
                    tachie.Name = name;
                    tachie.Folder = folder;
                    break;
            }

            Settings.Save();
            if (TachieFolder.Normalize(folder) != currentFolder)
            {
                // グループ分けは項目を入れ直さないと反映されない
                RebuildEntries();
                SelectedEntry = entry;
            }
        }

        private static string GetName(IPreviewItem entry) => entry switch
        {
            FacePreset face => face.Name,
            TachieItemPreset tachie => tachie.Name,
            _ => string.Empty,
        };

        private void Apply(IPreviewItem? entry)
        {
            if (getTimeline() is not { } timeline)
                return;

            if (ApplyTo(entry, timeline, getSelectedItems(), null))
                recordUndo();
        }

        public static bool CanDrop(IPreviewItem entry, IItem? target) => (entry, target) switch
        {
            (_, null) => true,
            (FacePreset face, TachieFaceItem item) => item.Character?.Name == face.CharacterName,
            (FacePreset face, VoiceItem item) => item.Character?.Name == face.CharacterName,
            (FacePreset face, TachieItem item) => item.Character?.Name == face.CharacterName,
            (TachieItemPreset tachie, TachieItem item) => item.Character?.Name == tachie.CharacterName,
            _ => false,
        };

        public static bool Drop(IPreviewItem entry, Timeline timeline, IItem? target, int frame, int layer) =>
            ApplyTo(entry, timeline, target is null ? [] : [target], (frame, layer));

        private static bool ApplyTo(IPreviewItem? entry, Timeline timeline, IReadOnlyList<IItem> items, (int Frame, int Layer)? placement) => entry switch
        {
            FacePreset face => ApplyFace(timeline, face, items, placement),
            TachieItemPreset tachie => ApplyTachie(timeline, tachie, items, placement),
            _ => false,
        };

        private static bool ApplyFace(Timeline timeline, FacePreset preset, IReadOnlyList<IItem> items, (int Frame, int Layer)? placement)
        {
            if (ApplyFaceToItems(timeline, preset, items))
                return true;

            if (preset.FaceParameter is not { } parameter || CharacterProvider.Find(preset.CharacterName, timeline) is not { } character)
                return false;

            var newFace = new TachieFaceItem(character)
            {
                TachieFaceParameter = YmmJson.GetClone(parameter)!,
                TachieFaceEffects = CloneEffects(preset.FaceEffects),
            };
            return AddItem(timeline, newFace, placement);
        }

        private bool ApplyFaceToSelection(Timeline timeline, FacePreset preset) => ApplyFaceToItems(timeline, preset, getSelectedItems());

        private static bool ApplyFaceToItems(Timeline timeline, FacePreset preset, IReadOnlyList<IItem> items)
        {
            if (preset.FaceParameter is not { } parameter || CharacterProvider.Find(preset.CharacterName, timeline) is not { } character)
                return false;

            var applied = false;
            foreach (var item in items)
            {
                switch (item)
                {
                    case TachieFaceItem face when face.Character?.Name == character.Name:
                        face.TachieFaceParameter = YmmJson.GetClone(parameter)!;
                        face.TachieFaceEffects = CloneEffects(preset.FaceEffects);
                        applied = true;
                        break;
                    case VoiceItem voice when voice.Character?.Name == character.Name:
                        voice.TachieFaceParameter = YmmJson.GetClone(parameter)!;
                        voice.TachieFaceEffects = CloneEffects(preset.FaceEffects);
                        applied = true;
                        break;
                    case TachieItem tachie when tachie.Character?.Name == character.Name:
                        applied |= ApplyFaceToTachie(timeline, tachie, character, parameter, preset.FaceEffects);
                        break;
                }
            }

            return applied;
        }

        private static bool ApplyFaceToTachie(Timeline timeline, TachieItem tachie, Character character, ITachieFaceParameter parameter, IEnumerable<IVideoEffect> effects)
        {
            var frame = tachie.Frame <= timeline.CurrentFrame && timeline.CurrentFrame < tachie.Frame + tachie.Length ? timeline.CurrentFrame : tachie.Frame;
            var active = timeline.Items
                .Where(item => item.Frame <= frame && frame < item.Frame + item.Length)
                .Where(item => item is TachieFaceItem face && face.Character?.Name == character.Name || item is VoiceItem voice && voice.Character?.Name == character.Name)
                .OrderByDescending(item => item.Layer)
                .FirstOrDefault();

            switch (active)
            {
                case TachieFaceItem face:
                    face.TachieFaceParameter = YmmJson.GetClone(parameter)!;
                    face.TachieFaceEffects = CloneEffects(effects);
                    return true;
                case VoiceItem voice:
                    voice.TachieFaceParameter = YmmJson.GetClone(parameter)!;
                    voice.TachieFaceEffects = CloneEffects(effects);
                    return true;
            }

            var newFace = new TachieFaceItem(character)
            {
                Length = tachie.Length,
                TachieFaceParameter = YmmJson.GetClone(parameter)!,
                TachieFaceEffects = CloneEffects(effects),
            };
            return timeline.TryAddItems([newFace], tachie.Frame, tachie.Layer + 1, false);
        }

        private static bool ApplyTachie(Timeline timeline, TachieItemPreset preset, IReadOnlyList<IItem> items, (int Frame, int Layer)? placement)
        {
            if (CharacterProvider.Find(preset.CharacterName, timeline) is not { } character)
                return false;

            var applied = false;
            foreach (var target in items.OfType<TachieItem>().Where(item => item.Character?.Name == character.Name))
            {
                var source = preset.Item;
                target.TachieItemParameter = YmmJson.GetClone(source.TachieItemParameter)!;
                target.X.CopyFrom(source.X);
                target.Y.CopyFrom(source.Y);
                target.Z.CopyFrom(source.Z);
                target.Opacity.CopyFrom(source.Opacity);
                target.Zoom.CopyFrom(source.Zoom);
                target.Rotation.CopyFrom(source.Rotation);
                target.VideoEffects = CloneEffects(source.VideoEffects);
                applied = true;
            }

            if (applied)
                return true;

            var clone = (TachieItem)preset.Item.GetClone();
            clone.Character = character;
            return AddItem(timeline, clone, placement);
        }

        private static bool AddItem(Timeline timeline, IItem item, (int Frame, int Layer)? placement)
        {
            if (placement is { } position)
                return timeline.TryAddItems([item], position.Frame, position.Layer);

            var frame = timeline.CurrentFrame;
            var layer = timeline.Items.Where(x => x.Frame <= frame && frame < x.Frame + x.Length).Select(x => x.Layer + 1).DefaultIfEmpty(0).Max();
            return timeline.TryAddItems([item], frame, layer);
        }
    }
}
