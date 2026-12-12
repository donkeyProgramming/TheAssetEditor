using Editor.VisualSkeletonEditor;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using Editors.Shared.Core.Common.ReferenceModel;
using GameWorld.Core.Animation;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.GameFormats.Animation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SkeletonEditor
{
    internal class SkeletonTool_ComplexUsecase
    {
        private readonly string _inputPackFileKarl = PathHelper.GetDataFile("Karl_and_celestialgeneral.pack");

        [Test]
        public void LoadRefMesh_RenameMoveDeleteBone_AndSave()
        {
            using var runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(_inputPackFileKarl, true);

            // Load the a rmv2 and open the kitbash editor
            var originalRmv2File = runner.PackFileService.FindFile("animations\\skeletons\\humanoid01.anim");
            runner.CommandFactory.Create<OpenEditorCommand>().Execute(originalRmv2File, SkeletonEditorPlugin.SkeletonEditor);

            var skeletonTool = runner.GetRequiredServiceInCurrentEditorScope<SkeletonEditorViewModel>();

            LoadReferenceMesh(runner, skeletonTool);
            EditBone(skeletonTool);
            var boneCount = DeleteBone(skeletonTool);
            Save(runner, skeletonTool, boneCount);
        }


        [Test]
        public void OpenTechSkeleton_SameNameAsVanillaSkeleton_LoadsTechSkeleton()
        {
            using var runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(_inputPackFileKarl, true)!;

            var vanillaFile = runner.PackFileService.FindFile("animations\\skeletons\\humanoid01.anim")!;
            var vanillaAnim = AnimationFile.Create(vanillaFile.DataSource.ReadDataAsChunk());
            var techSkeleton = new GameSkeleton(vanillaAnim, null);
            techSkeleton.CreateChildBone(0);
            techSkeleton.BoneNames[^1] = "ap_test";
            var techAnim = AnimationClip.CreateSkeletonAnimation(techSkeleton).ConvertToFileFormat(techSkeleton);
            techAnim.Header.SkeletonName = vanillaAnim.Header.SkeletonName;

            var techFile = new PackFile("humanoid01.anim", new MemorySource(AnimationFile.ConvertToBytes(techAnim)));
            runner.PackFileService.AddFilesToPack(outputPackFile, [new NewPackFileEntry("variantmeshes\\test\\tech", techFile)]);

            runner.CommandFactory.Create<OpenEditorCommand>().Execute(techFile, SkeletonEditorPlugin.SkeletonEditor);
            var skeletonTool = runner.GetRequiredServiceInCurrentEditorScope<SkeletonEditorViewModel>();

            Assert.That(skeletonTool.SkeletonName, Is.EqualTo("variantmeshes\\test\\tech\\humanoid01.anim"));
            Assert.That(skeletonTool.SceneObjects.First().Data.Skeleton.BoneCount, Is.EqualTo(vanillaAnim.Bones.Length + 1));
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("ap_test", skeletonTool.Bones), Is.Not.Null);
        }

        void LoadReferenceMesh(AssetEditorTestRunner runner, SkeletonEditorViewModel skeletonEditor)
        {
            var meshName = @"variantmeshes\wh_variantmodels\hu1e\cth\cth_celestial_general\cth_celestial_general_body_02.rigid_model_v2";
            var meshRmv = runner.PackFileService.FindFile(meshName);
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>())).Returns(new BrowseDialogResultFile(true, meshRmv));
            skeletonEditor.LoadRefMeshAction();

            Assert.That(skeletonEditor.SkeletonName.Contains("humanoid01.anim"));   // Skeleton not changed
            Assert.That(skeletonEditor.RefMeshName, Is.EqualTo(meshName));
            Assert.That(skeletonEditor.SceneObjects.First().Data.ModelNode, Is.Not.Null);
        }

        void EditBone(SkeletonEditorViewModel skeletonEditor)
        {
            var skeleton = skeletonEditor.SceneObjects.First().Data.Skeleton;
            Assert.That(skeleton, Is.Not.Null);

            // Select a bone
            var bone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", skeletonEditor.Bones);
            skeletonEditor.SelectedBone = bone;
            Assert.That(bone, Is.Not.Null);
            Assert.That(skeletonEditor.SelectedBoneName, Is.EqualTo("upperleg_left"));
            // upperleg_left's Z in vanilla humanoid01, as the offset field shows it
            var bonePosZ = skeletonEditor.SelectedBoneTranslationOffset.Z.Value;
            Assert.That(bonePosZ, Is.EqualTo(-0.008484).Within(1e-6));

            // Rename
            var newBoneName = "newbonename_12";
            skeletonEditor.SelectedBoneName = newBoneName;
            Assert.That(skeleton.GetBoneIndexByName(newBoneName), Is.EqualTo(bone.BoneIndex)); // Ensure we updated the core data structure

            // Move a bone. BoneTransformHandler.Translate rebuilds the bone's transform from the offset and rotation
            // fields, so the stored local translation isn't simply (x, y, 10): these are the values it gave when this
            // was written. A change to that maths shows up here
            skeletonEditor.SelectedBoneTranslationOffset.Z.Value = 10;
            var boneLocalTranslation = skeleton.Translation[bone.BoneIndex];   // Ensure we updated the core data structure
            Assert.That(boneLocalTranslation.X, Is.EqualTo(0.0144924521f).Within(1e-5f));
            Assert.That(boneLocalTranslation.Y, Is.EqualTo(10.025753f).Within(1e-5f));
            Assert.That(boneLocalTranslation.Z, Is.EqualTo(-0.09648923f).Within(1e-5f));
        }

        // Deleting a bone deletes the bones under it too. Returns the bone count left
        int DeleteBone(SkeletonEditorViewModel skeletonEditor)
        {
            var skeleton = skeletonEditor.SceneObjects.First().Data.Skeleton;
            var before = skeleton.BoneCount;

            var bone = SkeletonToolHelpers.GetSkeletonNodeFromName("clav_right", skeletonEditor.Bones);
            var removed = SkeletonToolHelpers.CountWithDescendants(bone);
            Assert.That(removed, Is.GreaterThan(1), "precondition: clav_right has bones under it");
            skeletonEditor.SelectedBone = bone;
            skeletonEditor.DeleteBoneAction();

            Assert.That(skeleton.BoneCount, Is.EqualTo(before - removed));
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("clav_right", skeletonEditor.Bones), Is.Null);
            return skeleton.BoneCount;
        }

        void Save(AssetEditorTestRunner runner, SkeletonEditorViewModel skeletonEditor, int expectedBoneCount)
        {
            skeletonEditor.SaveSkeletonAction();

            var moddingPack = runner.PackFileService.GetEditablePack();
            var invFile = runner.PackFileService.FindFile(@"animations\skeletons\humanoid01.bone_inv_trans_mats", moddingPack);
            var skeletonFile = runner.PackFileService.FindFile(@"animations\skeletons\humanoid01.anim", moddingPack);

            var skeleton = AnimationFile.Create(skeletonFile.DataSource.ReadDataAsChunk());

            Assert.That(skeleton.Bones.Length, Is.EqualTo(expectedBoneCount));
            Assert.That(invFile, Is.Not.Null);
        }
    }

    static class SkeletonToolHelpers
    {
        public static SkeletonBoneNode GetSkeletonNodeFromName(string name, IEnumerable<SkeletonBoneNode> bones)
        {
            foreach (var bone in bones)
            {
                if (bone.BoneName == name)
                    return bone;

                var found = GetSkeletonNodeFromName(name, bone.Children);
                if (found != null)
                    return found; ;
            }

            return null;
        }

        public static int CountWithDescendants(SkeletonBoneNode bone) => 1 + bone.Children.Sum(CountWithDescendants);
    }
}
