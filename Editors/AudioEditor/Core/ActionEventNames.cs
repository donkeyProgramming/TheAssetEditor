using System;

namespace Editors.Audio.AudioEditor.Core
{
    public static class ActionEventNames
    {
        public static string RemovePrefix(string actionEventName)
        {
            if (actionEventName.StartsWith("Play_", StringComparison.Ordinal))
                return actionEventName.Substring("Play_".Length);
            if (actionEventName.StartsWith("Pause_", StringComparison.Ordinal))
                return actionEventName.Substring("Pause_".Length);
            if (actionEventName.StartsWith("Resume_", StringComparison.Ordinal))
                return actionEventName.Substring("Resume_".Length);
            if (actionEventName.StartsWith("Stop_", StringComparison.Ordinal))
                return actionEventName.Substring("Stop_".Length);
            return actionEventName;
        }

        public static bool IsPauseResumeStop(string actionEventName)
        {
            return actionEventName.StartsWith("Pause_", StringComparison.Ordinal)
                || actionEventName.StartsWith("Resume_", StringComparison.Ordinal)
                || actionEventName.StartsWith("Stop_", StringComparison.Ordinal);
        }
    }
}
