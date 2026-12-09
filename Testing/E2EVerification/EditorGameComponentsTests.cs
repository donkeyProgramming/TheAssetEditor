using Editors.BmdEditor;
using Editors.BmdEditor.Services;
using Editors.CscEditor;
using Editors.CscEditor.Services;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Interactions;
using Editors.SuperView;
using Editors.Shared.Core.Common.BaseControl;
using Editors.VfxEditor;
using Editors.VfxEditor.Preview;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // An editor's own 3D components (EditorInfoBuilder.AddGameComponent) go into that editor's view
    // only. They used to go into every 3D editor, so Kitbash, SuperView and the Skeleton Tool each built the BMD,
    // CSC and VFX editors' gizmos and previews, and every new 3D editor would have added its own to all the others.
    public class EditorGameComponentsTests
    {
        AssetEditorTestRunner? _runner;

        [TearDown]
        public void DisposeRunner() => _runner?.Dispose();

        static IEnumerable<EditorId> ToolsMenuEditors() => BuiltInEditors.ToolsMenu();

        [TestCaseSource(nameof(ToolsMenuEditors))]
        public void An_editor_gets_no_other_editors_components(EditorId editor)
        {
            var (opened, components) = Open(editor);

            // Shared components live in GameWorld.Core and Editors.Shared.Core; the runner's keyboard and mouse are mocks
            var shared = new[] { typeof(IWpfGame).Assembly, typeof(EditorHostBase).Assembly, opened.GetType().Assembly };
            var foreign = components
                .Select(x => x.GetType())
                .Where(x => x.Assembly.IsDynamic == false && shared.Contains(x.Assembly) == false)
                .Select(x => x.FullName)
                .ToList();
            Assert.That(foreign, Is.Empty);
        }

        static IEnumerable<TestCaseData> EditorsWithOwnComponents() =>
        [
            new(KitbasherPlugin.KitbashEditor, typeof(KitbashInteractionHost)),
            new(BmdEditorPlugin.BmdEditor, typeof(BmdGizmoComponent)),
            new(CscEditorPlugin.CscEditor, typeof(CscAnimationComponent)),
            new(CscEditorPlugin.CscEditor, typeof(CscGizmoComponent)),
            new(VfxEditorPlugin.VfxEditor, typeof(VfxPreviewComponent)),
        ];

        [TestCaseSource(nameof(EditorsWithOwnComponents))]
        public void An_editor_gets_its_own_components(EditorId editor, Type component)
        {
            var (_, components) = Open(editor);
            Assert.That(components.Select(x => x.GetType()), Does.Contain(component));
        }

        static IEnumerable<EditorId> EditorsWithoutKitbashHost() =>
            [BmdEditorPlugin.BmdEditor, CscEditorPlugin.CscEditor, SuperViewPlugin.SuperViewEditor];

        [TestCaseSource(nameof(EditorsWithoutKitbashHost))]
        public void NonKitbashEditorsDoNotCreateTheInteractionHost(EditorId editor)
        {
            var (_, components) = Open(editor);
            Assert.That(components.OfType<KitbashInteractionHost>(), Is.Empty);
        }

        // The runner stays open until the test ends, so the caller can inspect the editor and its components
        (IEditorInterface Editor, List<IGameComponent> Components) Open(EditorId editor)
        {
            var runner = _runner = new AssetEditorTestRunner();
            runner.CreateCaContainer();
            var opened = runner.CommandFactory.Create<OpenEditorCommand>().Execute(editor);
            var game = (WpfGameMock)runner.ScopeRepository.GetRequiredService<IWpfGame>(opened);
            return (opened, game.Components);
        }
    }
}
