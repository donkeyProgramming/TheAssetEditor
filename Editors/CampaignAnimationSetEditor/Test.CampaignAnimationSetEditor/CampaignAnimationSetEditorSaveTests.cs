using Editors.CampaignAnimationSetEditor.Services;
using Editors.CampaignAnimationSetEditor.ViewModels;
using Moq;
using Shared.ByteParsing;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;

namespace Test.CampaignAnimationSetEditor
{
    [Apartment(ApartmentState.STA)]
    public class CampaignAnimationSetEditorSaveTests
    {
        const string SetPath = @"animations\campaign\database\bin\cam_hu6_gor_axe.bin";

        readonly List<string> _saved = [];
        byte[] _bytes = [];
        CampaignAnimationSetEditorViewModel _editor = null!;

        [SetUp]
        public void Open()
        {
            _bytes = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "cam_hu6_gor_axe.bin"));
            _saved.Clear();

            // Every animation and META the set names is there, so saving has no problems to list
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.FindFile(It.IsAny<string>(), It.IsAny<IPackFileContainer?>())).Returns(PackFile.CreateFromBytes("found", []));
            packFileService.Setup(x => x.TryGetFullPath(It.IsAny<PackFile>())).Returns(SetPath);
            var fileSaveService = new Mock<IFileSaveService>();
            fileSaveService.Setup(x => x.Save(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<bool>()))
                .Returns((string path, byte[] bytes, bool _) =>
                {
                    _saved.Add(path);
                    return PackFile.CreateFromBytes(Path.GetFileName(path), bytes);
                });

            _editor = new CampaignAnimationSetEditorViewModel(packFileService.Object, fileSaveService.Object, Mock.Of<IStandardDialogs>(), null!, Mock.Of<IPackFileDialogs>(), null!);
            _editor.LoadFile(PackFile.CreateFromBytes("cam_hu6_gor_axe.bin", _bytes));
        }

        // The set with its first idle swapped for a clip made by Generate
        CampaignAnimationSetGeneratorService.GenerateResult Generated(string clip)
        {
            var bin = CampaignAnimationBinLoader.Load(new ByteChunk(_bytes));
            bin.Status.First(x => x.Idle?.Count > 0).Idle[0].Animation = clip;
            return new(bin, [new(clip, [1, 2, 3])]);
        }

        [Test]
        public void A_generated_clip_is_written_when_its_set_is_redone_after_a_save()
        {
            _editor.ShowGeneratedSet(Generated("campaign/cam_idle.anim"));
            _editor.Undo();
            Assert.That(_editor.Save(), Is.True);
            Assert.That(_saved, Is.EqualTo(new[] { SetPath }), "the undone set's clip is not written");

            _editor.Redo();
            Assert.That(_editor.Save(), Is.True);
            Assert.That(_saved, Is.EqualTo(new[] { SetPath, "campaign/cam_idle.anim", SetPath }));
        }

        [Test]
        public void A_generated_clip_is_written_when_a_second_generated_set_is_undone()
        {
            _editor.ShowGeneratedSet(Generated("campaign/cam_first.anim"));
            _editor.ShowGeneratedSet(Generated("campaign/cam_second.anim"));
            _editor.Undo();

            Assert.That(_editor.Save(), Is.True);

            Assert.That(_saved, Is.EqualTo(new[] { "campaign/cam_first.anim", SetPath }));
        }

        [Test]
        public void Saving_under_another_name_shows_it()
        {
            _editor.Bin!.Reference = "old_name";
            var shown = new List<string>();
            _editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(_editor.Bin))
                    shown.Add(_editor.Bin!.Reference);
            };

            Assert.That(_editor.Save(), Is.True);

            Assert.That(shown, Is.EqualTo(new[] { "cam_hu6_gor_axe" }));
        }

        [Test]
        public void A_file_that_is_not_a_set_throws_and_leaves_the_open_one()
        {
            var open = _editor.CurrentFile;
            var statuses = _editor.Statuses.ToList();

            Assert.Throws<InvalidDataException>(() => _editor.LoadFile(PackFile.CreateFromBytes("broken.bin", [1, 2, 3])));

            Assert.That(_editor.CurrentFile, Is.SameAs(open));
            Assert.That(_editor.DisplayName, Is.EqualTo("cam_hu6_gor_axe.bin"));
            Assert.That(_editor.Statuses, Is.EqualTo(statuses));
        }
    }
}
