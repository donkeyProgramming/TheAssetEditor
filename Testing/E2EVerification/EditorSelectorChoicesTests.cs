using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.EditorSelector;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // When more than one editor can open a file, the "which editor?" dialog lists them by name, best match first, then
    // a choice that opens none. It used to list the raw ids: Vfx_Editor, XML_Editor and None.
    public class EditorSelectorChoicesTests
    {
        [TestCase("en", "VFX Editor", "Text Editor", "None")]
        [TestCase("cn", "VFX 编辑器", "文本编辑器", "无")]
        public void A_vfx_xml_offers_the_vfx_and_text_editors_by_name_then_none(string language, string vfx, string text, string none)
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);

            var choices = EditorSelectorUiProvider.GetChoices(CandidatesFor(runner, @"vfx\fx.xml"), localization);

            Assert.That(choices.Select(x => x.Name), Is.EqualTo(new[] { vfx, text, none }));
            Assert.That(choices.Select(x => x.Editor?.Id), Is.EqualTo(new EditorId?[] { Editors.VfxEditor.VfxEditorPlugin.VfxEditor, Editors.Shared.Core.SharedEditorsPlugin.TextEditor, null }));
        }

        [Test]
        public void An_audio_project_offers_the_audio_and_text_editors()
        {
            using var runner = new AppTestRunner();

            var candidates = CandidatesFor(runner, @"audio\audio_projects\mine.aproj");

            Assert.That(candidates.Select(x => x.Id), Is.EqualTo(new[] { Editors.Audio.AudioEditorPlugin.AudioEditor, Editors.Shared.Core.SharedEditorsPlugin.TextEditor }));
        }

        // The editors the database asks the dialog to choose between
        static IReadOnlyList<EditorInfo> CandidatesFor(AssetEditorTestRunner runner, string path)
        {
            IReadOnlyList<EditorInfo> offered = [];
            var selector = new Mock<IEditorSelectorUiProvider>();
            selector.Setup(x => x.CreateAndShow(It.IsAny<IReadOnlyList<EditorInfo>>()))
                .Callback<IReadOnlyList<EditorInfo>>(x => offered = x)
                .Returns((EditorInfo?)null);

            IEditorDatabase database = new EditorDatabase(new Mock<IScopeRepository>().Object, selector.Object);
            foreach (var editor in runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos())
                database.Register(editor);

            Assert.That(database.Create(path), Is.Null, "choosing none opens nothing");
            return offered;
        }
    }
}
