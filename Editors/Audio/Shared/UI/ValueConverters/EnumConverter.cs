using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Windows.Data;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.AudioProject.Models;

namespace Editors.Audio.Shared.UI.ValueConverters
{
    public class EnumConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return value;
            else if (value is Wh3Language language)
                return Wh3LanguageInformation.GetLanguageAsString(language);
            else if (value is Wh3DialogueEventType dialogueEventType)
                return Wh3DialogueEventInformation.GetDialogueEventTypeDisplayName(dialogueEventType);
            else if (value is Wh3DialogueEventUnitProfile dialogueEventProfile)
                return Wh3DialogueEventInformation.GetDialogueEventProfileDisplayName(dialogueEventProfile);
            else if (value is ContainerType containerType)
                return GetDisplayName(containerType);
            else if (value is RandomType randomType)
                return GetDisplayName(randomType);
            else if (value is PlayMode containerMode)
                return GetDisplayName(containerMode);
            else if (value is PlaylistEndBehaviour endBehaviour)
                return GetDisplayName(endBehaviour);
            else if (value is LoopingType loopingType)
                return GetDisplayName(loopingType);
            else if (value is TransitionType transitionType)
                return GetDisplayName(transitionType);
            else
                return null;
        }

        private static string GetDisplayName<TEnum>(TEnum value) where TEnum : struct, Enum
        {
            var field = typeof(TEnum).GetField(value.ToString());
            return field?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value;
        }
    }
}
