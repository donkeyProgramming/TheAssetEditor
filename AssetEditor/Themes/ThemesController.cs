using System;
using System.Windows;
using Shared.Core.Settings;

namespace AssetEditor.Themes
{
    /// <summary>Swaps the theme's dictionaries, which App.xaml merges first, by their position</summary>
    public static class ThemesController
    {
        private static ResourceDictionary ThemeDictionary
        {
            get => Application.Current.Resources.MergedDictionaries[0];
            set => Application.Current.Resources.MergedDictionaries[0] = value;
        }

        private static ResourceDictionary ControlColours
        {
            get => Application.Current.Resources.MergedDictionaries[1];
            set => Application.Current.Resources.MergedDictionaries[1] = value;
        }

        private static void RefreshControls()
        {
            var merged = Application.Current.Resources.MergedDictionaries;
            var dictionary = merged[2];
            merged.RemoveAt(2);
            merged.Insert(2, dictionary);
        }

        public static void SetTheme(ThemeType theme)
        {
            var themeName = theme.ToString();
            if (string.IsNullOrEmpty(themeName))
                return;
            ThemeDictionary = new ResourceDictionary() { Source = new Uri($"Themes/ColourDictionaries/{themeName}.xaml", UriKind.Relative) };
            ControlColours = new ResourceDictionary() { Source = new Uri("Themes/ControlColours.xaml", UriKind.Relative) };
            RefreshControls();
        }

        public static string GetEnumAsString(ThemeType theme)
        {
            return theme switch
            {
                ThemeType.DarkTheme => "Dark",
                ThemeType.LightTheme => "Light",
                _ => "Dark"
            };
        }
    }
}
