using Editor.VisualSkeletonEditor;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using GameWorld.Core.Animation;
using GameWorld.Core.Components.Gizmo;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SkeletonEditor
{
    // Moving and turning the selected bone in the 3D view (#405): the gestures as the gizmo drives them
    [Apartment(ApartmentState.STA)]
    internal class SkeletonEditor_BoneGizmoTests
    {
        const string SkeletonPath = @"animations\skeletons\humanoid01.anim";
        const string BoneName = "upperleg_left";
        const float Tolerance = 1e-4f;
        // Axes go through a quaternion and back, which loses a little more
        const float AxisTolerance = 1e-3f;

        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        SkeletonEditorViewModel Open()
        {
            var runner = _runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"), true);
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<SkeletonEditorViewModel>(runner.PackFileService.FindFile(SkeletonPath)!, SkeletonEditorPlugin.SkeletonEditor);
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName(BoneName, editor.Bones);
            return editor;
        }

        static GameSkeleton Skeleton(SkeletonEditorViewModel editor) => editor.SceneObjects[0].Data.Skeleton;
        static int Bone(SkeletonEditorViewModel editor) => editor.SelectedBone!.BoneIndex;
        static int Child(SkeletonEditorViewModel editor) => Skeleton(editor).GetDirectChildBones(Bone(editor)).First();
        static Vector3 WorldPosition(SkeletonEditorViewModel editor, int bone) => Skeleton(editor).GetWorldTransform(bone).Translation;

        static Quaternion WorldRotation(SkeletonEditorViewModel editor, int bone)
        {
            Skeleton(editor).GetWorldTransform(bone).Decompose(out _, out var rotation, out _);
            return rotation;
        }

        static void AssertSameRotation(Quaternion actual, Quaternion expected, string message) =>
            Assert.That(Math.Abs(Quaternion.Dot(Quaternion.Normalize(actual), Quaternion.Normalize(expected))), Is.EqualTo(1).Within(Tolerance), message);

        static void AssertSamePosition(Vector3 actual, Vector3 expected, string message, float tolerance = Tolerance) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance), $"{message}: {actual} vs {expected}");

        static void Move(SkeletonEditorViewModel editor, params Vector3[] deltas)
        {
            Assert.That(editor.BeginBoneGesture(), Is.True);
            foreach (var delta in deltas)
                editor.MoveSelectedBone(delta);
            editor.EndBoneGesture(false);
        }

        [Test]
        public void Move_MovesTheBoneByWhatTheViewShows_TakesItsChildren_AndIsOneUndoStep()
        {
            var editor = Open();
            var bone = Bone(editor);
            var child = Child(editor);
            var boneBefore = WorldPosition(editor, bone);
            var childBefore = WorldPosition(editor, child);
            var shownX = editor.SelectedBoneTranslationOffset.X.Value;

            Move(editor, new Vector3(0.1f, 0, 0), new Vector3(0.1f, 0, 0.05f));

            Assert.Multiple(() =>
            {
                AssertSamePosition(WorldPosition(editor, bone), boneBefore + new Vector3(0.2f, 0, 0.05f), "the bone moved by the drag");
                AssertSamePosition(WorldPosition(editor, child), childBefore + new Vector3(0.2f, 0, 0.05f), "its child moved with it");
                Assert.That(editor.SelectedBoneTranslationOffset.X.Value, Is.EqualTo(shownX + 0.2).Within(Tolerance), "the shown translation follows");
                Assert.That(editor.HasUnsavedChanges, Is.True);
            });

            editor.UndoCommand.Execute(null);
            Assert.Multiple(() =>
            {
                AssertSamePosition(WorldPosition(editor, bone), boneBefore, "one undo puts the whole drag back");
                Assert.That(editor.CanUndo, Is.False, "the drag was one step");
                Assert.That(editor.HasUnsavedChanges, Is.False);
            });
        }

        [Test]
        public void Move_WithLocalTransformsShown_ChangesOnlyTheBonesLocalTranslation()
        {
            var editor = Open();
            editor.ShowBonesAsWorldTransform = false;
            var bone = Bone(editor);
            var rotationBefore = Skeleton(editor).Rotation[bone];
            var parentBefore = WorldPosition(editor, Skeleton(editor).GetParentBoneIndex(bone));
            var boneBefore = WorldPosition(editor, bone);

            Move(editor, new Vector3(0, 0.1f, 0));

            Assert.Multiple(() =>
            {
                AssertSamePosition(WorldPosition(editor, bone), boneBefore + new Vector3(0, 0.1f, 0), "the bone moved by the drag in the view");
                AssertSameRotation(Skeleton(editor).Rotation[bone], rotationBefore, "moving doesn't turn it");
                AssertSamePosition(WorldPosition(editor, Skeleton(editor).GetParentBoneIndex(bone)), parentBefore, "its parent stays");
            });
        }

        [Test]
        public void Turn_TurnsTheBoneAboutItself_AndItsChildrenAroundIt()
        {
            var editor = Open();
            var bone = Bone(editor);
            var child = Child(editor);
            var bonePosition = WorldPosition(editor, bone);
            var childBefore = WorldPosition(editor, child);
            var rotationBefore = WorldRotation(editor, bone);
            var delta = Matrix.CreateRotationY(0.3f);

            Assert.That(editor.BeginBoneGesture(), Is.True);
            editor.TurnSelectedBone(delta);
            editor.EndBoneGesture(false);

            var expectedRotation = Quaternion.CreateFromRotationMatrix(Matrix.CreateFromQuaternion(rotationBefore) * delta);
            Assert.Multiple(() =>
            {
                AssertSameRotation(WorldRotation(editor, bone), expectedRotation, "the bone turned by the drag, in the world");
                AssertSamePosition(WorldPosition(editor, bone), bonePosition, "turning doesn't move it");
                AssertSamePosition(WorldPosition(editor, child), bonePosition + Vector3.Transform(childBefore - bonePosition, delta), "its child turned around it");
                Assert.That(editor.CanUndo, Is.True);
            });
        }

        [Test]
        public void TechSkeleton_DragsFollowTheMirroredView()
        {
            var editor = Open();
            editor.IsTechSkeleton = true;
            var bone = Bone(editor);
            var offset = editor.SceneObjects[0].Data.Offset;
            var shownBefore = editor.SelectedBoneDisplayPosition!.Value;
            var worldBefore = WorldPosition(editor, bone);

            Move(editor, new Vector3(0, 0, 0.1f));
            Assert.Multiple(() =>
            {
                AssertSamePosition(editor.SelectedBoneDisplayPosition!.Value, shownBefore + new Vector3(0, 0, 0.1f), "the bone moves the way it was dragged in the view");
                AssertSamePosition(WorldPosition(editor, bone), worldBefore - new Vector3(0, 0, 0.1f), "which is the other way in the skeleton");
            });

            var shownTransform = Skeleton(editor).GetWorldTransform(bone) * offset;
            var delta = Matrix.CreateRotationX(0.4f);
            editor.BeginBoneGesture();
            editor.TurnSelectedBone(delta);
            editor.EndBoneGesture(false);

            var expected = shownTransform * delta;
            var actual = Skeleton(editor).GetWorldTransform(bone) * offset;
            Assert.Multiple(() =>
            {
                AssertSamePosition(actual.Right, expected.Right, "shown X axis turned by the drag", AxisTolerance);
                AssertSamePosition(actual.Up, expected.Up, "shown Y axis turned by the drag", AxisTolerance);
                AssertSamePosition(actual.Backward, expected.Backward, "shown Z axis turned by the drag", AxisTolerance);
            });
        }

        [Test]
        public void HandleOrientation_MoveFollowsTheShownValues_RotateFollowsTheBone()
        {
            var editor = Open();
            var bone = Bone(editor);
            var parent = Skeleton(editor).GetParentBoneIndex(bone);

            AssertSameRotation(editor.GetHandleOrientation(BoneEditTool.Move), Quaternion.Identity, "world values: world axes");
            AssertSameRotation(editor.GetHandleOrientation(BoneEditTool.Rotate), WorldRotation(editor, bone), "turning: the bone's own axes");

            editor.ShowBonesAsWorldTransform = false;
            AssertSameRotation(editor.GetHandleOrientation(BoneEditTool.Move), WorldRotation(editor, parent), "local values: the parent's axes");
        }

        // The gizmo's handlers, as the low-level Gizmo calls them, against the editor
        sealed class TestableGizmo(TestMouse mouse) : BoneGizmoComponent(null!, mouse, null!, null!, null!, null!)
        {
            public void DragStart() => OnDragStart();
            public void DragEnd() => OnDragEnd();
            public void Cancel() => CancelDrag();
            public void Translate(Vector3 delta) => OnTranslate(null!, new TransformationEventArgs(delta, PivotType.ObjectCenter));
        }

        TestableGizmo ConnectGizmo(SkeletonEditorViewModel editor, TestMouse mouse)
        {
            var gizmo = new TestableGizmo(mouse) { Tool = BoneEditTool.Move, IsEnabled = true };
            gizmo.Connect(editor);
            return gizmo;
        }

        [Test]
        public void GizmoDrag_CancelledDrag_PutsTheBoneBack_WithNothingToUndo()
        {
            var editor = Open();
            var mouse = new TestMouse();
            var gizmo = ConnectGizmo(editor, mouse);
            var before = WorldPosition(editor, Bone(editor));

            gizmo.DragStart();
            Assert.That(mouse.MouseOwner, Is.SameAs(gizmo));
            gizmo.Translate(new Vector3(0.5f, 0, 0));
            gizmo.Cancel();
            gizmo.Translate(new Vector3(0.5f, 0, 0)); // the rest of the held drag is ignored
            gizmo.DragEnd();

            Assert.Multiple(() =>
            {
                AssertSamePosition(WorldPosition(editor, Bone(editor)), before, "the bone is back");
                Assert.That(editor.SelectedBone?.BoneName, Is.EqualTo(BoneName), "and still selected");
                Assert.That(editor.CanUndo, Is.False);
                Assert.That(editor.HasUnsavedChanges, Is.False);
                Assert.That(mouse.MouseOwner, Is.Null);
            });
        }

        [Test]
        public void GizmoDrag_MovesTheBone()
        {
            var editor = Open();
            var gizmo = ConnectGizmo(editor, new TestMouse());
            var before = WorldPosition(editor, Bone(editor));

            gizmo.DragStart();
            gizmo.Translate(new Vector3(0.5f, 0, 0));
            gizmo.DragEnd();

            AssertSamePosition(WorldPosition(editor, Bone(editor)), before + new Vector3(0.5f, 0, 0), "the bone moved");
            Assert.That(editor.CanUndo, Is.True);
        }

        [Test]
        public void GizmoDrag_InSelectModeOrWithNoBone_DoesNothing()
        {
            var editor = Open();
            var mouse = new TestMouse();
            var gizmo = ConnectGizmo(editor, mouse);
            gizmo.Tool = BoneEditTool.Select;

            gizmo.DragStart();
            Assert.That(mouse.MouseOwner, Is.Null, "select mode has no handles to drag");

            gizmo.Tool = BoneEditTool.Move;
            editor.SelectedBone = null;
            gizmo.DragStart();
            Assert.That(mouse.MouseOwner, Is.Null, "no bone, nothing to drag");
            Assert.That(editor.CanUndo, Is.False);
        }

        [Test]
        public void ShowBoneAxes_IsOnTheSkeletonNode()
        {
            var editor = Open();
            var node = editor.SceneObjects[0].Data.SkeletonSceneNode;
            Assert.That(node.ShowSelectedBoneAxes, Is.True, "on by default");

            editor.ShowSelectedBoneAxes = false;
            Assert.That(node.ShowSelectedBoneAxes, Is.False);
        }
    }
}
