using System.Windows.Input;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core.MenuBarViews;
using KitbasherEditor.ViewModels.MenuBarViews;
using Shared.Core.Commands;
using Editors.KitbasherEditor.Core.MenuSystem;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Keyboard
{
    // Hotkeys in the kitbash tool fire when the key is released, never when it goes down. MenuBarView used to pass
    // KeyDown on as a release too, so a key-release hotkey (space toggles "view only selected") fired twice per press
    // and undid itself. These drive the editor's real MenuBarViewModel through the real dispatcher, with W, which
    // switches the transform tool to Translate
    [TestFixture]
    public class MenuBarKeyboardHandlingTests
    {
        AssetEditorTestRunner _runner = null!;
        MenuBarViewModel _menuBar = null!;
        MenuBarKeyboardDispatcher _dispatcher = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            var runner = _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);
            runner.CommandFactory.Create<OpenEditorCommand>().Execute(runner.PackFileService.FindFile(TestFiles.WsFilePathKarl)!, KitbasherPlugin.KitbashEditor);

            _menuBar = runner.GetRequiredServiceInCurrentEditorScope<MenuBarViewModel>();
            _dispatcher = new MenuBarKeyboardDispatcher(() => true, () => _menuBar);
            Assert.That(_menuBar.TransformTool.IsVisible, Is.False, "precondition: no transform mode");
        }

        [Test]
        public void KeyDown_DoesNotTriggerTheHotkey()
        {
            _dispatcher.HandleKeyDown(Key.W, Key.W, ModifierKeys.None, isSourceTextBox: false);

            Assert.That(_menuBar.TransformTool.IsVisible, Is.False);
        }

        [Test]
        public void KeyRelease_TriggersTheHotkey()
        {
            _dispatcher.HandleKeyUp(Key.W, Key.W, ModifierKeys.None, isSourceTextBox: false);

            Assert.That(_menuBar.TransformTool.IsVisible, Is.True);
            Assert.That(_menuBar.TransformTool.Text, Is.EqualTo("Translate:"));
        }

        [Test]
        public void KeyRelease_InATextBox_DoesNotTriggerTheHotkey()
        {
            _dispatcher.HandleKeyUp(Key.W, Key.W, ModifierKeys.None, isSourceTextBox: true);

            Assert.That(_menuBar.TransformTool.IsVisible, Is.False);
        }
    }

    [TestFixture]
    public class ActionHotkeyHandlerTests
    {
        [Test]
        public void TriggerCommand_RunsTheRegisteredActionOnce()
        {
            var count = 0;
            var handler = new ActionHotkeyHandler();
            handler.Register(new MenuAction { Hotkey = new Hotkey(Key.Space, ModifierKeys.None), ActionTriggeredCallback = () => count++ });

            Assert.That(handler.TriggerCommand(Key.Space, ModifierKeys.None), Is.True);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void TriggerCommand_OtherKey_RunsNothing()
        {
            var count = 0;
            var handler = new ActionHotkeyHandler();
            handler.Register(new MenuAction { Hotkey = new Hotkey(Key.Space, ModifierKeys.None), ActionTriggeredCallback = () => count++ });

            handler.TriggerCommand(Key.W, ModifierKeys.None);

            Assert.That(count, Is.EqualTo(0));
        }
    }
}
