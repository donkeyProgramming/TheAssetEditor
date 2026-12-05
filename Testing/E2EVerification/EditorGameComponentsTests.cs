using Editors.BmdEditor.Services;
using Editors.CscEditor.Services;
using Editors.Shared.Core.Common.BaseControl;
using Editors.VfxEditor.Preview;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // An editor's own 3D components (DependencyContainer.RegisterEditorGameComponent) go into that editor's view
    // only. They used to go into every 3D editor, so Kitbash, SuperView and the Skeleton Tool each built the BMD,
    // CSC and VFX editors' gizmos and previews, and every new 3D editor would have added its own to all the others.
    [Apartment(ApartmentState.STA)]
    public class EditorGameComponentsTests
    {
        static IEnumerable<EditorEnums> ToolsMenuEditors()
        {
            var runner = new AssetEditorTestRunner();
            return runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos().Where(x => x.AddToolbarButton).Select(x => x.EditorEnum).ToList();
        }

        [TestCaseSource(nameof(ToolsMenuEditors))]
        public void An_editor_gets_no_other_editors_components(EditorEnums editor)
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

        [TestCase(EditorEnums.BMD_Editor, typeof(BmdGizmoComponent))]
        [TestCase(EditorEnums.Csc_Editor, typeof(CscAnimationComponent))]
        [TestCase(EditorEnums.Csc_Editor, typeof(CscGizmoComponent))]
        [TestCase(EditorEnums.Vfx_Editor, typeof(VfxPreviewComponent))]
        public void An_editor_gets_its_own_components(EditorEnums editor, Type component)
        {
            var (_, components) = Open(editor);
            Assert.That(components.Select(x => x.GetType()), Does.Contain(component));
        }

        static (IEditorInterface Editor, List<IGameComponent> Components) Open(EditorEnums editor)
        {
            var runner = new AssetEditorTestRunner();
            runner.CreateCaContainer();
            var opened = runner.CommandFactory.Create<OpenEditorCommand>().Execute(editor);
            var game = (WpfGameMock)runner.ScopeRepository.GetRequiredService<IWpfGame>(opened);
            return (opened, game.Components);
        }
    }
}
