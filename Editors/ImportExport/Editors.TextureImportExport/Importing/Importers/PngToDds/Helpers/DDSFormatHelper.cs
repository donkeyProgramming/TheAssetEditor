using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DirectXTexNet;
using Shared.Core.Games;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.TextureImportExport.Importing.Importers.PngToDds.Helpers
{
    public class DDSFormatHelper
    {
        static private readonly Dictionary<(Game, TextureType), DXGI_FORMAT> _gameAndTextureTypeToFormat = new Dictionary<(Game, TextureType), DXGI_FORMAT>
        {
            // spec gloss material games
            {(Game.Warhammer, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},
            {(Game.Warhammer, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Warhammer, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            {(Game.Warhammer2, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer2, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer2, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},
            {(Game.Warhammer2, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Warhammer2, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},
            
            {(Game.Troy, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Troy, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Troy, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},
            {(Game.Troy, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Troy, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            {(Game.Pharaoh, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Pharaoh, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Pharaoh, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},
            {(Game.Pharaoh, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Pharaoh, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            {(Game.PharaohDynasties, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.PharaohDynasties, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.PharaohDynasties, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},
            {(Game.PharaohDynasties, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.PharaohDynasties, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            // metal-roughness material games            
            {(Game.Warhammer3, TextureType.BaseColour), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer3, TextureType.MaterialMap), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer3, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Warhammer3, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            // Keys for "Empty" WH3 RMV2, that contains "old" spec-gloss paths pointing nowhere
            {(Game.Warhammer3, TextureType.Diffuse), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer3, TextureType.Specular), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.Warhammer3, TextureType.Gloss), DXGI_FORMAT.BC3_UNORM},

            {(Game.ThreeKingdoms, TextureType.BaseColour), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.ThreeKingdoms, TextureType.MaterialMap), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.ThreeKingdoms, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.ThreeKingdoms, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},

            {(Game.FruitOfTheDragon, TextureType.BaseColour), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.FruitOfTheDragon, TextureType.MaterialMap), DXGI_FORMAT.BC1_UNORM_SRGB},
            {(Game.FruitOfTheDragon, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.FruitOfTheDragon, TextureType.Mask), DXGI_FORMAT.BC3_UNORM},
            
            {(Game.RomeRemastered, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Rome2, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
            {(Game.Attila, TextureType.Normal), DXGI_FORMAT.BC3_UNORM},
        };

        public static DXGI_FORMAT GetDDSFormat(Game game, TextureType textureType)
        {
            if (_gameAndTextureTypeToFormat.TryGetValue((game, textureType), out var format))
                return format;

            // TODO: LOG No format found for game and textureType

            return DXGI_FORMAT.BC3_UNORM;                        
        }
    }
}
