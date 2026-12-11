using System.Windows;
using System.Windows.Controls;
using PresetStudio.Model;

namespace PresetStudio.View
{
    /// <summary>映像エフェクトはプレビュー画像、音声エフェクトは波形で表示する</summary>
    public sealed class EffectKindTemplateSelector : DataTemplateSelector
    {
        public DataTemplate? VideoTemplate { get; set; }

        public DataTemplate? AudioTemplate { get; set; }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is AudioEffectPreset ? AudioTemplate : VideoTemplate;
    }
}
