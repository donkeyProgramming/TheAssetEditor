using System.Reflection;

namespace Shared.GameFormats.AnimationMeta.Parsing
{
    public interface IMetaDataDatabase
    {
        string GetDescription(string metaDataTagName);
        string GetDescriptionSafe(string metaDataTagName);
        List<string> GetSupportedTypes();

        List<Type> GetDefinition(string metadataName);
    }

    public class MetaDataDatabase : IMetaDataDatabase
    {
        private readonly ILogger _logger = Logging.Create<MetaDataDatabase>();

        private record Tables(Dictionary<string, List<Type>> Types, Dictionary<string, string> Descriptions);
        private readonly Lazy<Tables> _tables;

        public MetaDataDatabase() => _tables = new Lazy<Tables>(CreateTables);

        public List<Type> GetDefinition(string metadataName)
        {
            var result = _tables.Value.Types.TryGetValue(metadataName, out var typeTable);
            if (result == false || typeTable == null)
                throw new Exception($"No metadata tags for {metadataName}");
            return typeTable;
        }

        private Tables CreateTables()
        {
            var typeTable = new Dictionary<string, List<Type>>();
            var descriptions = CreateDescriptions();

            // Every definition is declared in this assembly
            var typesWithMyAttribute = typeof(MetaDataAttribute).Assembly.GetTypes()
                .Select(t => new
                {
                    Type = t,
                    Attributes = t.GetCustomAttributes(typeof(MetaDataAttribute), true).Cast<MetaDataAttribute>()
                })
                .Where(x => x.Attributes.Any());

            var typesWithMyAttributeList = typesWithMyAttribute.Select(x => new { x.Type, AttributeInfo = x.Attributes.First() })
                .OrderBy(x => x.AttributeInfo.Priority)
                .ToList();

            _logger.Here().Information($"{typesWithMyAttributeList.Count} metadata attributes found");
            foreach (var instance in typesWithMyAttributeList)
            {
                var type = instance.Type;
                var key = instance.AttributeInfo.VersionName;
                if (typeTable.ContainsKey(key) == false)
                    typeTable.Add(key, new List<Type>());

                typeTable[key].Add(type);

                var orderedPropertiesList = type.GetProperties()
                    .Where(x => x.CanWrite)
                    .Where(x => Attribute.IsDefined(x, typeof(MetaDataTagAttribute)))
                    .OrderBy(x => x.GetCustomAttributes<MetaDataTagAttribute>(false).Single().Order)
                    .Select(x => x.GetCustomAttributes<MetaDataTagAttribute>(false).Single());

                var allNumbers = orderedPropertiesList.Select(x => x.Order).ToArray();
                if (IsSequential(allNumbers) == false)
                    throw new Exception("Invalid ids");

                // Ensure we have a decription
                if (descriptions.ContainsKey(instance.AttributeInfo.Name) == false)
                    throw new Exception($"Unable to get description of {instance.AttributeInfo.Name}");
            }

#if DEBUG
            // Check that we can create an instance
            foreach (var type in typeTable.Keys)
            {
                var instance = CreateDefault(type, typeTable[type].First());

                var t = instance.GetType();
                var props = t.GetProperties();

                foreach (var prop in props)
                {
                    if (prop.Name.ToLower() == "data")
                        continue;

                    var value = prop.GetValue(instance);
                    if (value == null)
                        throw new Exception($"{type} contains null value for attribute {prop.Name}");
                }
            }
#endif

            return new Tables(typeTable, descriptions);
        }


        static ParsedMetadataAttribute CreateDefault(string itemName, Type type)
        {
            var instance = Activator.CreateInstance(type) as ParsedMetadataAttribute;

            var itemNameSplit = itemName.ToUpper().Split("_");
            instance.Version = int.Parse(itemNameSplit.Last());
            instance.Name = string.Join("_", itemNameSplit.Take(itemNameSplit.Length - 1));
            return instance;
        }


        static Dictionary<string, string> CreateDescriptions()
        {
            var descriptions = new Dictionary<string, string>();
            descriptions["TIME"] = "Generic time marker";
            descriptions["DISABLE_PERSISTENT"] = "Disable persistent animation metadata";
            descriptions["DISABLE_PERSISTENT_VFX"] = "Disable persistent vfx metadata";
            descriptions["DISABLE_FACIAL"] = "Disable facial animations";
            descriptions["DISABLE_HEAD_TRACKING"] = "Disable head tracking";
            descriptions["DISABLE_MODEL"] = "Disable model draw.";
            descriptions["SNIP"] = "Snip the starting and ending frame of an animation";
            descriptions["FULL_BODY"] = "Indicates that this animation should be full body, that is, not torso spliced";
            descriptions["NOT_BUILDING"] = "Indicates that this animation cannot be used for attacking buildings";
            descriptions["USE_BASE_METADATA"] = "Force the use of metadata in the base anim slot during a hardcoded splice. All metadata in the hardcoded splice slot is ignored.";
            descriptions["IGNORE_FOOT_SLIDING"] = "Mark the animation as not affected by foot sliding, so don't do anything to try to correct it.";
            descriptions["WEAPON_ON"] = "Weapon bone is displayed between start and end times; set value to weapon bone index";
            descriptions["WEAPON_LHAND"] = "Weapon bone is spliced relative to left hand between start and end times; set value to weapon bone index";
            descriptions["WEAPON_RHAND"] = "Weapon bone is spliced relative to right hand between start and end times; set value to weapon bone index";
            descriptions["WEAPON_HIP"] = "Weapon bone is spliced relative to hip between start and end times; set value to weapon bone index";
            descriptions["DOCK_EQPT_LHAND"] = "missing";
            descriptions["DOCK_EQPT_RHAND"] = "missing";
            descriptions["DOCK_EQPT_LHAND_2"] = "missing"; //TODO
            descriptions["DOCK_EQPT_RHAND_2"] = "missing"; //TODO
            descriptions["DOCK_EQPT_LWAIST"] = "missing";
            descriptions["DOCK_EQPT_RWAIST"] = "missing";
            descriptions["DOCK_EQPT_BACK"] = "Weapon bone is spliced relative to spine2 between start and end times; set value to weapon bone index";
            descriptions["BLEND_OVERRIDE"] = "Override the blend method and blend time";
            descriptions["DISABLE_PERSISTENT_ID"] = "Disable persistent metadata with a particular ID";
            descriptions["MIN_TARGET_SIZE"] = "Can only use this animation against target larger or equal to this size";
            descriptions["MAX_TARGET_SIZE"] = "Can only use this animation against target smaller or equal to this size";
            descriptions["RIDER_CUSTOM_ANIMATION"] = "force the rider to play a custom animation";
            descriptions["BEARING"] = "Generic bearing in degrees";
            descriptions["DISTANCE"] = "Distance in cm; currently used for jump animations";
            descriptions["IMPACT_SPEED"] = "On attack animations, speed of the strike; On death animations, speed change threshold to trigger animation";
            descriptions["SC_RADIUS"] = "Change the soft collision radius (multiplier)";
            descriptions["SC_HEIGHT"] = "Change the soft collision height (multiplier)";
            descriptions["SC_RATIO"] = "Change the soft collision ratio";
            descriptions["ALPHA"] = "Change the alpha value";
            descriptions["CAMERA_SHAKE_SCALE"] = "Set the camera shake scale";
            descriptions["RIDER_IDLE_SPEED_SCALE"] = "scale the rider animation speed with some factor";
            descriptions["RESCALE"] = "rescale character to target scale";
            descriptions["ALLOWED_DELTA_SCALE"] = "maximum allowed delta scale to use the animation";
            descriptions["PERSISTENT_SPEED_SCALE"] = "change the speed of the persistent metadata";
            descriptions["BOUNDING_VOLUME_OVERRIDE"] = "A scale factor for the bounding sphere. This is a workaround for if the character animates far from the origin (or spreads out) and is being culled by the camera.";
            descriptions["POSITION"] = "Generic position";
            descriptions["FIRE_POS"] = "Position where projectile is created; start time is the time of projectile spawn";
            descriptions["IMPACT_POS"] = "Position where impact originates; start time is the time of impact";
            descriptions["IMPACT_DIRECTION_POS"] = "TODO";
            descriptions["TARGET_POS"] = "Indicates position of target";
            descriptions["CAMERA_SHAKE_POS"] = "Start a camera shake at position";
            descriptions["WOUNDED_POSE"] = "Specify the wounded pose in the last frame";
            descriptions["LHAND_POSE"] = "Left hand pose key";
            descriptions["RHAND_POSE"] = "Right hand pose key";
            descriptions["FACE_POSE"] = "Face pose key";
            descriptions["DISMEMBER"] = "Triggers dismembering at the start time";
            descriptions["SPLICE"] = "Splices animation specified in metadata to this animation. Weights range from 0 to 1.";
            descriptions["SPLICE_OVERRIDE"] = "Override hardcoded splice. Weights range from 0 to 1.";
            descriptions["TRANSFORM"] = "Transform a node. Optionally override with another bone";
            descriptions["CREW_LOCATION"] = "Position and face artillery crew";
            descriptions["EFFECT"] = "Trigger a particle effect at a location relative to a node index";
            descriptions["BLOOD"] = "Trigger a blood effect at a location relative to a node index";
            descriptions["VOLUMETRIC_EFFECT"] = "Trigger a volumetric particle effect group";
            descriptions["PROP"] = "Display a prop model at a location relative to a node index";
            descriptions["ANIMATED_PROP"] = "Display an animated prop model at a location relative to a node index";
            descriptions["RIDER_ATTACHMENT"] = "Mark an attachment point for a rider";
            descriptions["TURRET_ATTACHMENT"] = "Mark an attachment point for a turret";
            descriptions["SPLASH_ATTACK"] = "Trigger a splash attack and mark the area of effect";
            descriptions["SOUND_IMPACT"] = "Time and with attack and defend types.";
            descriptions["SOUND_ATTACK_TYPE"] = "Attack type of this combat animation.";
            descriptions["SOUND_DEFEND_TYPE"] = "Defend type of this combat animation.";
            descriptions["SOUND_SPHERE_LINK"] = "Link this entity with the spheres of matched combatants.";
            descriptions["SOUND_BUILDING"] = "Time, event and position of sound to be triggered";
            descriptions["SOUND_TRIGGER"] = "Time and type of sound to be triggered";
            descriptions["SOUND_SPHERE"] = "Time and type of sound sphere to be triggered";
            descriptions["SOUND_SPHERE_LINK"] = "TODO";
            descriptions["SOUND_IMPACT"] = "TODO";
            descriptions["POSITION"] = "TODO";
            descriptions["SOUND_POSITION"] = "TODO";
            descriptions["SYNC_MARKER"] = "TODO";
            descriptions["VOLUMETRIC_EFFECT"] = "TODO";
            descriptions["TURRET_ATTACHMENT"] = "TODO";
            descriptions["PARENT_CONSTRAINT"] = "TODO";
            descriptions["CANNOT_DISMEMBER"] = "mark an attack as not causing dismemberment";
            descriptions["ALLOW_LEG_DISMEMBER"] = "TODO";
            descriptions["ALLOW_FRONT_LEG_DISMEMBER"] = "TODO";
            descriptions["CAMPAIGN_DISMEMBER"] = "TODO";
            descriptions["FACEFX"] = "TODO";
            descriptions["PULL_ROPE"] = "TODO";
            descriptions["CROP_MARKER"] = "TODO";
            descriptions["NOT_HERO_TARGET"] = "TODO";
            descriptions["DIE_PERMANENTLY"] = "TODO";
            descriptions["DISABLE_ENEMY_COLLISION"] = "TODO";
            descriptions["MARK_RIGHT_FOOT_FRONT"] = "TODO";
            descriptions["NO CHAINING"] = "TODO";
            descriptions["NOT_REGULAR_TARGET"] = "TODO";
            descriptions["START_CLIMB"] = "TODO";
            descriptions["MATERIAL_FLAG"] = "TODO";
            descriptions["FREEZE_WEAPON"] = "TODO";
            descriptions["USE_BASE_METADATA"] = "Force the use of metadata in the base anim slot during a hardcoded splice. All metadata in the hardcoded splice slot is ignored.";
            descriptions["RIDER_ANIMATION_REQUIRED"] = "Mark the mount animation as needing a synced rider animation is corresponding rider slot.";
            descriptions["SHADER_PARAMETER"] = "Modify specified shader parameter. Blends between two closest values.";
            descriptions["EJECT_ATTACHED"] = "Eject the attached riders. Defines the direction of ejection(2D, Y is ignored).";

            return descriptions;
        }

        public string GetDescription(string metaDataTagName)
        {
            if (_tables.Value.Descriptions.ContainsKey(metaDataTagName) == false)
                throw new Exception($"Unable to get description of {metaDataTagName}");
            return _tables.Value.Descriptions[metaDataTagName];
        }

        public string GetDescriptionSafe(string metaDataTagName)
        {
            if (_tables.Value.Descriptions.ContainsKey(metaDataTagName) == false)
                return "Missing";
            return _tables.Value.Descriptions[metaDataTagName];
        }

        public List<string> GetSupportedTypes()
        {
            return _tables.Value.Types.Select(x => x.Key).ToList();
        }

        static bool IsSequential(int[] array)
        {
            return array.Zip(array.Skip(1), (a, b) => a + 1 == b).All(x => x);
        }
    }
}
