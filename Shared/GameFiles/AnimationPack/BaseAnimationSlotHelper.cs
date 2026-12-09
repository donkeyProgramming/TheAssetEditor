using Shared.Core.Games;

namespace Shared.GameFormats.AnimationPack
{
    public class BaseAnimationSlotHelper
    {
        public List<AnimationSlotType> Values { get; private set; }

        public BaseAnimationSlotHelper(Game game)
        {
            switch (game)
            {
                case Game.Warhammer2:
                    Load("AnimationSlots.Warhammer2AnimationSlots.txt");
                    break;

                case Game.Warhammer3:
                    Load("AnimationSlots.Warhammer3AnimationSlots_patch9.txt");
                    break;

                case Game.Troy:
                    Load("AnimationSlots.TroyAnimationSlots.txt");
                    break;

                case Game.ThreeKingdoms:
                    Load("AnimationSlots.3kAnimationSlots.txt");
                    break;

                default:
                    Load("AnimationSlots.Warhammer2AnimationSlots.txt");
                    break;
            }
        }

        public AnimationSlotType GetFromId(int id) => Values[id];

        public AnimationSlotType TryGetFromId(int id)
        {
            if (id >= 0 && id < Values.Count)
                return Values[id];
            return null;
        }

        public AnimationSlotType GetfromValue(string value)
        {
            var upperStr = value.ToUpper();
            return Values.FirstOrDefault(x => x.Value == upperStr);
        }

        public AnimationSlotType GetMatchingRiderAnimation(string value)
        {
            var riderAnim = "RIDER_" + value;
            return Values.FirstOrDefault(x => x.Value == riderAnim);
        }


        void Load(string resourcePath)
        {
            Values = new();
            var strings = FormatData.LoadLines(resourcePath);
            for (var i = 0; i < strings.Length; i++)
                Values.Add(new AnimationSlotType(i, strings[i].Trim()));
        }
    }

    /// <summary>The animation slot table of each game. Each is read once, on first use.</summary>
    public static class AnimationSlots
    {
        private static readonly Lazy<BaseAnimationSlotHelper> s_warhammer2 = new(() => new BaseAnimationSlotHelper(Game.Warhammer2));
        private static readonly Lazy<BaseAnimationSlotHelper> s_warhammer3 = new(() => new BaseAnimationSlotHelper(Game.Warhammer3));
        private static readonly Lazy<BaseAnimationSlotHelper> s_threeKingdoms = new(() => new BaseAnimationSlotHelper(Game.ThreeKingdoms));
        private static readonly Lazy<BaseAnimationSlotHelper> s_troy = new(() => new BaseAnimationSlotHelper(Game.Troy));

        /// <summary>A game without its own table gets Warhammer 2's</summary>
        public static BaseAnimationSlotHelper For(Game game) => game switch
        {
            Game.Warhammer3 => s_warhammer3.Value,
            Game.ThreeKingdoms => s_threeKingdoms.Value,
            Game.Troy => s_troy.Value,
            _ => s_warhammer2.Value,
        };
    }
}
