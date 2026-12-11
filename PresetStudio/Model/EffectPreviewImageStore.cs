using System.Collections.ObjectModel;
using System.IO;
using PresetStudio.Settings;
using YukkuriMovieMaker.Commons;

namespace PresetStudio.Model
{
    internal sealed class PreviewImageRecord
    {
        public string Key { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;
    }

    /// <summary>
    /// エフェクトごとのプレビュー画像。選んだ画像は複製して保存するので、元のファイルを消しても残る。
    /// </summary>
    internal static class EffectPreviewImageStore
    {
        private static string Directory => Path.Combine(AppDirectories.TemporaryDirectory, "PresetStudio", "PreviewImages");

        private static ObservableCollection<PreviewImageRecord> Records => PresetStudioSettings.Default.EffectPreviewImages;

        public static string? GetPath(string key)
        {
            if (Records.FirstOrDefault(record => record.Key == key) is not { } record || GetFullPath(record) is not { } path)
                return null;

            return File.Exists(path) ? path : null;
        }

        public static bool Has(string key) => GetPath(key) is not null;

        public static void OpenFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Directory) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        public static void Set(string key, string sourcePath)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var fileName = Guid.NewGuid().ToString("N") + Path.GetExtension(sourcePath).ToLowerInvariant();
            File.Copy(sourcePath, Path.Combine(Directory, fileName));

            Remove(key);
            Records.Add(new PreviewImageRecord { Key = key, FileName = fileName });
        }

        public static void Remove(string key)
        {
            foreach (var record in Records.Where(record => record.Key == key).ToList())
            {
                Records.Remove(record);
                if (GetFullPath(record) is { } path)
                    TryDelete(path);
            }
        }

        public static void Rename(string oldKey, string newKey)
        {
            if (oldKey == newKey || !Records.Any(record => record.Key == oldKey))
                return;

            Remove(newKey);
            foreach (var record in Records.Where(record => record.Key == oldKey))
                record.Key = newKey;
        }

        private static string? GetFullPath(PreviewImageRecord record) =>
            Path.GetFileName(record.FileName) is { Length: > 0 } fileName ? Path.Combine(Directory, fileName) : null;

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
