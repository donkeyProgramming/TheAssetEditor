using Editors.KitbasherEditor.Core.MenuSystem;
using Editors.KitbasherEditor.UvEditor.Presentation;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.Misc;

namespace Editors.KitbasherEditor.UvEditor
{
    /// <summary>Opens the modeless UV editor for the one selected mesh. Only one window can be open at a time.</summary>
    public class OpenUvEditorCommand : IScopedKitbasherUiCommand, IDisposable
    {
        private readonly IAbstractFormFactory<UvEditorWindow> _windowFactory;
        private readonly SelectionManager _selectionManager;
        private UvEditorWindow? _window;

        public string ToolTip { get; set; } = "Open the UV editor for the selected mesh";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.OneObjectSelected;
        public Hotkey? HotKey => null;

        public OpenUvEditorCommand(IAbstractFormFactory<UvEditorWindow> windowFactory, SelectionManager selectionManager)
        {
            _windowFactory = windowFactory;
            _selectionManager = selectionManager;
        }

        public void Execute()
        {
            if (_window != null)
            {
                _window.BringToFront();
                return;
            }

            if (_selectionManager.GetState().GetSingleSelectedObject() is not Rmv2MeshNode mesh)
                return;

            var window = _windowFactory.Create();
            if (!window.ViewModel.TryOpen(mesh))
                return;

            _window = window;
            _window.Closed += OnWindowClosed;
            _window.ViewModel.CloseRequested += OnCloseRequested;
            _window.Show();
        }

        private void OnCloseRequested() => _window?.Dispatcher.BeginInvoke(() => _window?.Close());

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            if (_window != null)
            {
                _window.Closed -= OnWindowClosed;
                _window.ViewModel.CloseRequested -= OnCloseRequested;
                _window.ViewModel.Dispose();
            }
            _window = null;
        }

        public void Dispose()
        {
            _window?.Close();
            _window = null;
        }
    }
}
