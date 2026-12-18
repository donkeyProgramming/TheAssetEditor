using AssetEditor.ViewModels;

namespace E2EVerification
{
    internal class SettingsLanguageNameTests
    {
        [TestCase("en", "English (en)")]
        [TestCase("cn", "简体中文 (zh-Hans)")]
        [TestCase("fr", "Français (fr)")]
        [TestCase("de", "Deutsch (de)")]
        [TestCase("not-a-language-code", "not-a-language-code")]
        public void Languages_AreListedByTheirOwnNameAndTag(string code, string expected)
        {
            Assert.That(SettingsViewModel.LanguageName(code), Is.EqualTo(expected));
        }
    }
}
