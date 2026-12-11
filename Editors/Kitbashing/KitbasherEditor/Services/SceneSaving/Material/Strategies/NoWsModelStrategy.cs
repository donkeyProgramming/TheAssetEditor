using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Services.SceneSaving.Material.Strategies
{
    public class NoWsModelStrategy : IMaterialStrategy
    {
        public MaterialStrategy StrategyId => MaterialStrategy.None;
        public string Name => "None";
        public string Description => "Don't generate a ws model";

        public NoWsModelStrategy()
        {

        }

        public WsMaterialResult Generate(MainEditableNode mainNode, string outputPath, bool onlyVisibleNodes, bool regenerateMaterials)
        {
            return new WsMaterialResult(true, null, null);
        }
    }
}

