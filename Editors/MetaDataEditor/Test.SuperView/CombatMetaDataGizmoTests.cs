using Editors.SuperView.Editing;
using GameWorld.Core.Components.Gizmo;
using Microsoft.Xna.Framework;
using Shared.GameFormats.AnimationMeta.Definitions;
using Test.TestingUtility.Shared;

namespace Test.SuperView
{
    // The META gizmo's drags, driven through the handlers the low-level Gizmo calls, without a graphics device.
    public class CombatMetaDataGizmoTests
    {
        sealed class Harness
        {
            readonly TestMouse _mouse = new();
            public CombatMetaDataEditSession Session { get; } = new();
            public TestableGizmo Gizmo { get; }
            public FirePos_v10 Fire { get; } = new() { Position = new Vector3(1, 2, 3) };

            public IGameComponent? Owner => _mouse.MouseOwner;

            public Harness()
            {
                Gizmo = new TestableGizmo(_mouse, Session) { IsEnabled = true };
                Session.SetTarget(new object(), Fire, CombatMetaDataPoint.Position);
            }

            public void Translate(Vector3 delta) => Gizmo.Translate(new TransformationEventArgs(delta, PivotType.ObjectCenter));
        }

        // Exposes the handlers the low-level Gizmo's events are wired to, so the compiler checks the names
        sealed class TestableGizmo(TestMouse mouse, CombatMetaDataEditSession session)
            : CombatMetaDataGizmoComponent(null!, mouse, null!, null!, null!, null!, session)
        {
            public void DragStart() => OnDragStart();
            public void DragEnd() => OnDragEnd();
            public void Cancel() => CancelDrag();
            public void Translate(TransformationEventArgs e) => OnTranslate(null!, e);
        }

        [Test]
        public void Drag_MovesTheTag_AndIsOneUndoStep()
        {
            var h = new Harness();

            h.Gizmo.DragStart();
            Assert.That(h.Owner, Is.SameAs(h.Gizmo));
            h.Translate(new Vector3(1, 0, 0));
            h.Translate(new Vector3(1, 0, 0));
            h.Gizmo.DragEnd();

            Assert.Multiple(() =>
            {
                Assert.That(h.Fire.Position, Is.EqualTo(new Vector3(3, 2, 3)));
                Assert.That(h.Owner, Is.Null);
                Assert.That(h.Gizmo.IsDragActive, Is.False);
            });
            Assert.That(h.Session.Undo(), Is.True);
            Assert.That(h.Fire.Position, Is.EqualTo(new Vector3(1, 2, 3)));
            Assert.That(h.Session.CanUndo, Is.False);
        }

        [Test]
        public void CancelledDrag_PutsTheTagBack_AndIgnoresTheRestOfTheHeldDrag()
        {
            var h = new Harness();

            h.Gizmo.DragStart();
            h.Translate(new Vector3(1, 0, 0));
            h.Gizmo.Cancel();
            h.Translate(new Vector3(1, 0, 0));
            h.Gizmo.DragEnd();

            Assert.Multiple(() =>
            {
                Assert.That(h.Fire.Position, Is.EqualTo(new Vector3(1, 2, 3)));
                Assert.That(h.Session.CanUndo, Is.False);
                Assert.That(h.Owner, Is.Null);
            });
        }

        [Test]
        public void InterruptDrag_KeepsWhatTheDragDid_AndIgnoresTheRest()
        {
            var h = new Harness();

            h.Gizmo.DragStart();
            h.Translate(new Vector3(1, 0, 0));
            h.Gizmo.InterruptDrag();
            h.Translate(new Vector3(1, 0, 0));
            h.Gizmo.DragStart(); // the button is still held: no new drag starts

            Assert.Multiple(() =>
            {
                Assert.That(h.Fire.Position, Is.EqualTo(new Vector3(2, 2, 3)));
                Assert.That(h.Session.CanUndo, Is.True);
                Assert.That(h.Gizmo.IsDragActive, Is.False);
            });
        }

        [Test]
        public void Disabled_DoesNotStartADrag()
        {
            var h = new Harness();
            h.Gizmo.IsEnabled = false;

            h.Gizmo.DragStart();
            h.Translate(new Vector3(1, 0, 0));

            Assert.That(h.Fire.Position, Is.EqualTo(new Vector3(1, 2, 3)));
            Assert.That(h.Owner, Is.Null);
        }

        [Test]
        public void RotateMode_OnAPositionOnlyTag_DoesNotStartADrag()
        {
            var h = new Harness();
            h.Gizmo.TransformMode = CombatMetaDataTransformMode.Rotate;

            h.Gizmo.DragStart();

            Assert.That(h.Gizmo.IsDragActive, Is.False);
            Assert.That(h.Owner, Is.Null);
        }
    }
}
