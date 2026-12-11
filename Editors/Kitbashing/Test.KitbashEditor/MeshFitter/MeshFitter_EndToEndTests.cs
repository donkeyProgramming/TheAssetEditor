using Editors.KitbasherEditor.ChildEditors.MeshFitter;
using Editors.KitbasherEditor.ViewModels;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.GameFormats.Animation;
using Editors.Shared.Core.Editors.BoneMapping;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;
using Shared.Core.Commands;
using Editors.KitbasherEditor;

namespace Test.KitbashEditor.MeshFitter
{
    public class MeshFitter_EndToEndTests
    {
        private const string CelestialGeneralBodyPath = @"variantmeshes\wh_variantmodels\hu1e\cth\cth_celestial_general\cth_celestial_general_body_02.wsmodel";

        // Fits the celestial general's body (humanoid01e) onto Karl (humanoid01). Mapped by name, each mesh bone goes to
        // where the same-named bone sits on Karl's skeleton, so a vertex bound to one bone only must end up where that
        // bone carries it. The two skeletons are nearly the same size, so "the mesh shrinks" was never the right check;
        // the general's cape does move a lot, because Karl's cape bones hang about 0.4 m lower
        [Test]
        public void Warhammer3_AutoMapByName_Apply_MovesEachVertexWithItsMappedBone()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);

            var karlFile = runner.PackFileService.FindFile(TestFiles.WsFilePathKarl);
            Assert.That(karlFile, Is.Not.Null);

            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(karlFile!, KitbasherPlugin.KitbashEditor) as KitbasherViewModel;
            Assert.That(editor, Is.Not.Null);

            var scopedCommandFactory = runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            scopedCommandFactory.Create<ImportReferenceMeshCommand>(x => x.Configure(CelestialGeneralBodyPath)).Execute();

            var sceneManager = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            var referenceGroup = sceneManager.GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs);
            Assert.That(referenceGroup, Is.Not.Null);

            var importedMeshNodes = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(referenceGroup!)
                .ToList();
            Assert.That(importedMeshNodes, Is.Not.Empty);

            foreach (var mesh in importedMeshNodes)
                mesh.IsSelectable = true;

            var positionsBefore = importedMeshNodes.Select(x => x.Geometry.VertexArray.Select(v => new Vector3(v.Position.X, v.Position.Y, v.Position.Z)).ToArray()).ToList();

            var selectionManager = runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>();
            var selectionState = selectionManager.CreateSelectionSate(GeometrySelectionMode.Object, null) as ObjectSelectionState;
            Assert.That(selectionState, Is.Not.Null);

            selectionState!.ModifySelection(importedMeshNodes.Cast<ISelectable>(), false);
            var selectedMeshNodes = selectionState.SelectedObjects<Rmv2MeshNode>();
            Assert.That(selectedMeshNodes, Has.Count.EqualTo(importedMeshNodes.Count));

            var skeletonHelper = runner.GetRequiredServiceInCurrentEditorScope<ISkeletonAnimationLookUpHelper>();
            var sceneSetup = CreateMeshFitterSetup(sceneManager, skeletonHelper, selectedMeshNodes);

            var meshFitter = runner.GetRequiredServiceInCurrentEditorScope<MeshFitterViewModel>();
            meshFitter.Initialize(sceneSetup.Config, selectedMeshNodes, sceneSetup.TargetSkeleton, sceneSetup.CurrentSkeletonFile);
            meshFitter.AutoMapSelfAndChildrenByName();
            var mapping = AnimatedBoneHelper.BuildRemappingList(meshFitter.MeshBones.PossibleValues.First());
            Assert.That(mapping, Is.Not.Empty, "auto-map found no bones with the same name");

            var okPressed = meshFitter.OnOkButton();
            meshFitter.Dispose();

            Assert.That(okPressed, Is.True);

            // Where each mapped bone takes a vertex: out of the mesh skeleton's bind pose, into the target bone's place
            var meshSkeleton = new GameSkeleton(sceneSetup.CurrentSkeletonFile, null);
            var boneToTarget = mapping.ToDictionary(
                x => x.OriginalValue,
                x => Matrix.Invert(meshSkeleton.GetWorldTransform(x.OriginalValue)) * sceneSetup.TargetSkeleton.GetWorldTransform(x.NewValue));

            var checkedVertices = 0;
            var largestMove = 0f;
            for (var meshIndex = 0; meshIndex < selectedMeshNodes.Count; meshIndex++)
            {
                var vertices = selectedMeshNodes[meshIndex].Geometry.VertexArray;
                for (var i = 0; i < vertices.Length; i++)
                {
                    var bone = (int)vertices[i].BlendIndices.X;
                    if (vertices[i].BlendWeights.X < 0.999f || boneToTarget.TryGetValue(bone, out var toTarget) == false)
                        continue;

                    var before = positionsBefore[meshIndex][i];
                    var expected = Vector3.Transform(before, toTarget);
                    var actual = new Vector3(vertices[i].Position.X, vertices[i].Position.Y, vertices[i].Position.Z);
                    Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.001f), $"mesh {meshIndex} vertex {i} on bone {meshSkeleton.BoneNames[bone]}: {actual}, expected {expected}");

                    checkedVertices++;
                    largestMove = Math.Max(largestMove, Vector3.Distance(before, actual));
                }
            }

            Assert.That(checkedVertices, Is.GreaterThan(1000), "vertices bound to one mapped bone only");
            Assert.That(largestMove, Is.GreaterThan(0.05f), "the fit moved nothing much, so the check above proved little");
        }

        private static (RemappedAnimatedBoneConfiguration Config, GameSkeleton TargetSkeleton, AnimationFile CurrentSkeletonFile) CreateMeshFitterSetup(SceneManager sceneManager, ISkeletonAnimationLookUpHelper skeletonHelper, List<Rmv2MeshNode> meshNodes)
        {
            var selectedSkeletonNames = meshNodes
                .Select(x => x.Geometry.SkeletonName)
                .Distinct(StringComparer.InvariantCultureIgnoreCase)
                .ToList();

            Assert.That(selectedSkeletonNames, Has.Count.EqualTo(1));

            var currentSkeletonName = selectedSkeletonNames[0];
            var currentSkeletonFile = skeletonHelper.GetSkeletonFileFromName(currentSkeletonName);
            Assert.That(currentSkeletonFile, Is.Not.Null);

            var rootNode = sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            Assert.That(rootNode?.SkeletonNode?.Skeleton, Is.Not.Null);

            var targetSkeleton = rootNode!.SkeletonNode.Skeleton!;
            var targetSkeletonFile = skeletonHelper.GetSkeletonFileFromName(targetSkeleton.SkeletonName);
            Assert.That(targetSkeletonFile, Is.Not.Null);

            var usedBoneIndexes = meshNodes
                .SelectMany(x => x.Geometry.GetUniqeBlendIndices())
                .Distinct()
                .Select(x => (int)x)
                .ToList();

            var config = new RemappedAnimatedBoneConfiguration
            {
                ParnetModelSkeletonName = targetSkeleton.SkeletonName,
                ParentModelBones = AnimatedBoneHelper.CreateFromSkeleton(targetSkeletonFile!),
                MeshSkeletonName = currentSkeletonName,
                MeshBones = AnimatedBoneHelper.CreateFromSkeleton(currentSkeletonFile!, usedBoneIndexes)
            };

            return (config, targetSkeleton, currentSkeletonFile!);
        }
    }
}
