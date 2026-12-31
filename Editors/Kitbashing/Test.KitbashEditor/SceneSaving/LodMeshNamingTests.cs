using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Shared.GameFormats.RigidModel;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SceneSaving
{
    internal class LodMeshNamingTests
    {
        [TestCase(LodStrategy.AssetEditor, "gondor_shield", "gondor_shield")]
        [TestCase(LodStrategy.AssetEditor, "gondor_shield_lod1", "gondor_shield")]
        [TestCase(LodStrategy.Lod0ForAll, "gondor_shield", "gondor_shield")]
        [TestCase(LodStrategy.Lod0ForAll, "gondor_shield_LOD12", "gondor_shield")]
        [TestCase(LodStrategy.Lod0ForAll, "a_mesh_name_of_27_character", "a_mesh_name_of_27_character")]
        [TestCase(LodStrategy.Lod0ForAll, "a_mesh_name_of_28_characters", "a_mesh_name_of_28_character")]
        [TestCase(LodStrategy.AssetEditor, "a_mesh_name_of_32_characters_abc", "a_mesh_name_of_32_character")]
        [TestCase(LodStrategy.Lod0ForAll, "a_mesh_name_of_30_bytes_\u00e9\u00e9\u00e9", "a_mesh_name_of_30_bytes_\u00e9")]
        public void AutomaticLods_UseOneBasedSuffix_InSceneAndSavedModel(LodStrategy strategy, string sourceName, string expectedBaseName)
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            runner.CommandFactory.Create<OpenEditorCommand>().Execute(runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            var mainNode = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>()
                .GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;
            foreach (var mesh in mainNode.GetMeshesInLod(0, false))
                mesh.Name = sourceName;
            var settings = runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            settings.OnlySaveVisible = false;
            foreach (var lod in settings.LodSettingsPerLod)
            {
                lod.LodRectionFactor = 1;
                lod.OptimizeAlpha = false;
                lod.OptimizeVertex = false;
            }
            var generator = runner.GetRequiredServiceInCurrentEditorScope<LodStrategyProvider>().GetStrategy(strategy);

            // Repeated generation must replace the suffix, not append another one.
            for (var generation = 0; generation < 2; generation++)
            {
                generator.Generate(mainNode, settings.LodSettingsPerLod);
                var saved = runner.GetRequiredServiceInCurrentEditorScope<NodeToRmvSaveHelper>()
                    .Generate(mainNode, RmvVersionEnum.RMV2_V7, null, settings);
                var savedBytes = ModelFactory.Create().Save(saved);
                var reloaded = ModelFactory.Create().Load(savedBytes);

                Assert.That(saved.ModelList, Has.Length.EqualTo(4));
                for (var lodIndex = 0; lodIndex < saved.ModelList.Length; lodIndex++)
                {
                    var expectedName = $"{expectedBaseName}_lod{lodIndex + 1}";
                    Assert.That(mainNode.GetMeshesInLod(lodIndex, false), Is.Not.Empty);
                    Assert.That(mainNode.GetMeshesInLod(lodIndex, false).Select(x => x.Name), Is.All.EqualTo(expectedName));
                    Assert.That(saved.ModelList[lodIndex].Select(x => x.Material.ModelName), Is.All.EqualTo(expectedName));

                    // Names are read back as ASCII
                    if (expectedName.All(char.IsAscii))
                        Assert.That(reloaded.ModelList[lodIndex].Select(x => x.Material.ModelName), Is.All.EqualTo(expectedName));
                }
            }
        }
    }
}