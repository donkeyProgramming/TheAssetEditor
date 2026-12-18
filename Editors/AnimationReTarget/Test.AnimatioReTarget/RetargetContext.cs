using Editors.AnimatioReTarget;
using Editors.AnimatioReTarget.Editor;
using Editors.Shared.Core.Common;
using GameWorld.Core.Services;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Test.TestingUtility.Shared;

namespace Test.AnimatioReTarget
{
    /// <summary>The tool with Karl Franz as the source, the celestial general as the target, and their bones mapped.</summary>
    internal class RetargetContext : IDisposable
    {
        public const string SourceAnimationPath = "animations\\battle\\humanoid01\\2handed_hammer\\stand\\hu1_2hh_stand_idle_01.anim";

        public AssetEditorTestRunner Runner { get; }
        public AnimationRetargetEditor Editor { get; }
        public IPackFileContainer Output { get; }
        public AnimationReference Source { get; }

        readonly IPackFileService _pfs;

        public RetargetContext(string inputPackFile)
        {
            var runner = Runner = new AssetEditorTestRunner([new AnimationRetargetPlugin()]);
            runner.CreateCaContainer();
            Output = runner.LoadPackFile(inputPackFile, true)!;
            _pfs = runner.PackFileService;

            var sourceContainer = _pfs.GetActiveGamePackFileContainers().Single(x => x != Output && _pfs.FindFile(SourceAnimationPath, x) != null);
            Source = new AnimationReference(SourceAnimationPath, sourceContainer);

            Editor = (AnimationRetargetEditor)runner.CommandFactory.Create<OpenEditorCommand>().Execute(AnimationRetargetPlugin.AnimationRetargetEditor);
            var sceneObjectEditor = runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
            var source = Editor.GetSceneObjectFromId(AnimationRetargetIds.Source)!.Data;
            var target = Editor.GetSceneObjectFromId(AnimationRetargetIds.Target)!.Data;
            sceneObjectEditor.SetMesh(source, _pfs.FindFile(@"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.wsmodel")!);
            sceneObjectEditor.SetAnimation(source, SourceAnimationPath);
            sceneObjectEditor.SetMesh(target, _pfs.FindFile(@"variantmeshes\wh_variantmodels\hu1e\cth\cth_celestial_general\cth_celestial_general_body_02.wsmodel")!);
            Editor.BoneManager.ApplyDefaultMapping();
        }

        public void Dispose() => Runner.Dispose();

        public PackFile? FindOutput(string path) => _pfs.FindFile(path, Output);

        public void AddOutputFile(string path, byte[] content)
        {
            var packFile = new PackFile(Path.GetFileName(path), new MemorySource(content));
            _pfs.AddFilesToPack(Output, [new NewPackFileEntry(Path.GetDirectoryName(path)!, packFile)]);
        }
    }
}
