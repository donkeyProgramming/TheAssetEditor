using AnimationEditor.MountAnimationCreator;
using AnimationEditor.MountAnimationCreator.Services;
using Editors.RiderAnimationEditor;
using Editors.RiderAnimationEditor.Services;
using Editors.Shared.Core.Common;
using GameWorld.Core.Animation;
using GameWorld.Core.Commands.Bone.Clipboard;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Moq;
using Newtonsoft.Json;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes.Wh3;
using Test.TestingUtility.Shared;
using static Test.TestingUtility.Shared.VanillaRiders;

namespace Test.RiderAnimationEditor
{
    public class RiderAnimationEditorTests
    {
        record OpenedEditor(AssetEditorTestRunner Runner, IPackFileContainer Output, MountAnimationCreatorViewModel Editor, SceneObject Rider, SceneObject Mount) : IDisposable
        {
            public void Dispose() => Runner.Dispose();
        }

        static OpenedEditor Open(string riderSet)
        {
            var runner = VanillaRiders.Load(new RiderAnimationEditorPlugin());
            var output = runner.CreateOutputPack();
            var editor = (MountAnimationCreatorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(RiderAnimationEditorPlugin.MountToolEditor);
            var sceneObjectEditor = runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
            var rider = editor.GetSceneObjectFromId(MountToolIds.Rider)!.Data;
            var mount = editor.GetSceneObjectFromId(MountToolIds.Mount)!.Data;
            sceneObjectEditor.SetMesh(rider, runner.PackFileService.FindFile(RiderMesh)!);
            sceneObjectEditor.SetMesh(mount, runner.PackFileService.FindFile(MountMesh)!);

            var sets = editor.Sets;
            sets.Mount.FragmentList.SelectedItem = sets.Mount.FragmentList.PossibleValues.First(x => x.Name == MountSet);
            sets.Rider.FragmentList.SelectedItem = sets.Rider.FragmentList.PossibleValues.First(x => x.Name == riderSet);
            return new OpenedEditor(runner, output, editor, rider, mount);
        }

        static void PickMountSlot(OpenedEditor opened, string slot)
        {
            var sets = opened.Editor.Sets;
            sets.Mount.FragmentSlotList.SelectedItem = sets.Mount.FragmentSlotList.PossibleValues.First(x => x.SlotName == slot);
            Assert.That(sets.Rider.FragmentSlotList.SelectedItem?.SlotName, Is.EqualTo("RIDER_" + slot), "the matching rider slot is picked with it");
        }

        static RiderAttachmentConverter Converter(OpenedEditor opened)
        {
            var tech = Skeleton(opened.Runner.PackFileService, TechSkeleton);
            return new RiderAttachmentConverter(opened.Rider.Skeleton, opened.Mount.Skeleton, opened.Mount.AnimationClip, tech, tech.GetBoneIndexByName(AttachBone));
        }

        static AnimationBinWh3 SavedSet(OpenedEditor opened, string name)
        {
            var file = opened.Output.SearchFiles(null, null).Single(x => string.Equals(x.Path, RiderSetBatchService.AnimPackPath(name), StringComparison.OrdinalIgnoreCase)).File;
            var animPack = AnimationPackSerializer.Load(file.DataSource.ReadDataAsChunk(), opened.Runner.PackFileService.GetFullPath(file));
            return (AnimationBinWh3)animPack.GetGenericAnimationSets().Single();
        }

        static List<string> SavedFiles(OpenedEditor opened) => opened.Output.SearchFiles(null, null).Select(x => x.Path).ToList();

        // Picks the mount vertex nearest the saddle, the way the viewport's vertex selection does
        static int PickSaddleVertex(OpenedEditor opened)
        {
            var mesh = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(opened.Mount.ModelNode).First();
            var saddle = new Vector3(0, 1.64f, 0.6f);
            var vertex = Enumerable.Range(0, mesh.Geometry.VertexCount()).OrderBy(i => (mesh.Geometry.GetVertexById(i) - saddle).LengthSquared()).First();
            var selection = opened.Runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>();
            var state = (VertexSelectionState)selection.CreateSelectionSate(GeometrySelectionMode.Vertex, mesh);
            state.ModifySelection([vertex], false);
            opened.Editor.SetMountVertex();
            return vertex;
        }

        [Test]
        public void AttachConversion_ConvertsTheRiderAndFollowsTheSlot()
        {
            using var opened = Open(AttachedSet);
            var converter = opened.Editor.AttachedRiders;
            opened.Editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachConversionTab;

            Assert.That(converter.CanConvert.Value, Is.False);
            Assert.That(converter.ConvertStatus.Value, Is.Not.Empty, "says what's missing");

            opened.Editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            Assert.That(opened.Editor.AttachPoint.AttachBones, Is.EqualTo(new[] { AttachBone }));
            Assert.That(opened.Editor.AttachPoint.SelectedAttachBone.Value, Is.EqualTo(AttachBone));
            PickMountSlot(opened, "RUN_1");
            Assert.That(converter.CanConvert.Value, Is.True);
            Assert.That(converter.ConvertStatus.Value, Is.Empty);

            // Kislev is attached: to synchronized, previewed in place
            var preview = opened.Editor.Preview;
            converter.ConvertRiderToSynchronized();
            Assert.That(preview.AnimationClip.DynamicFrames[7].Position, Is.EqualTo(Converter(opened).ToSynchronized(opened.Rider.AnimationClip).DynamicFrames[7].Position));
            preview.Player.CurrentFrame = 7;
            Assert.That(preview.Offset, Is.EqualTo(Matrix.Identity));

            // To attached: previewed on the attach bone, frame by frame, where the game puts it
            converter.ConvertRiderToAttached();
            foreach (var frame in new[] { 7, 3 })
            {
                preview.Player.CurrentFrame = frame;
                Assert.That(preview.Offset, Is.EqualTo(Converter(opened).AttachPointWorld(frame, preview.AnimationClip.DynamicFrames.Count)));
            }

            // Another slot is converted the same way
            PickMountSlot(opened, "WALK_1");
            Assert.That(preview.AnimationClip.DynamicFrames.Count, Is.EqualTo(opened.Rider.AnimationClip.DynamicFrames.Count));
            Assert.That(preview.AnimationClip.DynamicFrames[5].Rotation, Is.EqualTo(Converter(opened).ToAttached(opened.Rider.AnimationClip).DynamicFrames[5].Rotation));

            Assert.That(opened.Editor.HasUnsavedChanges, Is.True);
            Assert.That(opened.Editor.Save(), Is.True);
            Assert.That(opened.Editor.HasUnsavedChanges, Is.False);
            var saved = SavedFiles(opened).Single();
            Assert.That(saved, Does.EndWith("new_" + Path.GetFileName(opened.Rider.AnimationName.Value)));

            // The other tab takes the preview back
            opened.Editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.SynchronizedMountChangeTab;
            Assert.That(converter.SaveConvertedAnimation(), Is.False, "the conversion went with the preview");
            Assert.That(preview.Offset, Is.EqualTo(Matrix.Identity));
        }

        // Converts the picked rider set into "test_riders" and returns the log
        static ErrorList ConvertSet(OpenedEditor opened, bool toAttached)
        {
            var converter = opened.Editor.AttachedRiders;
            opened.Runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "test_riders"));
            ErrorList? log = null;
            opened.Runner.Dialogs.Setup(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.IsAny<ErrorList>(), It.IsAny<bool>())).Callback<string, ErrorList, bool>((_, l, _) => log = l);

            opened.Editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            Assert.That(converter.CanConvertSet.Value, Is.True);
            if (toAttached) converter.ConvertSetToAttached(); else converter.ConvertSetToSynchronized();
            Assert.That(log, Is.Not.Null, "no result log was shown");
            foreach (var line in log!.Errors)
                TestContext.Out.WriteLine($"{line.ErrorType} {line.ItemName}: {line.Description}");
            Assert.That(log.Errors.Where(x => x.IsError), Is.Empty);
            return log;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AttachConversion_ConvertsTheWholeSet(bool toAttached)
        {
            // Empire is synchronized and Kislev attached; each converts to the other
            using var opened = Open(toAttached ? SynchronizedSet : AttachedSet);
            Assert.That(opened.Editor.AttachedRiders.CanConvertSet.Value, Is.False, "no tech skeleton yet");
            ConvertSet(opened, toAttached);

            var pfs = opened.Runner.PackFileService;
            var original = (AnimationBinWh3)opened.Editor.Sets.Rider.FragmentList.SelectedItem!;
            var converted = SavedSet(opened, "test_riders");
            Assert.That(converted.Name, Is.EqualTo("test_riders"));
            Assert.That(converted.MountBin, Is.EqualTo(MountSet));
            Assert.That(converted.SkeletonName, Is.EqualTo(original.SkeletonName));
            Assert.That(converted.AnimationTableEntries.Select(x => (x.AnimationId, x.AnimationRefs.Count)), Is.EqualTo(original.AnimationTableEntries.Select(x => (x.AnimationId, x.AnimationRefs.Count))));

            var slots = ((IAnimationBinGenericFormat)converted).Entries;
            var originalSlots = ((IAnimationBinGenericFormat)original).Entries;
            var rider = Skeleton(pfs, @"animations\skeletons\humanoid01.anim");
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i].SlotName;
                var changed = slots[i].AnimationFile != originalSlots[i].AnimationFile;
                var shouldChange = slot is "RIDER_RUN_1" or "RIDER_STAND" or "RIDER_ATTACK_1";
                var shouldStay = !slot.StartsWith("RIDER_") || slot.StartsWith("RIDER_DEATH_") || slot == "RIDER_MOVING_ATTACK_1";
                if (shouldChange)
                {
                    Assert.That(changed, Is.True, slot);
                    Assert.That(slots[i].AnimationFile, Does.Contain("new_"), slot);
                    Assert.That(RiderAttachmentConverter.IsAttached(Clip(pfs, slots[i].AnimationFile, rider)), Is.EqualTo(toAttached), slot);
                }
                if (shouldStay)
                    Assert.That(changed, Is.False, slot);
                Assert.That(slots[i].MetaFile, Is.EqualTo(originalSlots[i].MetaFile), slot);
            }

            // The new set shows up in the set list, and the picked set stays picked
            Assert.That(opened.Editor.Sets.Rider.FragmentList.PossibleValues.Select(x => x.Name), Does.Contain("test_riders"));
            Assert.That(opened.Editor.Sets.Rider.FragmentList.SelectedItem?.Name, Is.EqualTo(original.Name));
        }

        // A rider animation shared by slots whose mount animations differ is converted once per mount animation.
        // With unique names off, those conversions must still go to separate files.
        [TestCase(true)]
        [TestCase(false)]
        public void AttachConversion_ConvertsTheWholeSet_WithoutUniqueNames_GivesEachMountAnimationItsOwnFile(bool toAttached)
        {
            using var opened = Open(toAttached ? SynchronizedSet : AttachedSet);
            opened.Editor.Output.EnsureUniqueFileName.Value = false;
            var log = ConvertSet(opened, toAttached);

            var saved = log.Errors.Where(x => x.Description.StartsWith("Saved ")).Select(x => x.Description[6..].Split(" (")[0]).ToList();
            Assert.That(saved, Is.Unique);
            Assert.That(saved, Has.Some.Contains("new_1_"), "a rider animation was converted against two mount animations");
            Assert.That(SavedFiles(opened).Count(x => x.EndsWith(".anim")), Is.EqualTo(saved.Count));
        }

        [Test]
        public void ReloadingTheSets_KeepsBothPickedSlots()
        {
            using var opened = Open(SynchronizedSet);
            PickMountSlot(opened, "RUN_1");
            var sets = opened.Editor.Sets;
            sets.Rider.FragmentSlotList.SelectedItem = sets.Rider.FragmentSlotList.PossibleValues.First(x => x.SlotName == "RIDER_WALK_1");
            var riderAnimation = opened.Rider.AnimationName.Value;

            // Saving an animpack reloads the set lists
            var riderBin = (AnimationBinWh3)sets.Rider.FragmentList.SelectedItem!;
            var animPack = new AnimationPackFileDatabase("test_reload");
            animPack.AddFile(new AnimationBinWh3("animations/database/battle/bin/test_reload.bin")
            {
                TableVersion = riderBin.TableVersion,
                TableSubVersion = riderBin.TableSubVersion,
                Name = "test_reload",
                MountBin = MountSet,
                Unknown = riderBin.Unknown,
                SkeletonName = riderBin.SkeletonName,
                LocomotionGraph = riderBin.LocomotionGraph,
                UnknownValue1 = riderBin.UnknownValue1,
            });
            var fileSaveService = (IFileSaveService)opened.Runner.ServiceProvider.GetService(typeof(IFileSaveService))!;
            fileSaveService.Save(RiderSetBatchService.AnimPackPath("test_reload"), AnimationPackSerializer.ConvertToBytes(animPack), false);

            Assert.That(sets.Rider.FragmentList.PossibleValues.Select(x => x.Name), Does.Contain("test_reload"), "the set lists were reloaded");
            Assert.That(sets.Mount.FragmentSlotList.SelectedItem?.SlotName, Is.EqualTo("RUN_1"));
            Assert.That(sets.Rider.FragmentSlotList.SelectedItem?.SlotName, Is.EqualTo("RIDER_WALK_1"));
            Assert.That(opened.Rider.AnimationName.Value, Is.EqualTo(riderAnimation));
        }

        [Test]
        public void AttachedMountChange_PreviewsTheRiderOnTheAttachBone()
        {
            using var opened = Open(AttachedSet);
            var tab = opened.Editor.AttachedMountChange;
            opened.Editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachedMountChangeTab;
            tab.Settings.FitAnimation = false;
            PickMountSlot(opened, "RUN_1");

            var preview = opened.Editor.Preview;
            Assert.That(preview.AnimationClip, Is.Not.Null);
            Assert.That(RiderAttachmentConverter.IsAttached(preview.AnimationClip), Is.True);
            Assert.That(tab.PreviewStatus.Value, Is.Not.Empty, "asks for the tech skeleton");
            Assert.That(preview.Offset, Is.EqualTo(Matrix.Identity));

            opened.Editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            Assert.That(tab.PreviewStatus.Value, Is.Empty);
            foreach (var frame in new[] { 7, 3 })
            {
                preview.Player.CurrentFrame = frame;
                Assert.That(preview.Offset, Is.EqualTo(Converter(opened).AttachPointWorld(frame, preview.AnimationClip.DynamicFrames.Count)));
            }

            // An offset moves the rider away from the attach bone; animroot stays on it
            tab.Settings.Translation.Set(0, 0.1f, 0);
            Assert.That(RiderAttachmentConverter.IsAttached(preview.AnimationClip), Is.True);
            var root = opened.Rider.Skeleton.GetBoneIndexByName("root");
            for (var f = 0; f < preview.AnimationClip.DynamicFrames.Count; f++)
                Assert.That(World(preview.Skeleton, preview.AnimationClip, f, root) - World(opened.Rider.Skeleton, opened.Rider.AnimationClip, f, root), Is.EqualTo(new Vector3(0, 0.1f, 0)).Using<Vector3>((a, b) => (a - b).Length() < 1e-4f), $"frame {f}");

            // The other tabs take the preview back
            opened.Editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.SynchronizedMountChangeTab;
            Assert.That(preview.Offset, Is.EqualTo(Matrix.Identity));
        }

        [Test]
        public void AttachedMountChange_MovesTheWholeSet()
        {
            using var opened = Open(AttachedSet);
            opened.Runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "test_riders"));
            ErrorList? log = null;
            opened.Runner.Dialogs.Setup(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.IsAny<ErrorList>(), It.IsAny<bool>())).Callback<string, ErrorList, bool>((_, l, _) => log = l);

            // Stretched to the mount, and moved up so every attached animation changes
            opened.Editor.AttachedMountChange.Settings.Translation.Set(0, 0.05f, 0);
            opened.Editor.AttachedMountChange.RefitSet();
            Assert.That(log, Is.Not.Null, "no result log was shown");
            foreach (var line in log!.Errors)
                TestContext.Out.WriteLine($"{line.ErrorType} {line.ItemName}: {line.Description}");
            Assert.That(log.Errors.Where(x => x.IsError), Is.Empty);

            var pfs = opened.Runner.PackFileService;
            var original = (IAnimationBinGenericFormat)opened.Editor.Sets.RiderSet!;
            var made = (IAnimationBinGenericFormat)SavedSet(opened, "test_riders");
            var mountSet = Set(pfs, MountSet);
            var rider = Skeleton(pfs, @"animations\skeletons\humanoid01.anim");
            Assert.That(made.MountBin, Is.EqualTo(MountSet));
            Assert.That(made.Entries.Select(x => x.SlotName), Is.EqualTo(original.Entries.Select(x => x.SlotName)));

            var changedCount = 0;
            for (var i = 0; i < made.Entries.Count; i++)
            {
                var slot = made.Entries[i].SlotName;
                var changed = made.Entries[i].AnimationFile != original.Entries[i].AnimationFile;
                if (pfs.FindFile(original.Entries[i].AnimationFile) == null)
                {
                    Assert.That(changed, Is.False, $"{slot} names a missing animation");
                    continue;
                }
                var originalClip = Clip(pfs, original.Entries[i].AnimationFile, rider);
                var hasMountSlot = slot.StartsWith("RIDER_") && mountSet.Entries.Any(x => x.SlotName == slot[6..]);
                Assert.That(changed, Is.EqualTo(hasMountSlot && RiderAttachmentConverter.IsAttached(originalClip)), slot);
                Assert.That(made.Entries[i].MetaFile, Is.EqualTo(original.Entries[i].MetaFile), slot);
                if (!changed)
                    continue;

                changedCount++;
                var newClip = Clip(pfs, made.Entries[i].AnimationFile, rider);
                Assert.That(RiderAttachmentConverter.IsAttached(newClip), Is.True, slot);
                var mountVariants = mountSet.Entries.Where(x => x.SlotName == slot[6..]).ToList();
                if (mountVariants.Count == 1)
                    Assert.That(newClip.DynamicFrames.Count, Is.EqualTo(Clip(pfs, mountVariants[0].AnimationFile, Skeleton(pfs, @"animations\skeletons\horse01.anim")).DynamicFrames.Count), $"{slot} stretched to the mount");
            }
            Assert.That(changedCount, Is.GreaterThan(10));
            Assert.That(made.Entries.Where(x => RiderAttachmentConverter.StaysSynchronized(x.SlotName)).Select(x => x.AnimationFile),
                Is.EqualTo(original.Entries.Where(x => RiderAttachmentConverter.StaysSynchronized(x.SlotName)).Select(x => x.AnimationFile)), "deaths and kills copied unchanged");
        }

        [Test]
        public void SynchronizedMountChange_GluesTheRiderToTheNewMountsVertex()
        {
            using var opened = Open(SynchronizedSet);
            PickMountSlot(opened, "RUN_1");
            Assert.That(opened.Editor.CanPreview.Value, Is.False, "no vertex yet");
            Assert.That(opened.Editor.PreviewStatus.Value, Is.Not.Empty, "says what's missing");

            var vertex = PickSaddleVertex(opened);
            Assert.That(opened.Editor.CanPreview.Value, Is.True);
            Assert.That(opened.Editor.PreviewStatus.Value, Is.Empty);

            // The preview is made as soon as everything is there; the rider's root follows the vertex on every frame
            var preview = opened.Editor.Preview;
            Assert.That(preview.AnimationClip, Is.Not.Null);
            Assert.That(preview.AnimationClip.DynamicFrames.Count, Is.EqualTo(opened.Mount.AnimationClip.DynamicFrames.Count));
            var mesh = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(opened.Mount.ModelNode).First();
            var vertexWorld = new MeshAnimationHelper(mesh, Matrix.Identity);
            var root = opened.Rider.Skeleton.GetBoneIndexByName("root");
            for (var f = 0; f < preview.AnimationClip.DynamicFrames.Count; f++)
            {
                var v = vertexWorld.GetVertexTransformWorld(AnimationSampler.Sample(f, 0, opened.Mount.Skeleton, opened.Mount.AnimationClip), vertex).Translation;
                Assert.That((World(preview.Skeleton, preview.AnimationClip, f, root) - v).Length(), Is.LessThan(0.01f), $"frame {f}");
            }

            Assert.That(opened.Editor.HasUnsavedChanges, Is.True);
            Assert.That(opened.Editor.Save(), Is.True);
            Assert.That(opened.Editor.HasUnsavedChanges, Is.False);
            Assert.That(SavedFiles(opened).Single(), Does.EndWith("new_" + Path.GetFileName(opened.Rider.AnimationName.Value)));

            // The other tab clears it
            opened.Editor.CreateMountAnimationAction();
            Assert.That(opened.Editor.HasUnsavedChanges, Is.True);
            opened.Editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachConversionTab;
            Assert.That(preview.AnimationClip, Is.Null);
            Assert.That(opened.Editor.HasUnsavedChanges, Is.False);
            Assert.That(opened.Editor.Save(), Is.False, "there's nothing to save");
        }

        [Test]
        public void SynchronizedMountChange_RefitsTheWholeRiderSet()
        {
            using var opened = Open(SynchronizedSet);
            Assert.That(opened.Editor.CanBatchProcess.Value, Is.False);
            Assert.That(opened.Editor.BatchStatus.Value, Is.Not.Empty, "says what's missing");
            PickMountSlot(opened, "STAND");
            PickSaddleVertex(opened);
            Assert.That(opened.Editor.CanBatchProcess.Value, Is.True);

            opened.Runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "test_riders"));
            opened.Editor.BatchProcessUsingFragmentsAction();
            opened.Runner.Dialogs.Verify(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.IsAny<ErrorList>(), false), Times.Once);

            var original = (IAnimationBinGenericFormat)opened.Editor.Sets.Rider.FragmentList.SelectedItem!;
            var made = (IAnimationBinGenericFormat)SavedSet(opened, "test_riders");
            Assert.That(made.MountBin, Is.EqualTo(MountSet));
            Assert.That(made.Entries.Select(x => x.SlotName), Is.EqualTo(original.Entries.Select(x => x.SlotName)), "every slot and variant of the rider set");
            string File(IAnimationBinGenericFormat set, string slot) => set.Entries.First(x => x.SlotName == slot).AnimationFile;
            Assert.That(File(made, "RIDER_RUN_1"), Does.Contain("new_"));
            Assert.That(File(made, "RIDER_MOVING_ATTACK_1"), Is.EqualTo(File(original, "RIDER_MOVING_ATTACK_1")), "the game blends it over the riding motion");

            // Combat ready plays with the mount's own COMBAT_READY like any synchronized slot (in this set it's the
            // RIDER_STAND animation), so it's refitted too
            Assert.That(File(made, "RIDER_COMBAT_READY"), Does.Contain("new_"));
        }

        [Test]
        public void AttachedMountChange_IsUnsavedUntilItIsSaved()
        {
            using var opened = Open(AttachedSet);
            var editor = opened.Editor;
            editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachedMountChangeTab;
            Assert.That(editor.HasUnsavedChanges, Is.False);

            PickMountSlot(opened, "RUN_1");
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.Save(), Is.True);
            Assert.That(SavedFiles(opened).Single(), Does.EndWith("new_" + Path.GetFileName(opened.Rider.AnimationName.Value)));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            // The same animation can be saved again with other output settings
            editor.Output.SavePrefix.Value = "other_";
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.Save(), Is.True);
            Assert.That(SavedFiles(opened), Has.Some.Contains("other_"));

            editor.AttachedMountChange.Settings.Translation.Set(0, 0.1f, 0);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        // Each tab's whole set has a new animation for RUN_1, the picked slot
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void MakingASetWithThePickedSlot_SavesIt(int tab)
        {
            using var opened = Open(AttachedSet);
            var editor = opened.Editor;
            opened.Runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "test_riders"));
            editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            editor.AttachedMountChange.Settings.Translation.Set(0, 0.05f, 0);
            editor.SelectedModeTab.Value = tab;
            PickMountSlot(opened, "RUN_1");
            PickSaddleVertex(opened);
            if (tab == MountAnimationCreatorViewModel.AttachConversionTab)
                editor.AttachedRiders.ConvertRiderToSynchronized();
            Assert.That(editor.HasUnsavedChanges, Is.True);

            if (tab == MountAnimationCreatorViewModel.SynchronizedMountChangeTab)
                editor.BatchProcessUsingFragmentsAction();
            else if (tab == MountAnimationCreatorViewModel.AttachedMountChangeTab)
                editor.AttachedMountChange.RefitSet();
            else
                editor.AttachedRiders.ConvertSetToSynchronized();

            Assert.That(SavedFiles(opened), Does.Contain(RiderSetBatchService.AnimPackPath("test_riders")));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void MakingASetThatKeepsThePickedSlot_LeavesThePreviewUnsaved()
        {
            using var opened = Open(AttachedSet);
            var editor = opened.Editor;
            editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachConversionTab;
            opened.Runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "test_riders"));
            editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            PickMountSlot(opened, "RUN_1");
            editor.AttachedRiders.ConvertRiderToSynchronized();

            editor.AttachedRiders.ConvertSetToAttached();

            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Copy_CopiesEveryFrameOfThePreview()
        {
            using var opened = Open(AttachedSet);
            var editor = opened.Editor;
            string? copied = null;
            editor.WriteClipboard = x => copied = x;
            editor.SelectedModeTab.Value = MountAnimationCreatorViewModel.AttachedMountChangeTab;
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((false, false)));

            PickMountSlot(opened, "RUN_1");
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((true, false)));
            editor.Copy();

            var frames = JsonConvert.DeserializeObject<BoneTransformClipboardData>(copied!)!.Frames;
            Assert.That(frames, Has.Count.EqualTo(editor.Preview.AnimationClip.DynamicFrames.Count));
        }

        [Test]
        public void MakingASet_WithNoActivePackOrProject_SaysSo()
        {
            using var opened = Open(AttachedSet);
            opened.Runner.PackFileService.SetActiveContainer(null);
            var noActivePackOrProject = ((LocalizationManager)opened.Runner.ServiceProvider.GetService(typeof(LocalizationManager))!).Get("Dialog.NoActivePackOrProject");
            opened.Editor.AttachPoint.SetAttachSkeleton(opened.Runner.PackFileService.FindFile(TechSkeleton)!);
            PickMountSlot(opened, "RUN_1");
            PickSaddleVertex(opened);

            opened.Editor.BatchProcessUsingFragmentsAction();
            opened.Editor.AttachedMountChange.RefitSet();
            opened.Editor.AttachedRiders.ConvertSetToSynchronized();

            opened.Runner.Dialogs.Verify(x => x.ShowDialogBox(noActivePackOrProject, It.IsAny<string>()), Times.Exactly(3));
            opened.Runner.Dialogs.Verify(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Reset_ReplacesTheEditorWithAnEmptyOne()
        {
            using var opened = Open(SynchronizedSet);
            PickMountSlot(opened, "RUN_1");
            PickSaddleVertex(opened);
            Assert.That(opened.Editor.HasUnsavedChanges, Is.True);
            var editors = opened.Runner.ServiceProvider.GetService(typeof(IEditorManager)) as IEditorManager;
            opened.Runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            opened.Editor.ResetEditor();
            opened.Runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);

            var open = editors!.GetAllEditors();
            Assert.That(open, Has.Count.EqualTo(1));
            var fresh = (MountAnimationCreatorViewModel)open[0];
            Assert.That(fresh, Is.Not.SameAs(opened.Editor));
            Assert.That(fresh.GetSceneObjectFromId(MountToolIds.Rider)!.Data.MeshName.Value, Is.Empty);
            Assert.That(fresh.Sets.Rider.FragmentList.SelectedItem, Is.Null);
        }
    }
}
