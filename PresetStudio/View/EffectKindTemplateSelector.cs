using System.Windows;
using System.Windows.Controls;
using PresetStudio.Model;

namespace PresetStudio.View
{
    public sealed class EffectKindTemplateSelector : DataTemplateSelector
    {
        public DataTemplate? VideoTemplate { get; set; }

        public DataTemplate? AudioTemplate { get; set; }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is AudioEffectPreset ? AudioTemplate : VideoTemplate;
    }
}
