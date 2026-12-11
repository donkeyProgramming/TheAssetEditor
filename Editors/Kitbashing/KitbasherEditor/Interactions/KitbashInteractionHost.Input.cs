using System.Runtime.InteropServices;
using System.Windows;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed partial class KitbashInteractionHost
    {
        internal bool OnKey(ViewportKeyTransition key, Vector2 position)
        {
            RefreshProvider();
            if (_interaction == null || _inactiveViewport)
                return false;

            var input = new KitbashInputEvent(key.IsPressed ? KitbashInputKind.KeyDown : KitbashInputKind.KeyUp,
                position, key.Modifiers, key.Key);

            if (key.IsPressed && _lease != null && key.Key == Keys.V && key.Modifiers == ViewportModifiers.Control)
            {
                string text;
                try { text = Clipboard.GetText(TextDataFormat.UnicodeText); }
                catch (ExternalException) { text = ""; }
                HandleInput(input with { Kind = KitbashInputKind.Paste, Text = text });
                return true;
            }

            if (HandleInput(input))
                return true;

            if (key.IsPressed && key.Key == Keys.Z && _lease == null && _context is { } context)
            {
                if (key.Modifiers == ViewportModifiers.Control)
                {
                    TryUndo(context);
                    return true;
                }
                if (key.Modifiers == (ViewportModifiers.Control | ViewportModifiers.Shift))
                {
                    TryRedo(context);
                    return true;
                }
            }

            return false;
        }

        internal bool DiscardOwnedKeyRelease(System.Windows.Input.Key key, System.Windows.Input.Key systemKey) =>
            _keyboard?.ForgetConsumedKey(ToViewportKey(key, systemKey)) == true;

        internal void ObserveNativeKeyDown(System.Windows.Input.Key key, System.Windows.Input.Key systemKey) =>
            _keyboard?.ForgetConsumedKey(ToViewportKey(key, systemKey));

        private static Keys ToViewportKey(System.Windows.Input.Key key, System.Windows.Input.Key systemKey) =>
            (Keys)System.Windows.Input.KeyInterop.VirtualKeyFromKey(key == System.Windows.Input.Key.System ? systemKey : key);

        private bool OnText(string text, Vector2 position)
        {
            RefreshProvider();
            return HandleInput(new KitbashInputEvent(KitbashInputKind.Text, position, WpfKeyboard.Modifiers, Text: text));
        }

        internal bool HandleInput(KitbashInputEvent input)
        {
            var handled = false;
            return Invoke(nameof(IKitbashInteraction.TryHandleInput), interaction => handled = interaction.TryHandleInput(input)) && handled;
        }

        internal bool HandleDrag(KitbashHandleHit hit)
        {
            var handled = false;
            return Invoke(nameof(IKitbashInteraction.TryBeginHandleDrag), interaction => handled = interaction.TryBeginHandleDrag(hit)) && handled;
        }

        internal bool FocusViewport(KitbashInteractionContext context)
        {
            if (!IsCurrent(context) || _inactiveViewport ||
                _element is not { IsLoaded: true, IsVisible: true, IsEnabled: true, Focusable: true } element ||
                Window.GetWindow(element)?.IsActive != true)
                return false;

            if (!element.IsKeyboardFocused)
                element.Focus();
            return element.IsKeyboardFocused;
        }

        private Vector2? GetHoverPosition()
        {
            if (_element is not { IsVisible: true } element)
                return null;

            if (!element.IsMouseOver)
            {
                // An open toolbar dropdown can own WPF mouse capture while the cursor moves back onto the viewport.
                if (System.Windows.Input.Mouse.Captured == null || Window.GetWindow(element) is not { IsActive: true } window ||
                    !ReferenceEquals(window.InputHitTest(System.Windows.Input.Mouse.GetPosition(window)), element))
                    return null;
            }

            var position = System.Windows.Input.Mouse.GetPosition(element);
            return position.X >= 0 && position.Y >= 0 && position.X < element.ActualWidth && position.Y < element.ActualHeight
                ? new Vector2((float)position.X, (float)position.Y)
                : null;
        }

        public override void Update(GameTime gameTime)
        {
            RefreshProvider();
            if (IsInteractionActive && !_inactiveViewport)
                UpdateInteractionFrame(gameTime, GetHoverPosition());
        }

        internal void UpdateInteractionFrame(GameTime gameTime, Vector2? hoverPosition)
        {
            if (_interaction == null || _inactiveViewport)
                return;
            if (_transform?.IsValid == false)
            {
                Interrupt(KitbashInterruption.MeshRemoved);
                return;
            }

            if (CanUsePointer && _mouse != null)
            {
                foreach (var edge in _mouse.ModelingTransitions)
                {
                    if (_interaction == null || !CanUsePointer)
                        break;
                    RoutePointer(edge);
                }
            }

            var frame = new KitbashViewportFrame(gameTime.ElapsedGameTime, Metrics, Camera,
                _lease == null && hoverPosition is { } position ? position : _pointer.Position(),
                CanUsePointer ? _mouse?.NavigationDelta ?? Vector2.Zero : Vector2.Zero,
                HasFocus ? WpfKeyboard.Modifiers : ViewportModifiers.None, HasFocus, CanUsePointer)
            {
                IsPointerOverViewport = hoverPosition.HasValue,
            };
            Invoke(nameof(IKitbashInteraction.Update), interaction => interaction.Update(frame));

            _overlay = null;
            var batch = new KitbashOverlayBuilder();
            if (Invoke(nameof(IKitbashInteraction.BuildOverlay), interaction => interaction.BuildOverlay(batch)))
            {
                if (!frame.IsPointerOverViewport && !frame.HasViewportFocus && _element != null)
                    batch.ClearScreenPrimitives();
                AppendSelectionHighlight(batch);
                batch.Seal();
                _overlay = batch;
            }
        }

        private void RoutePointer(ViewportButtonTransition edge)
        {
            var modal = _lease != null;
            if (!modal && edge.Button == MouseButton.Left && edge.IsPressed)
            {
                if (_services.GetRequiredService<ViewportGizmo>().HitTestAxis(edge.LogicalPosition) != NavigationAxis.None)
                    return;
                if (_nativeGizmo?.HitTestHandle(edge.LogicalPosition) is { } hit && hit.Axis != GizmoAxis.None)
                {
                    if (HandleDrag(new KitbashHandleHit(hit.Axis, hit.Mode, hit.Pivot, edge.LogicalPosition, edge.Modifiers)) || _lease != null)
                        _mouse!.ConsumeModelButton(edge.Button);
                    return;
                }
            }

            var handled = HandleInput(new KitbashInputEvent(edge.IsPressed ? KitbashInputKind.PointerDown : KitbashInputKind.PointerUp,
                edge.LogicalPosition, edge.Modifiers, Button: edge.Button));
            if (!modal && !handled && _lease == null)
                handled = TryDefaultEdgeGesture(edge);
            else if (edge.Button == MouseButton.Left)
                _edgeStart = null;
            if (modal || handled || _lease != null)
                _mouse!.ConsumeModelButton(edge.Button);
        }

        public override void Draw(GameTime gameTime)
        {
            if (_overlay is not { HasForeground: true } overlay || !Metrics.IsValid)
                return;
            _renderer ??= new KitbashOverlayRenderer(_renderEngine!,
                _services.GetRequiredService<IGraphicsResourceCreator>(), _services.GetRequiredService<IDeviceResolver>());
            _renderer.Draw(overlay, Metrics, Camera);
        }

        internal bool TryAcquirePointer(KitbashInteractionContext context, ViewportPointerCaptureMode mode, out IDisposable? lease)
        {
            lease = null;
            if (!IsCurrent(context) || !CanUsePointer || _lease != null || _mouse?.TryCaptureModel(this, mode) != true)
                return false;
            _lease = new PointerLease(this);
            lease = _lease;
            return true;
        }

        private void ReleasePointer(PointerLease lease)
        {
            if (ReferenceEquals(_lease, lease))
            {
                _lease = null;
                _mouse!.ReleaseModelCapture(retainLeftCapture: _interaction != null && !_notifyingInterruption);
            }
        }

        private sealed class PointerLease(KitbashInteractionHost host) : IDisposable
        {
            public void Dispose() => host.ReleasePointer(this);
        }
    }
}
