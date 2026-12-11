using System.Collections.Immutable;
using System.Reflection;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Project.Items;

namespace PresetStudio.Model
{
    internal static class VoiceJimaku
    {
        private static readonly MethodInfo? resetMethod =
            typeof(VoiceItem).GetMethod("ResetJimakuParameter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes);

        public static void UseOwnSettings(IItem item)
        {
            if (item is not VoiceItem voice || !UsesCharacterSettings(voice))
                return;

            var isLocked = voice.IsLocked;
            try
            {
                resetMethod?.Invoke(voice, null);
            }
            catch
            {
            }

            voice.IsLocked = isLocked;
            voice.JimakuVisibility = JimakuVisibility.Custom;
        }

        private static bool UsesCharacterSettings(VoiceItem voice) => voice.JimakuVisibility switch
        {
            JimakuVisibility.Visible => true,
            JimakuVisibility.UseCharacterSetting => voice.Character?.IsJimakuVisible == true,
            _ => false,
        };

        public static void AddEffects(IVideoItem item, IEnumerable<IVideoEffect> effects)
        {
            if (item is VoiceItem voice)
            {
                UseOwnSettings(voice);
                voice.JimakuVideoEffects = voice.JimakuVideoEffects.AddRange(effects);
                return;
            }

            item.VideoEffects = item.VideoEffects.AddRange(effects);
        }

        public static ImmutableList<IVideoEffect> GetEffects(IVideoItem item) => item is VoiceItem voice ? voice.JimakuVideoEffects : item.VideoEffects;

        public static void SetEffects(IVideoItem item, ImmutableList<IVideoEffect> effects)
        {
            if (item is VoiceItem voice)
            {
                UseOwnSettings(voice);
                voice.JimakuVideoEffects = effects;
                return;
            }

            item.VideoEffects = effects;
        }
    }
}
