using System.Collections.Immutable;
using System.Reflection;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Project.Items;

namespace PresetStudio.Model
{
    /// <summary>
    /// ボイスアイテムの字幕を書き換えるときの下準備。
    /// 「字幕の設定」がキャラクターの設定を使うままだと、エフェクトなどの変更がキャラクターの設定に入ってしまうので、
    /// キャラクターの今の設定をアイテムに写してから「カスタム」に切り替え、アイテムだけを変えるようにする
    /// </summary>
    internal static class VoiceJimaku
    {
        // YMM4 が「キャラクターの設定に戻す」ときに使う処理。公開されていないので名前で探す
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

        // 字幕を出さない設定のときは切り替えない（切り替えると字幕が表示されてしまう）。その場合もアイテム自身の設定だけを書き換える
        private static bool UsesCharacterSettings(VoiceItem voice) => voice.JimakuVisibility switch
        {
            JimakuVisibility.Visible => true,
            JimakuVisibility.UseCharacterSetting => voice.Character?.IsJimakuVisible == true,
            _ => false,
        };

        /// <summary>映像エフェクトを付ける。ボイスアイテムは字幕のエフェクトに付け、キャラクターの設定には触れない</summary>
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
