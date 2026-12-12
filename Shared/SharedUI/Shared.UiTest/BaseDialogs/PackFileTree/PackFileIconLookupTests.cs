using System.IO;
using System.Windows.Media;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
using Shared.EmbeddedResources;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ValueConverters;
using Shared.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    public class PackFileIconLookupTests
    {
        static readonly Uri XmlIcon = new("file:///c:/icons/xml.png");
        static readonly Uri MetaIcon = new("file:///c:/icons/meta.png");
        static readonly Uri OtherMetaIcon = new("file:///c:/icons/other_meta.png");
        static readonly Uri BrokenIcon = new("file:///c:/icons/broken.png");

        readonly Dictionary<Uri, ImageSource> _images = new()
        {
            [XmlIcon] = new DrawingImage(),
            [MetaIcon] = new DrawingImage(),
            [OtherMetaIcon] = new DrawingImage(),
        };
        readonly List<Uri> _loads = [];

        [SetUp]
        public void Setup() => _loads.Clear();

        static FileIconRegistration Icon(string plugin, string extension, Uri icon) => new(plugin, extension, icon.ToString());

        PackFileIconLookup Create(params FileIconRegistration[] icons) => new(icons, uri =>
        {
            _loads.Add(uri);
            return _images.TryGetValue(uri, out var image) ? image : throw new IOException("missing");
        });

        [Test]
        public void The_longest_matching_extension_wins_and_case_is_ignored()
        {
            var lookup = Create(Icon("a", ".xml", XmlIcon), Icon("a", ".anm.meta.xml", MetaIcon));

            Assert.That(lookup.Find("Run.ANM.META.XML"), Is.SameAs(_images[MetaIcon]));
            Assert.That(lookup.Find("settings.xml"), Is.SameAs(_images[XmlIcon]));
            Assert.That(lookup.Find("model.rigid_model_v2"), Is.Null);
        }

        [Test]
        public void For_the_same_extension_the_first_plugin_wins()
        {
            var lookup = Create(Icon("first", ".anm.meta.xml", MetaIcon), Icon("second", ".anm.meta.xml", OtherMetaIcon));
            Assert.That(lookup.Find("run.anm.meta.xml"), Is.SameAs(_images[MetaIcon]));
        }

        [Test]
        public void Each_image_is_loaded_once_and_only_when_needed()
        {
            var lookup = Create(Icon("a", ".xml", XmlIcon), Icon("a", ".anm.meta.xml", MetaIcon));
            Assert.That(_loads, Is.Empty);

            lookup.Find("a.xml");
            lookup.Find("b.xml");

            Assert.That(_loads, Is.EqualTo(new[] { XmlIcon }));
        }

        [Test]
        public void An_icon_that_fails_to_load_gives_null_and_is_not_tried_again()
        {
            var lookup = Create(Icon("a", ".bad", BrokenIcon));

            Assert.That(lookup.Find("a.bad"), Is.Null);
            Assert.That(lookup.Find("b.bad"), Is.Null);
            Assert.That(_loads, Is.EqualTo(new[] { BrokenIcon }));
        }

        [Test]
        public void The_tree_shows_the_plugin_icon_for_a_file_and_the_plain_one_otherwise()
        {
            var lookup = Create(Icon("a", ".xml", XmlIcon));
            var container = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", container) { FileIcons = lookup };
            var folder = new TreeNode("folder", NodeType.Directory, root);
            var xml = new TreeNode("a.xml", NodeType.File, folder);
            var other = new TreeNode("b.txt", NodeType.File, folder);
            var converter = new PackFileToImageValueConverter();

            Assert.That(converter.Convert(xml, typeof(ImageSource), null!, null!), Is.SameAs(_images[XmlIcon]));
            Assert.That(converter.Convert(other, typeof(ImageSource), null!, null!), Is.SameAs(IconLibrary.FileIcon));
            Assert.That(converter.Convert(folder, typeof(ImageSource), null!, null!), Is.SameAs(IconLibrary.FolderIcon));
        }

        [Test]
        public void Renaming_a_file_refreshes_its_icon()
        {
            var root = new RootTreeNode("test.pack", PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack"));
            var file = new TreeNode("a.txt", NodeType.File, root);
            var changed = new List<string?>();
            file.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            file.Name = "a.xml";

            Assert.That(changed, Does.Contain(nameof(TreeNode.IconNode)));
        }
    }
}
