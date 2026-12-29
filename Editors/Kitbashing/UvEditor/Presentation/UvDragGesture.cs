using System.Windows;
using Editors.KitbasherEditor.UvEditor.Viewing;

namespace Editors.KitbasherEditor.UvEditor.Presentation
{
    /// <summary>The state of one left button press on the canvas, from the press to the release.</summary>
    internal sealed class UvDragGesture(Point start)
    {
        private const double DragThreshold = 4;

        public Point Start { get; } = start;
        public Point Current { get; set; } = start;

        /// <summary>A rubber band is being drawn.</summary>
        public bool Boxing { get; set; }

        /// <summary>The press was on a point, or inside the selection box, so a drag moves the selection.</summary>
        public bool PressedOnPoint { get; set; }

        /// <summary>The press was on a handle of the selection box, so a drag scales or rotates the selection.</summary>
        public UvBoxHandle Handle { get; set; }
        public UvSelectionBox? HandleBox { get; set; }

        public bool MoveStarted { get; private set; }

        /// <summary>The editor refused to start the move, so the rest of the press does nothing.</summary>
        public bool MoveRefused { get; private set; }

        public bool OnHandle => Handle != UvBoxHandle.None;
        public bool Dragged => (Current - Start).Length >= DragThreshold;

        /// <summary>Starts the move on the first update after the drag threshold, once. True while a move is running.</summary>
        public bool EnsureMoveStarted(UvEditorViewModel viewModel)
        {
            if (Dragged && !MoveStarted && !MoveRefused)
            {
                MoveStarted = viewModel.BeginMove();
                MoveRefused = !MoveStarted;
            }

            return MoveStarted;
        }
    }
}
