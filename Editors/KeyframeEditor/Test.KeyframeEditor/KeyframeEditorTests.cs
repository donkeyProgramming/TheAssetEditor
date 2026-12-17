using Editors.KeyframeEditor;
using Editors.KeyframeEditor.Commands;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.AnimationPlayer;
using GameWorld.Core.Commands.Bone;
using GameWorld.Core.Commands.Bone.Clipboard;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Test.TestingUtility.Shared;
using static Test.TestingUtility.Shared.VanillaRiders;

namespace Test.KeyframeEditor
{
    public class KeyframeEditorTests
    {
        const string RiderAnimation = @"animations\battle\humanoid01\rider\horse01\spear_and_shield\stand\hu1_hr1_sps_rider1_stand_01.anim";
        const string IdleAnimation = @"animations\battle\humanoid01\rider\horse01\spear_and_shield\stand\hu1_hr1_sps_rider1_stand_idle_01.anim";

        // The runners this test started, disposed once it ends
        readonly List<AssetEditorTestRunner> _runners = [];

        [TearDown]
        public void DisposeRunners()
        {
            foreach (var runner in _runners)
                runner.Dispose();
            _runners.Clear();
        }

        // The Keyframe Editor on the vanilla rider mesh, playing the rider animation unless withAnimation is false
        (AssetEditorTestRunner Runner, AnimationKeyframeEditorViewModel Editor, SceneObjectEditor SceneObjectEditor) OpenOnRider(bool withAnimation = true)
        {
            var runner = VanillaRiders.Load(new KeyframeEditorPlugin());
            _runners.Add(runner);
            var editor = (AnimationKeyframeEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(KeyframeEditorPlugin.KeyframeEditor);
            var clipboard = "";
            editor.ReadClipboard = () => clipboard;
            editor.WriteClipboard = x => clipboard = x;
            var sceneObjectEditor = runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
            sceneObjectEditor.SetMesh(editor.Rider, runner.PackFileService.FindFile(RiderMesh)!);
            if (withAnimation)
                sceneObjectEditor.SetAnimation(editor.Rider, RiderAnimation);
            return (runner, editor, sceneObjectEditor);
        }

        // As OpenOnRider, with the controls under the viewport turned on
        (AnimationKeyframeEditorViewModel Editor, SceneObject Rider, AnimationPlayerViewModel Controls) Open()
        {
            var (runner, editor, _) = OpenOnRider();
            var controls = runner.GetRequiredServiceInCurrentEditorScope<AnimationPlayerViewModel>();
            controls.IsEnabled.Value = true;
            return (editor, editor.Rider, controls);
        }

        [Test]
        public void TheControlsUnderTheViewportStepAndWrap()
        {
            var (_, rider, controls) = Open();
            var last = rider.Player.FrameCount() - 1;
            Assert.That(controls.PlayerItems.Select(x => x.SlotName.Value), Is.EqualTo(new[] { "Model" }), "no mount row until a mount is asked for");

            controls.SetAnimationFirstFrame();
            controls.SetAnimationPrivFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(last), "Prev on the first frame goes to the last");

            rider.Player.CurrentFrame = last - 1;
            controls.SetAnimationNextFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(last), "Next onto the last frame stays there");
            Assert.That(rider.Player.IsPlaying, Is.False);

            controls.SetAnimationNextFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(0), "Next on the last frame goes to the first");

            controls.LoopAnimation.Value = true;
            controls.SetAnimationLastFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(last));
            Assert.That(controls.LoopAnimation.Value, Is.True, "Last leaves Loop alone");
        }

        [Test]
        public void ShowsTheFrameAndEditsIt()
        {
            var (editor, rider, controls) = Open();
            var frames = rider.AnimationClip.DynamicFrames.Count;
            Assert.That(editor.CurrentFrameNumber.Value, Is.EqualTo("0"));
            Assert.That(editor.TotalFrameNumber.Value, Is.EqualTo(frames.ToString()));

            rider.Player.CurrentFrame = 2;
            editor.DuplicateFrame();
            Assert.That(rider.AnimationClip.DynamicFrames, Has.Count.EqualTo(frames + 1));
            Assert.That(rider.AnimationClip.DynamicFrames[3].Position, Is.EqualTo(rider.AnimationClip.DynamicFrames[2].Position));
            editor.Undo();
            Assert.That(rider.AnimationClip.DynamicFrames, Has.Count.EqualTo(frames));

            // Copy frame 0's pose onto frame 30, then step on with the controls
            rider.Player.CurrentFrame = 0;
            editor.Copy();
            rider.Player.CurrentFrame = 30;
            editor.Paste();
            Assert.That(rider.AnimationClip.DynamicFrames[30].Rotation, Is.EqualTo(rider.AnimationClip.DynamicFrames[0].Rotation));
            Assert.That(editor.HasUnsavedChanges, Is.True);
            controls.SetAnimationNextFrame();
            Assert.That(editor.CurrentFrameNumber.Value, Is.EqualTo("31"));
        }

        [Test]
        public void PasteGivesTheFrameAsItWasCopied()
        {
            var (editor, rider, _) = Open();
            var copied = rider.AnimationClip.DynamicFrames[0].Clone();
            rider.Player.CurrentFrame = 0;
            editor.Copy();
            rider.AnimationClip.DynamicFrames[0] = rider.AnimationClip.DynamicFrames[20].Clone();

            rider.Player.CurrentFrame = 30;
            editor.Paste();

            Assert.That(rider.AnimationClip.DynamicFrames[30].Rotation, Is.EqualTo(copied.Rotation));
            Assert.That(rider.AnimationClip.DynamicFrames[30].Position, Is.EqualTo(copied.Position));
        }

        [Test]
        public void CopyingAFrameStepsToTheNextWhenAskedTo()
        {
            var (editor, rider, _) = Open();
            rider.Player.CurrentFrame = 3;
            editor.Copy();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(3));

            editor.IncrementFrameAfterCopyOperation.Value = true;
            editor.Copy();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(4));
            editor.Paste();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(5));
            Assert.That(rider.AnimationClip.DynamicFrames[4].Rotation, Is.EqualTo(rider.AnimationClip.DynamicFrames[3].Rotation));
        }

        [Test]
        public void TheEditMenuItemsPasteIntoBonesAndNeedAnAnimation()
        {
            var (_, empty, _) = OpenOnRider(withAnimation: false);
            Assert.That((empty.CanCopy, empty.CanPaste), Is.EqualTo((false, false)));
            Assert.That(empty.EditMenuItems.Select(x => x.Command.CanExecute(null)), Is.All.False);

            var (editor, rider, _) = Open();
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((true, true)));
            Assert.That(editor.EditMenuItems.Select(x => x.LanguageKey), Is.EqualTo(new[] { "MenuBar.Edit.PasteIntoSelectedBones", "MenuBar.Edit.PasteLastEditedBones" }));
            Assert.That(editor.EditMenuItems.Select(x => x.Command.CanExecute(null)), Is.All.True);

            const int bone = 7;
            rider.Player.CurrentFrame = 0;
            editor.Copy();
            rider.Player.CurrentFrame = 30;
            var before = rider.AnimationClip.DynamicFrames[30].Clone();
            editor.EnterSelectMode();
            editor.CommandFactory.CreateWithBuilder<BoneSelectionCommand>().Configure(x => x.Configure([bone], false, false)).BuildAndExecute();
            editor.EditMenuItems[0].Command.Execute(null);

            var after = rider.AnimationClip.DynamicFrames[30];
            Assert.That(after.Rotation[bone], Is.EqualTo(rider.AnimationClip.DynamicFrames[0].Rotation[bone]));
            Assert.That(after.Rotation.Where((_, i) => i != bone), Is.EqualTo(before.Rotation.Where((_, i) => i != bone)));
        }

        [Test]
        public void PastingOneOfSeveralFramesChangesOnlyOne()
        {
            var (_, editor, _) = OpenOnRider();
            var clip = editor.Rider.AnimationClip;
            var skeleton = editor.Rider.Skeleton;
            const int bone = 7;
            var several = AnimationClipboardCreator.CreateFrameClipboard(skeleton, clip, 0, clip.DynamicFrames.Count);
            foreach (var frame in clip.DynamicFrames)
                frame.Rotation[bone] = new Quaternion(0, 1, 0, 0);
            var last = clip.DynamicFrames.Count - 1;

            foreach (var target in new[] { 10, last })
            {
                Action[] pastes =
                [
                    () => editor.CommandFactory.CreateWithBuilder<PasteWholeInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(skeleton, several, clip, target, 1, true, true, true)).BuildAndExecute(),
                    () => editor.CommandFactory.CreateWithBuilder<PasteIntoSelectedBonesInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(skeleton, several, clip, target, 1, [bone], true, true, true)).BuildAndExecute(),
                ];
                foreach (var paste in pastes)
                {
                    paste();
                    var changed = Enumerable.Range(0, clip.DynamicFrames.Count).Where(x => clip.DynamicFrames[x].Rotation[bone] != new Quaternion(0, 1, 0, 0));
                    Assert.That(changed, Is.EqualTo(new[] { target }));
                    editor.Undo();
                }
            }
        }

        [Test]
        public void ThePasteLengthOfThisAnimationIsAllOfItsFrames()
        {
            var (_, editor, _) = OpenOnRider();
            editor.SetFrameLengthMax();
            Assert.That(editor.FrameNrLength, Is.EqualTo(editor.Rider.AnimationClip.DynamicFrames.Count.ToString()));
        }

        [Test]
        public void UndoIsAvailableOnceThereIsAnEditAndRedoNeverIs()
        {
            var (editor, rider, _) = Open();
            var frames = rider.AnimationClip.DynamicFrames.Count;
            while (editor.CanUndo)
                editor.Undo();
            Assert.That(editor.UndoCommand!.CanExecute(null), Is.False);

            editor.DuplicateFrame();
            Assert.That(editor.UndoCommand.CanExecute(null), Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(rider.AnimationClip.DynamicFrames, Has.Count.EqualTo(frames));
            Assert.That((editor.CanUndo, editor.CanRedo), Is.EqualTo((false, false)));
        }

        [Test]
        public void UndoingAfterASaveIsAnUnsavedChange()
        {
            var (runner, editor, _) = OpenOnRider();
            runner.CreateOutputPack();
            editor.DuplicateFrame();
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.Undo();

            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void UndoingBackToTheSaveIsNotAnUnsavedChange()
        {
            var (runner, editor, _) = OpenOnRider();
            runner.CreateOutputPack();
            editor.DuplicateFrame();
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False, "as it was loaded");

            editor.DuplicateFrame();
            Assert.That(editor.Save(), Is.True);
            editor.DuplicateFrame();
            Assert.That(editor.HasUnsavedChanges, Is.True);
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False, "as it was saved");
        }

        [Test]
        public void ChangingTheDurationCanBeUndone()
        {
            var (_, editor, _) = OpenOnRider();
            var loaded = editor.Rider.AnimationClip.PlayTimeInSec;
            var loadedText = editor.FramesDurationInSeconds;

            editor.ResetDuration();
            Assert.That(editor.HasUnsavedChanges, Is.False, "it has that duration already");

            editor.FramesDurationInSeconds = "2";
            editor.ApplyDuration();
            Assert.That(editor.Rider.AnimationClip.PlayTimeInSec, Is.EqualTo(2).Within(0.001f));
            editor.ResetDuration();
            Assert.That(editor.Rider.AnimationClip.PlayTimeInSec, Is.EqualTo(loaded).Within(0.001f));
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.Undo();
            Assert.That(editor.Rider.AnimationClip.PlayTimeInSec, Is.EqualTo(2).Within(0.001f));
            Assert.That(float.Parse(editor.FramesDurationInSeconds), Is.EqualTo(2).Within(0.001f));
            editor.Undo();
            Assert.That(editor.Rider.AnimationClip.PlayTimeInSec, Is.EqualTo(loaded).Within(0.001f));
            Assert.That(float.Parse(editor.FramesDurationInSeconds), Is.EqualTo(float.Parse(loadedText)).Within(0.001f));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void SavingGoesToTheAnimationsPathWithoutAsking()
        {
            var (runner, editor, _) = OpenOnRider();
            var project = runner.CreateOutputPack();
            Assert.That(editor.DisplayName, Is.EqualTo("hu1_hr1_sps_rider1_stand_01.anim"));

            foreach (var save in new[] { "first", "second" })
            {
                editor.DuplicateFrame();
                Assert.That(editor.Save(), Is.True, save);
                Assert.That(editor.OpenFiles, Is.EqualTo(new[] { runner.PackFileService.FindFile(RiderAnimation, project) }), save);
            }

            runner.PackFileDialogs.Verify(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()), Times.Never);
            runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void TheTabFollowsSaveAsAndARename()
        {
            var (runner, editor, _) = OpenOnRider();
            var project = runner.CreateOutputPack();
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, @"animations\mine.anim"));

            editor.DuplicateFrame();
            Assert.That(editor.CanSaveAs, Is.True);
            Assert.That(editor.SaveAs(), Is.True);
            var copy = runner.PackFileService.FindFile(@"animations\mine.anim", project)!;
            Assert.That(editor.DisplayName, Is.EqualTo("mine.anim"));
            Assert.That(editor.SceneObjects[0].FragAndSlotSelection.AnimationFileName, Does.EndWith(@"animations\mine.anim"));
            Assert.That(editor.SceneObjects[0].SubHeaderName, Does.EndWith(@"animations\mine.anim"));

            runner.PackFileService.RenameFile(project, copy, "renamed.anim");
            Assert.That(editor.DisplayName, Is.EqualTo("renamed.anim"));

            var savedBytes = copy.DataSource.ReadData();
            editor.DuplicateFrame();
            Assert.That(editor.Save(), Is.True);
            Assert.That(copy.DataSource.ReadData(), Is.Not.EqualTo(savedBytes), "Save writes the new file");
            Assert.That(runner.PackFileService.FindFile(@"animations\mine.anim", project), Is.Null);
            Assert.That(runner.PackFileService.FindFile(RiderAnimation, project), Is.Null, "and not the one it was made from");
        }

        [Test]
        public void SavingReloadsAnotherTabWithTheAnimation()
        {
            var (runner, first, _) = OpenOnRider();
            runner.CreateOutputPack();
            first.DuplicateFrame();
            Assert.That(first.Save(), Is.True);
            var frames = first.Rider.AnimationClip.DynamicFrames.Count;

            var second = (AnimationKeyframeEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(KeyframeEditorPlugin.KeyframeEditor);
            var sceneObjectEditor = runner.ServiceProvider.GetRequiredService<IScopeRepository>().GetRequiredService<SceneObjectEditor>(second);
            sceneObjectEditor.SetMesh(second.Rider, runner.PackFileService.FindFile(RiderMesh)!);
            sceneObjectEditor.SetAnimation(second.Rider, RiderAnimation);
            second.DuplicateFrame();
            Assert.That(runner.ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<EditorSaveService>().Save(second), Is.True);

            Assert.That(first.Rider.AnimationClip.DynamicFrames, Has.Count.EqualTo(frames + 1));
            Assert.That(first.HasUnsavedChanges, Is.False);
            Assert.That(first.Rider.ModelNode, Is.Not.Null, "it keeps its model");
        }

        [Test]
        public void SavingTheGamesVersionAsksBeforeItOverwritesTheProjects()
        {
            var (runner, editor, _) = OpenOnRider();
            var project = runner.CreateOutputPack();
            var game = editor.Rider.AnimationFile!;
            var projectsCopy = new PackFile(game.Name, new MemorySource(game.DataSource.ReadData()));
            runner.PackFileService.AddFilesToPack(project, [new NewPackFileEntry(System.IO.Path.GetDirectoryName(RiderAnimation)!, projectsCopy)]);
            var bytes = projectsCopy.DataSource.ReadData();
            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);

            editor.DuplicateFrame();
            runner.Dialogs.Invocations.Clear();
            Assert.That(runner.ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<EditorSaveService>().Save(editor), Is.False);

            runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(projectsCopy.DataSource.ReadData(), Is.EqualTo(bytes));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        // The tab's name turns red through this
        [Test]
        public void TheTabHearsAboutUnsavedChanges()
        {
            var (runner, editor, _) = OpenOnRider();
            runner.CreateOutputPack();
            var heard = new List<bool>();
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ISaveEditor.HasUnsavedChanges))
                    heard.Add(editor.HasUnsavedChanges);
            };

            editor.DuplicateFrame();
            Assert.That(heard, Is.EqualTo(new[] { true }));

            Assert.That(editor.Save(), Is.True);
            Assert.That(heard, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void SelectingBonesIsNotAnUnsavedChange()
        {
            var (editor, _, _) = Open();
            Assert.That(editor, Is.InstanceOf<ISaveEditor>(), "closing only asks about unsaved changes in an ISaveEditor");

            editor.EnterSelectMode();
            editor.CommandFactory.CreateWithBuilder<BoneSelectionCommand>().Configure(x => x.Configure([7], false, false)).BuildAndExecute();
            Assert.That(((ISaveEditor)editor).HasUnsavedChanges, Is.False);
        }

        [Test]
        public void EditingFramesIsAnUnsavedChange()
        {
            var edits = new Dictionary<string, Action<AnimationKeyframeEditorViewModel>>
            {
                ["Duplicate frame"] = x =>
                {
                    x.Rider.Player.CurrentFrame = 2;
                    x.DuplicateFrame();
                },
                ["Apply to current frame"] = x =>
                {
                    x.Rider.Player.CurrentFrame = 0;
                    x.SelectFrameAInterpolation();
                    x.Rider.Player.CurrentFrame = 10;
                    x.SelectFrameBInterpolation();
                    x.Rider.Player.CurrentFrame = 5;
                    x.InterpolationValue = 0.5f;
                    x.ApplyInterpolationOnCurrentFrame();
                },
            };

            foreach (var (name, edit) in edits)
            {
                var (editor, _, _) = Open();
                edit(editor);
                Assert.That(((ISaveEditor)editor).HasUnsavedChanges, Is.True, name);
            }
        }

        [Test]
        public void TheMountOnlyShowsUpWhenAskedFor()
        {
            var (editor, rider, controls) = Open();
            Assert.That(editor.WithMount, Is.False);
            Assert.That(editor.SceneObjects.Select(x => x.HeaderName), Is.EqualTo(new[] { "Model:" }));

            editor.Pause();
            rider.Player.CurrentFrame = 5;
            editor.WithMount = true;
            Assert.That(editor.SceneObjects.Select(x => x.HeaderName), Is.EqualTo(new[] { "Rider:", "Mount:" }));
            Assert.That(controls.PlayerItems.Select(x => x.SlotName.Value), Is.EqualTo(new[] { "Rider", "Mount" }));
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(5), "showing the mount leaves a paused rider where it was");
            Assert.That(rider.Player.IsPlaying, Is.False);
            Assert.That(editor.Mount.ShowMesh.Value, Is.True);

            controls.SetAnimationNextFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(6));

            editor.WithMount = false;
            Assert.That(editor.SceneObjects.Select(x => x.HeaderName), Is.EqualTo(new[] { "Model:" }));
            Assert.That(controls.PlayerItems.Select(x => x.SlotName.Value), Is.EqualTo(new[] { "Model" }));
            Assert.That(controls.SelectedMainAnimation.Asset, Is.SameAs(rider));
            Assert.That(editor.Mount.ShowMesh.Value, Is.False);

            controls.SetAnimationNextFrame();
            Assert.That(rider.Player.CurrentFrame, Is.EqualTo(7), "the controls still step the model on its own");
        }

        [Test]
        public void LoadingAMountAnimationLeavesTheRiderEditAlone()
        {
            var (runner, editor, sceneObjectEditor) = OpenOnRider();
            var riderDuration = editor.Rider.AnimationClip.PlayTimeInSec;

            editor.FramesDurationInSeconds = "2";
            editor.ApplyDuration();
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.WithMount = true;
            sceneObjectEditor.SetMesh(editor.Mount, runner.PackFileService.FindFile(MountMesh)!);
            var mountAnimation = Set(runner.PackFileService, MountSet).Entries.First(x => x.SlotName == "RUN_1").AnimationFile;
            sceneObjectEditor.SetAnimation(editor.Mount, mountAnimation);
            Assert.That(editor.Mount.AnimationClip.PlayTimeInSec, Is.Not.EqualTo(riderDuration).Within(0.01f), "precondition: the two durations tell the clips apart");

            Assert.That(editor.HasUnsavedChanges, Is.True, "the rider's edit is still unsaved");
            Assert.That(editor.FramesDurationInSeconds, Is.EqualTo("2"));
            editor.ResetDuration();
            Assert.That(editor.Rider.AnimationClip.PlayTimeInSec, Is.EqualTo(riderDuration), "Reset goes back to the rider's own duration");
        }

        [Test]
        public void BrowsingToAMeshWithAnotherSkeletonAsksBeforeDroppingTheEdits()
        {
            var (runner, editor, sceneObjectEditor) = OpenOnRider();
            var rider = editor.Rider;
            rider.Player.CurrentFrame = 2;
            editor.DuplicateFrame();
            var clip = rider.AnimationClip;
            var skeleton = rider.SkeletonName.Value;

            // The editor's own hook asks with a message box; answer it here instead
            var asked = 0;
            var answer = false;
            rider.ConfirmAnimationReplace = (_, _) => { asked++; return answer; };

            sceneObjectEditor.SetMesh(rider, runner.PackFileService.FindFile(MountMesh)!, askBeforeDroppingAnimation: true);
            Assert.That(asked, Is.EqualTo(1), "the horse has another skeleton, so it asks");
            Assert.That(rider.AnimationClip, Is.SameAs(clip), "No keeps the edited clip");
            Assert.That(rider.SkeletonName.Value, Is.EqualTo(skeleton));
            Assert.That(rider.MeshName.Value, Is.EqualTo(System.IO.Path.GetFileName(RiderMesh)), "No keeps the mesh too");
            Assert.That(editor.HasUnsavedChanges, Is.True);

            sceneObjectEditor.SetMesh(rider, runner.PackFileService.FindFile(RiderMesh)!, askBeforeDroppingAnimation: true);
            Assert.That(asked, Is.EqualTo(1), "the same skeleton keeps the clip, so there's nothing to ask");
            Assert.That(rider.AnimationClip, Is.SameAs(clip));

            answer = true;
            sceneObjectEditor.SetMesh(rider, runner.PackFileService.FindFile(MountMesh)!, askBeforeDroppingAnimation: true);
            Assert.That(asked, Is.EqualTo(2));
            Assert.That(rider.AnimationClip, Is.Null, "Yes loads the mesh and drops the clip");
            Assert.That(rider.SkeletonName.Value, Is.Not.EqualTo(skeleton));
            Assert.That(editor.HasUnsavedChanges, Is.False, "nothing is left to save");
            Assert.That(editor.HasAnimation.Value, Is.False);
            Assert.That(editor.DisplayName, Is.EqualTo("Keyframe Editor"));
        }

        // Calls the selection component's click handler at a pixel, as a left click there does
        static void Click(AssetEditorTestRunner runner, Vector2 pixel, bool shift = false, bool ctrl = false)
        {
            var selection = runner.GetRequiredServiceInCurrentEditorScope<SelectionComponent>();
            selection.SelectFromPoint(pixel, shift, ctrl);
        }

        [Test]
        public void ClickingNearAJointSelectsItsBoneAndTheLabelNamesIt()
        {
            var (runner, editor, sceneObjectEditor) = OpenOnRider();
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo("bone selection is off, click Select bones"));

            var controls = runner.GetRequiredServiceInCurrentEditorScope<AnimationPlayerViewModel>();
            Assert.That(controls.IsEnabled.Value, Is.False, "precondition: the controls under the viewport start off");
            editor.EnterSelectMode();
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo("no bones"));
            Assert.That(controls.IsEnabled.Value, Is.True, "Select bones turns them on: there are no joints to pick without a frame");
            Assert.That(editor.Rider.Player.IsPlaying, Is.False);
            var state = editor.SelectionManager.GetState<BoneSelectionState>()!;
            var mesh = (Rmv2MeshNode)state.RenderObject;

            // Each joint's pixel, as the viewport draws it
            var camera = runner.GetRequiredServiceInCurrentEditorScope<ArcBallCamera>();
            // The test device is 20 x 20 pixels; give it a window's worth
            var device = runner.GetRequiredServiceInCurrentEditorScope<IDeviceResolver>().Device;
            device.Viewport = new Microsoft.Xna.Framework.Graphics.Viewport(0, 0, 1200, 800);
            var viewport = device.Viewport;
            var viewProjection = camera.ViewMatrix * camera.ProjectionMatrix;
            mesh.AnimationPlayer.Refresh(); // the game loop does this every tick
            var frame = mesh.AnimationPlayer.GetCurrentAnimationFrame();
            Vector2 Pixel(int bone)
            {
                var world = Vector3.Transform(frame.GetSkeletonAnimatedWorld(state.Skeleton, bone).Translation, mesh.RenderMatrix);
                var clip = Vector4.Transform(new Vector4(world, 1), viewProjection);
                return new Vector2((clip.X / clip.W + 1) * 0.5f * viewport.Width, (1 - clip.Y / clip.W) * 0.5f * viewport.Height);
            }
            var bones = Enumerable.Range(1, state.Skeleton.BoneCount - 1).ToList();
            var top = bones.MinBy(x => Pixel(x).Y);
            var bottom = bones.MaxBy(x => Pixel(x).Y);
            Assert.That(Pixel(bottom).Y - Pixel(top).Y, Is.GreaterThan(100), "precondition: the joints are far apart on screen");

            Click(runner, Pixel(top));
            Assert.That(state.SelectedBones, Has.Count.EqualTo(1));
            Assert.That(Vector2.Distance(Pixel(state.SelectedBones[0]), Pixel(top)), Is.LessThan(1), "the bone at the clicked joint");
            var topName = state.Skeleton.BoneNames[state.SelectedBones[0]];
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo(topName));

            Click(runner, Pixel(bottom), shift: true);
            Assert.That(state.SelectedBones, Has.Count.EqualTo(2), "Shift adds");
            Assert.That(editor.SelectedBonesText.Value, Does.StartWith(topName + ", ").Or.EndWith(", " + topName));

            Click(runner, Pixel(bottom), ctrl: true);
            Assert.That(state.SelectedBones, Has.Count.EqualTo(1), "Ctrl removes");

            Click(runner, Pixel(top) + new Vector2(0, -200));
            Assert.That(editor.SelectionManager.GetState(), Is.SameAs(state), "a click on nothing stays in bone mode");
            Assert.That(state.SelectedBones, Is.Empty, "and clears the bones");
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo("no bones"));

            Click(runner, Pixel(top));
            editor.Undo();
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo("no bones"), "the label follows undo");
        }

        [Test]
        public void MovingABoneWorksAfterSelectBonesIsClickedAgain()
        {
            var (_, editor, sceneObjectEditor) = OpenOnRider();

            // The first Select bones, then back out of bone mode, then a second one: a new selection state
            editor.EnterSelectMode();
            var first = editor.SelectionManager.GetState<BoneSelectionState>();
            editor.Undo();
            editor.Undo();
            Assert.That(editor.SelectionManager.GetState().Mode, Is.EqualTo(GeometrySelectionMode.Object), "precondition: undo left bone mode");
            editor.EnterSelectMode();
            var state = editor.SelectionManager.GetState<BoneSelectionState>()!;
            Assert.That(state, Is.Not.SameAs(first), "precondition: a new bone selection state");

            const int bone = 7;
            editor.CommandFactory.CreateWithBuilder<BoneSelectionCommand>().Configure(x => x.Configure([bone], false, false)).BuildAndExecute();
            var before = editor.Rider.AnimationClip.DynamicFrames[state.CurrentFrame].Rotation[bone];
            ((Rmv2MeshNode)state.RenderObject).AnimationPlayer.Refresh(); // the game loop does this every tick

            // What the gizmo does on a rotate and a move
            foreach (var (mode, transform) in new[] { (GizmoMode.Rotate, Microsoft.Xna.Framework.Matrix.CreateRotationY(0.3f)), (GizmoMode.Translate, Microsoft.Xna.Framework.Matrix.CreateTranslation(0.1f, 0, 0)) })
            {
                var command = editor.CommandFactory.CreateWithBuilder<TransformBoneCommand>().Configure(x => x.Configure(state.SelectedBones, state)).Build();
                // The gizmo sends a stream of transforms; the first only sets where the drag starts
                Assert.DoesNotThrow(() => command.ApplyTransformation(Microsoft.Xna.Framework.Matrix.CreateTranslation(0.001f, 0, 0), mode), mode.ToString());
                Assert.DoesNotThrow(() => command.ApplyTransformation(transform, mode), mode.ToString());
            }

            Assert.That(editor.Rider.AnimationClip.DynamicFrames[state.CurrentFrame].Rotation[bone], Is.Not.EqualTo(before));
            Assert.That(editor.GetModifiedBones(), Does.Contain(bone), "the editor heard about the edit");
        }

        // Needs no game files
        [Test]
        public void EditingWithoutAnAnimationSaysSo()
        {
            var runner = new AssetEditorTestRunner([new KeyframeEditorPlugin()]);
            _runners.Add(runner);
            var editor = (AnimationKeyframeEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(KeyframeEditorPlugin.KeyframeEditor);

            Action[] actions = [editor.DuplicateFrame, editor.Copy, editor.Paste, editor.SelectFrameAInterpolation];
            foreach (var action in actions)
            {
                runner.Dialogs.Invocations.Clear();
                action();
                runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once, action.Method.Name);
            }

            runner.Dialogs.Invocations.Clear();
            Assert.That(editor.Save(), Is.False, "nothing was saved");
            runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once, nameof(editor.Save));
        }

        [Test]
        public void EditingIsGreyedOutUntilThereIsAnAnimation()
        {
            var (_, editor, sceneObjectEditor) = OpenOnRider(withAnimation: false);
            Assert.That(editor.HasAnimation.Value, Is.False);

            editor.EnterSelectMode();
            Assert.That(editor.SelectionManager.GetState().Mode, Is.EqualTo(GeometrySelectionMode.Object), "Select bones does nothing without an animation");

            sceneObjectEditor.SetAnimation(editor.Rider, RiderAnimation);
            Assert.That(editor.HasAnimation.Value, Is.True);
            editor.EnterSelectMode();
            editor.CommandFactory.CreateWithBuilder<BoneSelectionCommand>().Configure(x => x.Configure([7], false, false)).BuildAndExecute();

            // Another animation while selecting bones: the selection moves to it
            sceneObjectEditor.SetAnimation(editor.Rider, IdleAnimation);
            var state = editor.SelectionManager.GetState<BoneSelectionState>()!;
            Assert.That(state.CurrentAnimation, Is.SameAs(editor.Rider.AnimationClip));
            Assert.That(state.SelectedBones, Is.Empty);
            Assert.That(editor.SelectedBonesText.Value, Is.EqualTo("no bones"));
        }
    }
}
