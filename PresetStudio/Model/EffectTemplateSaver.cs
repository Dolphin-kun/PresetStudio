using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows;
using PresetStudio.Settings;
using PresetStudio.View;
using PresetStudio.ViewModel;
using YukkuriMovieMaker.Project.Items;
using YukkuriMovieMaker.Settings;

namespace PresetStudio.Model
{
    /// <summary>
    /// アイテムのエフェクトから、保存するものを選んでもらってエフェクトテンプレートにする（エフェクトタブとアイテム欄で共通）
    /// </summary>
    internal static class EffectTemplateSaver
    {
        /// <summary>映像エフェクトを保存する。保存したテンプレートの名前を返し、やめたら null</summary>
        /// <param name="beforeReplace">同じ名前のテンプレートを上書きする前に呼ぶ（プレビューのアニメーションを止めるなど）</param>
        public static string? Save(IVideoItem item, Window? owner = null, Action? beforeReplace = null)
        {
            var effects = VoiceJimaku.GetEffects(item);
            return Save(effects, EffectEditorSelection.GetSelected(effects), PresetStudioSettings.Default.EffectTemplates, Texts.AddEffectTemplate, effect => effect.Label, owner, beforeReplace);
        }

        /// <summary>音声エフェクトを保存する。保存したテンプレートの名前を返し、やめたら null</summary>
        public static string? Save(IAudioItem item, Window? owner = null, Action? beforeReplace = null)
        {
            var effects = item.AudioEffects;
            return Save(effects, EffectEditorSelection.GetSelected(effects), PresetStudioSettings.Default.AudioEffectTemplates, Texts.AddAudioEffectTemplate, effect => effect.Label, owner, beforeReplace);
        }

        private static string? Save<T>(
            ImmutableList<T> effects,
            IReadOnlyList<T> selected,
            ObservableCollection<EffectTemplate<T>> templates,
            string title,
            Func<T, string> getLabel,
            Window? owner,
            Action? beforeReplace)
            where T : class
        {
            if (effects.Count == 0)
                return null;

            // アイテム編集のエフェクト一覧で選んでいるものだけを最初にチェックする。読めなければすべて
            var choices = effects.Select(effect => (getLabel(effect), selected.Count == 0 || selected.Contains(effect))).ToList();
            var names = templates.Select(template => (template.Name ?? string.Empty, string.Empty));
            if (NameInputViewModel.Show(title, Texts.TemplateName, names, owner: owner, choices: choices, choicesHeader: Texts.EffectsToSave) is not { Name: var name, CheckedIndices: var indices })
                return null;

            if (templates.FirstOrDefault(template => template.Name == name) is { } existing)
            {
                if (!PresetLibrary.Confirm(string.Format(Texts.ConfirmOverwrite, name), owner))
                    return null;

                beforeReplace?.Invoke();
                templates.Remove(existing);
            }

            templates.Add(new EffectTemplate<T>(name, [.. indices.Select(index => effects[index])]));
            PresetStudioSettings.Default.Save();
            return name;
        }
    }
}
