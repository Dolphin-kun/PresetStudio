using System.IO;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using PresetStudio.Settings;
using YukkuriMovieMaker.Project.Items;
using YmmJson = YukkuriMovieMaker.Json.Json;

namespace PresetStudio.Model
{
    /// <summary>
    /// ほかのテキストプリセット系プラグインが書き出した JSON を、テキストプリセットとして取り込む。
    /// 1 つのプリセットに複数のパターン（Patterns）があるものは、同じカテゴリにまとめて切り替えられるようにする。
    /// </summary>
    internal static class PresetImporter
    {
        internal sealed class Result
        {
            public int Added { get; set; }

            public int Skipped { get; set; }

            public int MissingEffects { get; set; }

            public List<string> FailedFiles { get; } = [];
        }

        private static readonly char[] TagSeparators = [',', '、', '，'];

        public static bool CanImport(string path) => string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);

        public static Result Import(IEnumerable<string> paths, string folder)
        {
            var result = new Result();
            foreach (var path in paths.Where(CanImport))
            {
                IEnumerable<JObject> entries;
                try
                {
                    entries = JToken.Parse(File.ReadAllText(path)) switch
                    {
                        JArray array => [.. array.OfType<JObject>()],
                        JObject { } obj when obj["Presets"] is JArray presets => [.. presets.OfType<JObject>()],
                        JObject obj => [obj],
                        _ => [],
                    };
                }
                catch (Exception)
                {
                    result.FailedFiles.Add(Path.GetFileName(path));
                    continue;
                }

                var before = result.Added;
                foreach (var entry in entries)
                {
                    if (CreatePreset(entry, folder, Path.GetFileNameWithoutExtension(path), result) is { } preset)
                    {
                        PresetStudioSettings.Default.Presets.Add(preset);
                        result.Added++;
                    }
                    else
                    {
                        result.Skipped++;
                    }
                }

                if (result.Added == before && !entries.Any())
                    result.FailedFiles.Add(Path.GetFileName(path));
            }

            return result;
        }

        private static TextStylePreset? CreatePreset(JObject entry, string folder, string fallbackName, Result result)
        {
            // アイテムテンプレートは中身の形がテキストプリセットと違うので取り込まない
            if (GetBool(entry, "IsItemTemplate") == true)
                return null;

            var patterns = entry["Patterns"] is JArray array ? array.OfType<JObject>().ToList() : [entry];
            var nodes = new List<(TextStylePreset Preset, int Slot)>();
            var name = GetString(entry, "Name") is { Length: > 0 } entryName ? entryName : fallbackName;
            var previewText = GetString(entry, "PreviewText") is { Length: > 0 } text ? text : null;
            for (var i = 0; i < patterns.Count; i++)
            {
                if (CreateItem(patterns[i], result) is not { } item)
                    continue;

                var slot = patterns[i]["Slot"]?.Type == JTokenType.Integer ? patterns[i]["Slot"]!.Value<int>() : i + 1;
                nodes.Add((new TextStylePreset
                {
                    Name = GetString(patterns[i], "Name") is { Length: > 0 } patternName ? patternName : name,
                    Item = item,
                    DotColor = ParseColor(GetString(patterns[i], "SampleColor")),
                    PreviewText = previewText,
                }, slot));
            }

            if (nodes.Count == 0)
                return null;

            var head = nodes[0].Preset;
            head.Folder = folder;
            head.Tags = [.. GetTags(entry["Tags"]).Concat(GetTags(entry["Category"])).Distinct()];
            head.IsFavorite = GetBool(entry, "IsFavorite") == true;

            if (nodes.Count == 1)
            {
                head.Name = GetUniqueName(name, PresetStudioSettings.Default.Presets.Where(preset => PresetLibrary.GetCategory(preset).Length == 0).Select(preset => preset.Name));
                return head;
            }

            // パターンが複数あるときは、プリセット名をカテゴリにしてまとめる
            head.Category = GetUniqueName(name, PresetLibrary.GetCategories());
            var names = new HashSet<string>();
            foreach (var (node, slot) in nodes)
            {
                if (node.Name == name || !names.Add(node.Name))
                {
                    node.Name = GetUniqueName($"{name} {slot}", names);
                    names.Add(node.Name);
                }
            }

            foreach (var (node, _) in nodes.Skip(1))
                head.Variants.Add(node);

            var active = entry["ActivePatternSlot"]?.Type == JTokenType.Integer ? entry["ActivePatternSlot"]!.Value<int>() : 0;
            if (nodes.FirstOrDefault(node => node.Slot == active).Preset is { } current)
                head.ShowVariant(current);

            return head;
        }

        // (有効にするフラグ, TextItem のプロパティ, 取り込み元で使われている名前)
        private static readonly (string Flag, string Target, string[] Sources)[] Mappings =
        [
            ("FontName", "Font", ["FontName", "Font"]),
            ("FontSize", "FontSize", ["FontSize"]),
            ("FontColor", "FontColor", ["FontColor"]),
            ("Style", "Style", ["Style"]),
            ("Style", "StyleColor", ["StyleColor"]),
            ("FontStyles", "Bold", ["Bold"]),
            ("FontStyles", "Italic", ["Italic"]),
            ("FontStyles", "Underline", ["Underline"]),
            ("FontStyles", "Strikethrough", ["Strikethrough"]),
            ("IsDevidedPerCharacter", "IsDevidedPerCharacter", ["IsDevidedPerCharacter"]),
            ("Spacing", "LineHeight2", ["LineHeight2", "LineHeight"]),
            ("Spacing", "LetterSpacing2", ["LetterSpacing2", "LetterSpacing"]),
            ("BasePoint", "BasePoint", ["BasePoint"]),
            ("Position", "X", ["X"]),
            ("Position", "Y", ["Y"]),
            ("Position", "Z", ["Z"]),
            ("Zoom", "Zoom", ["Zoom"]),
            ("Rotation", "Rotation", ["Rotation"]),
            ("Opacity", "Opacity", ["Opacity"]),
            ("Blend", "Blend", ["Blend"]),
            ("Fade", "FadeIn", ["FadeIn"]),
            ("Fade", "FadeOut", ["FadeOut"]),
            ("VideoEffects", "VideoEffects", ["VideoEffects", "Effects"]),
        ];

        private static readonly HashSet<string> IgnoredGroups = [with(StringComparer.OrdinalIgnoreCase), "ItemFlags", "Apply"];

        private static TextItem? CreateItem(JObject pattern, Result result)
        {
            var values = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);
            Collect(pattern, values);

            var flags = pattern["ItemFlags"] as JObject;
            bool IsEnabled(string flag) => flags?[flag] is not { Type: JTokenType.Boolean } value || value.Value<bool>();

            var target = JObject.Parse(YmmJson.GetJsonText(new TextItem()));
            var found = false;
            var effectCount = 0;
            foreach (var (flag, targetName, sources) in Mappings)
            {
                if (!IsEnabled(flag) || target[targetName] is not { } current)
                    continue;

                foreach (var source in sources)
                {
                    if (!values.TryGetValue(source, out var value))
                        continue;

                    if (current is JObject animation && value is JValue number && animation["Values"] is JArray { Count: > 0 } keys && keys[0] is JObject key)
                    {
                        // 数値だけで書かれていたら、YMM4 のアニメーションの形に入れる
                        key["Value"] = number;
                    }
                    else if (current.Type == JTokenType.Array && value is not JArray)
                    {
                        continue;
                    }
                    else
                    {
                        target[targetName] = value.DeepClone();
                    }

                    if (targetName == "VideoEffects" && value is JArray effects)
                        effectCount = effects.Count;
                    found = true;
                    break;
                }
            }

            if (!found)
                return null;

            var item = Load(target);
            if (item is null && target["VideoEffects"] is JArray { Count: > 0 })
            {
                // エフェクトを読み込めない（対応するプラグインが入っていない）ときは、エフェクトを外して取り込む
                target["VideoEffects"] = new JArray();
                item = Load(target);
                if (item is not null)
                    result.MissingEffects++;
                return item;
            }

            if (item is not null && item.VideoEffects.Contains(null!))
                item.VideoEffects = item.VideoEffects.RemoveAll(effect => effect is null);

            if (item is not null && item.VideoEffects.Count < effectCount)
                result.MissingEffects++;

            return item;
        }

        private static TextItem? Load(JObject json)
        {
            try
            {
                return YmmJson.LoadFromText<TextItem>(json.ToString());
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>入れ子のまとまり（Font や Position など）をたどって、名前と値を集める。アニメーションの値は丸ごと 1 つの値として扱う</summary>
        private static void Collect(JObject obj, Dictionary<string, JToken> values)
        {
            foreach (var property in obj.Properties())
            {
                if (IgnoredGroups.Contains(property.Name))
                    continue;

                if (property.Value is JObject child && child["Values"] is null)
                {
                    Collect(child, values);
                    continue;
                }

                values.TryAdd(property.Name, property.Value);
            }
        }

        private static string GetUniqueName(string name, IEnumerable<string> existing)
        {
            var names = existing.ToHashSet();
            var unique = name;
            for (var i = 2; names.Contains(unique); i++)
                unique = $"{name} ({i})";
            return unique;
        }

        private static IEnumerable<string> GetTags(JToken? token) => token switch
        {
            JArray array => array.Select(tag => tag.ToString().Trim()).Where(tag => tag.Length > 0),
            JValue { Type: JTokenType.String } value => value.Value<string>()!.Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            _ => [],
        };

        private static string? GetString(JObject obj, string name) => obj[name] is JValue { Type: JTokenType.String } value ? value.Value<string>() : null;

        private static bool? GetBool(JObject obj, string name) => obj[name] is JValue { Type: JTokenType.Boolean } value ? value.Value<bool>() : null;

        private static Color? ParseColor(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            try
            {
                return ColorConverter.ConvertFromString(text) as Color?;
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
