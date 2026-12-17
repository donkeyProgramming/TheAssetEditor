using System.ComponentModel;
using System.Reflection;

namespace Editors.KitbasherEditor.Events
{
    /// <summary>A mesh or material panel changed the model directly, not through a command, so the tab has unsaved
    /// changes.</summary>
    public record KitbashPanelEditedEvent;

    /// <summary>Calls back on each change to a panel's values. The material panels write each value into the
    /// material as it changes, through editors nested two levels deep (a vector holds one editor per axis), so the
    /// panel and everything it holds that reports changes is watched.</summary>
    public static class KitbashPanelEditWatcher
    {
        public static void Watch(INotifyPropertyChanged? panel, Action onEdited)
        {
            if (panel != null)
                Watch(panel, onEdited, new HashSet<object>(ReferenceEqualityComparer.Instance));
        }

        static void Watch(INotifyPropertyChanged panel, Action onEdited, HashSet<object> watched)
        {
            if (watched.Add(panel) == false)
                return;

            panel.PropertyChanged += (_, e) =>
            {
                if (IsDisplayOnly(e.PropertyName) == false)
                    onEdited();
            };

            foreach (var property in panel.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length != 0 || typeof(INotifyPropertyChanged).IsAssignableFrom(property.PropertyType) == false)
                    continue;
                if (property.GetValue(panel) is INotifyPropertyChanged child)
                    Watch(child, onEdited, watched);
            }
        }

        // Which parts of a panel are shown, and its validation state, aren't part of the model
        static bool IsDisplayOnly(string? propertyName) =>
            propertyName == null || propertyName.StartsWith("Show", StringComparison.Ordinal) || propertyName == "HasErrors";
    }
}
