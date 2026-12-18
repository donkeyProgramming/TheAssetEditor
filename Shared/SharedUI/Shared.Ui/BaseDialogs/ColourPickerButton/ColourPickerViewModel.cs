using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Xna.Framework;

namespace Shared.Ui.BaseDialogs.ColourPickerButton
{
    public partial class ColourPickerViewModel : ObservableObject
    {
        private readonly Action<Vector3>? _onColourChangedCallback;
        
        public Vector3 SelectedColour { get; private set; }
        [ObservableProperty] System.Windows.Media.Color _pickedColor;

        public ColourPickerViewModel(Vector3 colour, Action<Vector3>? OnColourChangedCallback = null)
        {
            SelectedColour = colour;
            _onColourChangedCallback = OnColourChangedCallback;
            _pickedColor = System.Windows.Media.Color.FromRgb((byte)(colour.X * 255f), (byte)(colour.Y * 255f), (byte)(colour.Z * 255f));
        }

        // Not on the picker's ColorChanged event, which it also raises when it is put away with nothing picked
        partial void OnPickedColorChanged(System.Windows.Media.Color value)
        {
            SelectedColour = new Vector3(value.R / 256f, value.G / 256f, value.B / 256f);
            _onColourChangedCallback?.Invoke(SelectedColour);
        }
    }
}
