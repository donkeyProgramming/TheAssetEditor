using System;
using System.Windows;
using CommunityToolkit.Diagnostics;

// there is a bug in visual studio code generation. Having generated classes with
// Overlapping names (Shared.Ui and Editors.Shared) causes compile errors as the code 
// generator struggls to resolve the naming
namespace WindowHandling 
{
    public  class AssetEditorWindow : Window, IDisposable
    {
        public bool AlwaysOnTop { get; set; } = false;
        public static readonly DependencyProperty HelpDocumentPathProperty =
            DependencyProperty.Register(nameof(HelpDocumentPath), typeof(string), typeof(AssetEditorWindow), new PropertyMetadata(string.Empty));

        public string HelpDocumentPath
        {
            get => (string)GetValue(HelpDocumentPathProperty);
            set => SetValue(HelpDocumentPathProperty, value);
        }

        bool _isDisposed = false;

        public AssetEditorWindow()
        {
            Owner = Application.Current.MainWindow;
            Deactivated += AssetEdWindow_Deactivated;
        }

        // For a window that is already open: restores it if it was minimized and puts it in front
        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private void AssetEdWindow_Deactivated(object? sender, EventArgs e)
        {
            if (AlwaysOnTop && sender != null)
            {
                var window = (Window)sender;
                Guard.IsNotNull(window, "window should not be null");
                window.Topmost = true;
            }
        }

        public virtual void Dispose()
        {
            if (_isDisposed == false)
                Deactivated -= AssetEdWindow_Deactivated;
            _isDisposed = true;
        }
    }
}
