using PresetStudio.Settings;

namespace PresetStudio.Model
{
    internal static class EntryKeys
    {
        public static string Get(EffectPreset effect) =>
            "video:" + GetTemplateKey(effect.Source, effect.Template.Name, effect.Template.Effects.FirstOrDefault());

        public static string GetDefaultFace(string characterName) => "face:" + characterName;

        public static bool IsHidden(string key) => PresetStudioSettings.Default.HiddenEntries.Contains(key);

        public static void Hide(string key)
        {
            var hidden = PresetStudioSettings.Default.HiddenEntries;
            if (!hidden.Contains(key))
                hidden.Add(key);
        }

        private static string GetTemplateKey(EffectSource source, string? name, object? firstEffect) => source switch
        {
            EffectSource.User => "user:" + name,
            EffectSource.Template => "template:" + name,
            _ => "default:" + (firstEffect?.GetType().FullName ?? name),
        };
    }
}
