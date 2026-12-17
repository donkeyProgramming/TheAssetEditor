using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using GameWorld.Core.Components;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Services
{
    // A plugin can add a 3D component to every 3D editor. One that can't be made is left out, and the editor still opens.
    public class BrokenGameComponentTests
    {
        [Test]
        public void A3DComponentThatCantBeMade_IsLeftOut_AndTheEditorStillOpens()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.AddScoped<IGameComponent>(_ => throw new InvalidOperationException("broken plugin component"));
                services.AddScoped<IGameComponent, WorkingComponent>();
            });
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);

            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(TestFiles.RmvFilePathKarl) as KitbasherViewModel;

            Assert.That(editor, Is.Not.Null);
            var components = ((WpfGameMock)runner.GetRequiredServiceInCurrentEditorScope<IWpfGame>()).Components;
            Assert.That(components.OfType<WorkingComponent>().Count(), Is.EqualTo(1));
            Assert.That(components.OfType<SceneManager>().Count(), Is.EqualTo(1));
            Assert.That(components.OfType<Editors.KitbasherEditor.Interactions.KitbashInteractionHost>().Count(), Is.EqualTo(1));
        }

        class WorkingComponent : IGameComponent
        {
            public void Initialize() { }
        }
    }
}
