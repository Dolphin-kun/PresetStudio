using System.Windows.Media.Imaging;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Settings;

namespace PresetStudio.Model
{
    internal sealed class TemplatePreset(ItemTemplate template) : Bindable, IPreviewItem
    {
        public ItemTemplate Template { get; } = template;

        /// <summary>一覧に出す名前。YMM4 のテンプレートは「フォルダ/名前」で分けられるので、最後の部分だけにする</summary>
        public string Name => string.IsNullOrWhiteSpace(Template.Name) ? Texts.Unnamed : GetFolderAndName(Template.Name).Name;

        /// <summary>入っているフォルダ（「親/子」）。いちばん上なら空</summary>
        public string Folder => GetFolderAndName(Template.Name ?? string.Empty).Folder;

        public static (string Folder, string Name) GetFolderAndName(string fullName)
        {
            var parts = fullName.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => (string.Empty, fullName),
                1 => (string.Empty, parts[0]),
                _ => (string.Join("/", parts[..^1]), parts[^1]),
            };
        }

        public string Key => $"{Template.Group}/{Template.Name}";

        private bool isFullCanvas;
        public bool IsFullCanvas { get => isFullCanvas; set => Set(ref isFullCanvas, value); }

        private int fieldCount;
        public int FieldCount { get => fieldCount; set => Set(ref fieldCount, value, nameof(FieldCount), nameof(HasFields)); }

        public bool HasFields => fieldCount > 0;

        private BitmapSource? previewImage;
        public BitmapSource? PreviewImage { get => previewImage; set => Set(ref previewImage, value); }
    }
}
