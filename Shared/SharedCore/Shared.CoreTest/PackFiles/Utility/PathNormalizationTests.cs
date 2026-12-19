using Shared.Core.PackFiles.Utility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class PathNormalizationTests
    {
        [Test]
        public void NormalizeFileName_ReplacesSeparators_TrimsAndLowerCases()
        {
            var result = PathNormalization.NormalizeFileName("  Folder/Sub/File.TXT  ");

            Assert.That(result, Is.EqualTo("folder\\sub\\file.txt"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void NormalizeDirectoryPath_EmptyInput_ReturnsEmptyString(string? input)
        {
            var result = PathNormalization.NormalizeDirectoryPath(input);

            Assert.That(result, Is.EqualTo(string.Empty));
        }

        [Test]
        public void NormalizeDirectoryPath_ReplacesSeparatorsAndTrimsOuterSlashes()
        {
            var result = PathNormalization.NormalizeDirectoryPath("  \\Folder/Sub Dir\\Child\\  ");

            Assert.That(result, Is.EqualTo("Folder\\Sub Dir\\Child"));
        }

        [Test]
        public void NormalizeDirectoryPath_PreservesInnerPathCasing()
        {
            var result = PathNormalization.NormalizeDirectoryPath("Mixed/Case/Folder");

            Assert.That(result, Is.EqualTo("Mixed\\Case\\Folder"));
        }

        [TestCase(@"c:\mods\mine", @"data\file.txt", true)]
        [TestCase(@"c:\mods\mine\", "file..txt", true)]
        [TestCase(@"c:\", "file.txt", true)]
        [TestCase(@"c:\mods\mine", @"..\file.txt", false)]
        [TestCase(@"c:\mods\mine", "data/../../file.txt", false)]
        [TestCase(@"c:\mods\mine", @"..\mine2\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"d:\file.txt", false)]
        public void IsInsideFolder_IsFalseForPathsThatLeadOutOfIt(string folder, string relativePath, bool expected)
        {
            Assert.That(PathNormalization.IsInsideFolder(folder, relativePath), Is.EqualTo(expected));
        }

        [TestCase(@"c:\mods\mine", @"data\file.txt", true)]
        [TestCase(@"c:\mods\mine\", "file..txt", true)]
        [TestCase(@"c:\", "file.txt", true)]
        [TestCase(@"c:\mods\mine", @"db\my table", true)]
        [TestCase(@"\\server\mods\mine", @"data\file.txt", true)]
        [TestCase(@"c:\mods\mine", @"..\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"d:\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"data\..\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"data\.\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"data\\file.txt", false)]
        [TestCase(@"c:\mods\mine", @"data.\file.txt", false)]
        [TestCase(@"c:\mods\mine", "file.txt.", false)]
        [TestCase(@"c:\mods\mine", "file:hidden.txt", false)]
        [TestCase(@"c:\mods\mine", "what?.txt", false)]
        [TestCase(@"c:\mods\mine", "nul", false)]
        public void IsStoredAsWritten_IsFalseWhenWindowsWouldUseAnotherPath(string folder, string relativePath, bool expected)
        {
            Assert.That(PathNormalization.IsStoredAsWritten(folder, relativePath), Is.EqualTo(expected));
        }
    }
}