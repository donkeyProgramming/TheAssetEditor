using Moq;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    public class EditorDatabaseTests
    {
        // One view model type per editor, so a test sees which one was created
        class A; class B;

        static readonly EditorId s_a = new("A");
        static readonly EditorId s_b = new("B");

        List<EditorInfo>? _offered;
        Type? _created;

        EditorDatabase Create(Action<EditorInfo> a, Action<EditorInfo> b)
        {
            _offered = null;
            _created = null;
            var selector = new Mock<IToolSelectorUiProvider>();
            selector.Setup(x => x.CreateAndShow(It.IsAny<IReadOnlyList<EditorInfo>>()))
                .Returns((IReadOnlyList<EditorInfo> editors) => { _offered = [.. editors]; return null; });
            var scopes = new Mock<IScopeRepository>();
            scopes.Setup(x => x.CreateScope(It.IsAny<Type>())).Returns((Type type) => { _created = type; return Mock.Of<IEditorInterface>(); });

            var database = new EditorDatabase(scopes.Object, selector.Object);
            var infoA = new EditorInfo(s_a, "A", typeof(object), typeof(A));
            var infoB = new EditorInfo(s_b, "B", typeof(object), typeof(B));
            a(infoA);
            b(infoB);
            database.Register(infoA);
            database.Register(infoB);
            return database;
        }

        static Action<EditorInfo> Opens(string extension, int priority = 50, params string[] folders) => info =>
        {
            info.Extensions.Add(new(extension, priority));
            info.FolderRules.AddRange(folders);
        };

        [TestCase(@"ui\a.twui.xml", typeof(A))]
        [TestCase(@"ui\A.TWUI.XML", typeof(A))]
        [TestCase(@"ui\a.xml", typeof(B))]
        [TestCase(@"ui\a.v2.xml", typeof(B))]
        public void TheLongestExtensionWins(string path, Type expected)
        {
            var database = Create(Opens(".twui.xml"), Opens(".xml"));
            database.Create(path);
            Assert.That(_created, Is.EqualTo(expected));
            Assert.That(_offered, Is.Null);
        }

        [Test]
        public void AnEditorItsFolderRuleExcludes_DoesNotHideOneWithAShorterExtension()
        {
            var database = Create(Opens(".twui.xml", EditorPriority.Default, @"\ui\"), Opens(".xml"));
            database.Create(@"other\a.twui.xml");
            Assert.That(_created, Is.EqualTo(typeof(B)));
        }

        [Test]
        public void SeveralEditors_AreOfferedHighestPriorityFirst()
        {
            var database = Create(Opens(".xml", EditorPriority.Low), Opens(".xml", EditorPriority.High));
            Assert.That(database.Create("a.xml"), Is.Null);
            Assert.That(_offered!.Select(x => x.Id), Is.EqualTo(new[] { s_b, s_a }));
        }

        [Test]
        public void ThePreferredEditor_OpensAFileItCan()
        {
            var database = Create(Opens(".xml"), Opens(".xml"));
            database.Create("a.xml", s_b);
            Assert.That(_created, Is.EqualTo(typeof(B)));
            Assert.That(_offered, Is.Null);
        }

        [Test]
        public void APreferredEditorThatCantOpenTheFile_IsIgnored()
        {
            var database = Create(Opens(".xml"), Opens(".txt"));
            database.Create("a.xml", s_b);
            Assert.That(_created, Is.EqualTo(typeof(A)));
        }

        [Test]
        public void AFileNoEditorOpens()
        {
            var database = Create(Opens(".xml"), Opens(".txt"));
            Assert.That(database.HasEditorFor("a.xml"), Is.True);
            Assert.That(database.HasEditorFor("a.png"), Is.False);
            Assert.That(database.Create("a.png"), Is.Null);
            Assert.That(_offered, Is.Null);
        }
    }
}
