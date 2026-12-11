using System.Collections.Immutable;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Project.Items;

namespace PresetStudio.Model
{
    internal sealed class FacePreset : Bindable, IPreviewItem
    {
        private string name = string.Empty;
        public string Name { get => name; set => Set(ref name, value ?? string.Empty); }

        public string CharacterName { get; set; } = string.Empty;

        public ITachieFaceParameter? FaceParameter { get; set; }

        public ImmutableList<IVideoEffect> FaceEffects { get; set; } = [];

        private string folder = string.Empty;
        /// <summary>一覧で分けて表示するフォルダ。空ならフォルダなし</summary>
        public string Folder { get => folder; set => Set(ref folder, TachieFolder.Normalize(value), nameof(Folder), nameof(GroupLabel)); }

        [JsonIgnore]
        public bool IsDefault { get; init; }

        [JsonIgnore]
        public string GroupLabel => TachieFolder.GetGroupLabel(Texts.FaceGroup, Folder);

        private BitmapSource? previewImage;
        [JsonIgnore]
        public BitmapSource? PreviewImage { get => previewImage; set => Set(ref previewImage, value); }
    }

    internal sealed class TachieItemPreset : Bindable, IPreviewItem
    {
        private string name = string.Empty;
        public string Name { get => name; set => Set(ref name, value ?? string.Empty); }

        public string CharacterName { get; set; } = string.Empty;

        public TachieItem Item { get; set; } = new();

        private string folder = string.Empty;
        /// <summary>一覧で分けて表示するフォルダ。空ならフォルダなし</summary>
        public string Folder { get => folder; set => Set(ref folder, TachieFolder.Normalize(value), nameof(Folder), nameof(GroupLabel)); }

        [JsonIgnore]
        public string GroupLabel => TachieFolder.GetGroupLabel(Texts.TachieItemGroup, Folder);

        private BitmapSource? previewImage;
        [JsonIgnore]
        public BitmapSource? PreviewImage { get => previewImage; set => Set(ref previewImage, value); }
    }

    internal static class TachieFolder
    {
        public static string Normalize(string? folder) =>
            string.Join("/", (folder ?? string.Empty).Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        public static string GetGroupLabel(string kind, string folder) =>
            folder.Length == 0 ? kind : $"{kind} / {folder.Replace("/", " / ")}";
    }
}
