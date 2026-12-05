using Editors.Audio.Shared.Storage;
using Editors.Ipc;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The IPC server and the game-files audio cache build used to be started by App.xaml.cs, and IPC referenced
    // Kitbash to import into it. Now they are their plugins' startup tasks, and IPC finds Kitbash through
    // IAcceptsImportedFile.
    [Apartment(ApartmentState.STA)]
    public class PluginStartupAndImportTests
    {
        [Test]
        public void The_ipc_server_and_audio_cache_build_are_registered_startup_tasks()
        {
            using var runner = new AssetEditorTestRunner();

            var tasks = runner.ServiceProvider.GetServices<StartupTaskRegistration>().Select(x => x.TaskType);

            Assert.That(tasks, Is.SupersetOf(new[] { typeof(IpcServerStartupTask), typeof(GameFilesAudioCacheStartupTask) }));
        }

        [Test]
        public void Kitbash_is_the_editor_that_accepts_imported_files()
        {
            Assert.That(typeof(IAcceptsImportedFile).IsAssignableFrom(typeof(KitbasherViewModel)), Is.True);
        }

        // Before IAcceptsImportedFile, IPC passed KitbasherPlugin.KitbashEditor as the preferred editor for these
        [TestCase("arb_base_elephant_1.wsmodel")]
        [TestCase("arb_base_elephant.variantmeshdefinition")]
        public void Ipc_opens_meshes_it_must_not_ask_about_in_kitbash(string fileName)
        {
            using var runner = new AssetEditorTestRunner();
            var executor = new ExternalFileOpenExecutor(
                runner.ServiceProvider.GetRequiredService<IUiCommandFactory>(),
                runner.ServiceProvider.GetRequiredService<IEditorManager>(),
                runner.ServiceProvider.GetRequiredService<IEditorDatabase>());

            var editor = executor.FindImportEditor(PackFile.CreateFromBytes(fileName, []));

            Assert.That(editor, Is.EqualTo(KitbasherPlugin.KitbashEditor));
        }
    }
}
