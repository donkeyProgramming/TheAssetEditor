using System.Windows.Controls;
using System.Windows.Media;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    internal class PackFileTooltipTests : PackFileTreeTestBase
    {
        class Provider(string extension, Func<PackFile, object?> tooltip) : IPackFileTooltipProvider
        {
            public List<string> Asked { get; } = [];
            public bool CanDescribe(string fullPath) => fullPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
            public object? GetTooltip(PackFile file, string fullPath)
            {
                Asked.Add(fullPath);
                return tooltip(file);
            }
        }

        [Test]
        public void The_first_provider_with_content_wins()
        {
            var empty = new Provider(".hello", _ => null);
            var blank = new Provider(".hello", _ => " ");
            var first = new Provider(".hello", f => "first " + f.Name);
            var second = new Provider(".hello", _ => "second");
            var service = new PackFileTooltipService([empty, blank, first, second]);

            var tooltip = service.GetTooltip(@"a\b.hello", () => PackFile.CreateFromASCII("b.hello", "x"));

            Assert.That(tooltip, Is.EqualTo("first b.hello"));
            Assert.That(second.Asked, Is.Empty);
        }

        [Test]
        public void The_file_is_looked_up_only_when_a_provider_describes_it()
        {
            var lookups = 0;
            var service = new PackFileTooltipService([new Provider(".hello", _ => "hi"), new Provider(".hello", _ => "hi")]);

            Assert.That(service.GetTooltip("a.txt", () => { lookups++; return null; }), Is.Null);
            Assert.That(lookups, Is.Zero);

            service.GetTooltip("a.hello", () => { lookups++; return PackFile.CreateFromASCII("a.hello", "x"); });
            Assert.That(lookups, Is.EqualTo(1));
        }

        [Test]
        public void A_provider_that_throws_is_skipped()
        {
            var service = new PackFileTooltipService([new Provider(".hello", _ => throw new InvalidOperationException("broken")), new Provider(".hello", _ => "works")]);
            Assert.That(service.GetTooltip("a.hello", () => PackFile.CreateFromASCII("a.hello", "x")), Is.EqualTo("works"));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void An_image_is_shown_at_most_256_pixels_square()
        {
            var image = new DrawingImage();
            var service = new PackFileTooltipService([new Provider(".png", _ => image)]);

            var tooltip = service.GetTooltip("a.png", () => PackFile.CreateFromASCII("a.png", "x"));

            Assert.That(tooltip, Is.InstanceOf<Image>());
            var shown = (Image)tooltip!;
            Assert.That(shown.Source, Is.SameAs(image));
            Assert.That(shown.MaxWidth, Is.EqualTo(256));
            Assert.That(shown.MaxHeight, Is.EqualTo(256));
        }

        [Test]
        public void The_tree_asks_for_files_only_and_passes_the_file()
        {
            AddPackFiles(false, "mod.pack", "mod.pack", @"hello\greeting.hello");
            var provider = new Provider(".hello", f => System.Text.Encoding.ASCII.GetString(f.DataSource.ReadData()));
            var settings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);
            using var tree = new PackFileBrowserViewModel(settings, null!, ContextMenuType.None, _packFileService, _eventHub, null!, true, false,
                tooltips: new PackFileTooltipService([provider]));

            var folder = tree.Files[0].Children.Single();
            var file = folder.Children.Single();

            Assert.That(tree.GetTooltip(folder), Is.Null);
            Assert.That(tree.GetTooltip(file), Is.EqualTo("content"));
            Assert.That(provider.Asked, Is.EqualTo(new[] { @"hello\greeting.hello" }));
        }

        [Test]
        public void A_tree_without_providers_has_no_tooltips()
        {
            AddPackFiles(false, "mod.pack", "mod.pack", @"greeting.hello");
            using var tree = PackFileBrowser();
            Assert.That(tree.GetTooltip(tree.Files[0].Children.Single()), Is.Null);
        }
    }
}
