using System.Reflection;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Test.Rendering.Materials.Capabilities.Metadata
{
    [TestFixture]
    public class CapabilityComparerTests
    {
        static (bool Result, string Message) Compare(ICapability a, ICapability b) => CapabilityComparer.AreEqual(a, b);

        static EmissiveCapability CreateNonDefaultEmissive()
        {
            var cap = new EmissiveCapability();
            cap.Emissive.TexturePath = "a/emissive.dds";
            cap.EmissiveDistortion.TexturePath = "a/distortion.dds";
            cap.EmissiveDirection = new Vector2(2, 3);
            cap.EmissiveDistortStrength = 4;
            cap.EmissiveFresnelStrength = 5;
            cap.EmissiveTint = new Vector3(6, 7, 8);
            cap.GradientColours = [new Vector3(1, 2, 3), new Vector3(4, 5, 6), new Vector3(7, 8, 9), new Vector3(10, 11, 12)];
            cap.GradientTimes = [0.1f, 0.2f, 0.3f, 0.4f];
            cap.EmissiveSpeed = 9;
            cap.EmissivePulseSpeed = 10;
            cap.EmissivePulseStrength = 11;
            cap.EmissiveStrength = 12;
            cap.EmissiveTiling = new Vector2(13, 14);
            return cap;
        }

        static IEnumerable<TestCaseData> EmissiveChanges()
        {
            static TestCaseData Case(string name, Action<EmissiveCapability> change) => new TestCaseData(change, name).SetName($"Emissive_{name}_is_compared");

            yield return Case(nameof(EmissiveCapability.Emissive), x => x.Emissive.TexturePath = "other.dds");
            yield return Case(nameof(EmissiveCapability.EmissiveDistortion), x => x.EmissiveDistortion.TexturePath = "other.dds");
            yield return Case(nameof(EmissiveCapability.EmissiveDirection), x => x.EmissiveDirection = new Vector2(1, 0.5f));
            yield return Case(nameof(EmissiveCapability.EmissiveDistortStrength), x => x.EmissiveDistortStrength = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissiveFresnelStrength), x => x.EmissiveFresnelStrength = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissiveTint), x => x.EmissiveTint = new Vector3(1, 1, 1));
            yield return Case(nameof(EmissiveCapability.EmissiveSpeed), x => x.EmissiveSpeed = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissivePulseSpeed), x => x.EmissivePulseSpeed = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissivePulseStrength), x => x.EmissivePulseStrength = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissiveStrength), x => x.EmissiveStrength = 0.5f);
            yield return Case(nameof(EmissiveCapability.EmissiveTiling), x => x.EmissiveTiling = new Vector2(3, 3));
            yield return Case($"{nameof(EmissiveCapability.GradientColours)}[0]", x => x.GradientColours[0] = new Vector3(0.5f));
            yield return Case($"{nameof(EmissiveCapability.GradientColours)}[1]", x => x.GradientColours[1] = new Vector3(0.5f));
            yield return Case($"{nameof(EmissiveCapability.GradientColours)}[2]", x => x.GradientColours[2] = new Vector3(0.5f));
            yield return Case($"{nameof(EmissiveCapability.GradientColours)}[3]", x => x.GradientColours[3] = new Vector3(0.5f));
            yield return Case($"{nameof(EmissiveCapability.GradientTimes)}[0]", x => x.GradientTimes[0] = 0.9f);
            yield return Case($"{nameof(EmissiveCapability.GradientTimes)}[1]", x => x.GradientTimes[1] = 0.9f);
            yield return Case($"{nameof(EmissiveCapability.GradientTimes)}[2]", x => x.GradientTimes[2] = 0.9f);
            yield return Case($"{nameof(EmissiveCapability.GradientTimes)}[3]", x => x.GradientTimes[3] = 0.9f);
        }

        [Test]
        public void Emissive_defaults_are_equal()
        {
            var (result, message) = Compare(new EmissiveCapability(), new EmissiveCapability());

            Assert.That(result, Is.True);
            Assert.That(message, Is.Empty);
        }

        [Test]
        public void Emissive_clone_with_every_value_changed_is_equal()
        {
            var original = CreateNonDefaultEmissive();

            var (result, message) = Compare(original, original.Clone());

            Assert.That(result, Is.True, message);
        }

        [TestCaseSource(nameof(EmissiveChanges))]
        public void Emissive_change_is_detected_and_named(Action<EmissiveCapability> change, string name)
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            change(b);

            var (result, message) = Compare(a, b);

            Assert.That(result, Is.False);
            Assert.That(message, Does.StartWith($"{name} - "));
        }

        [TestCaseSource(nameof(EmissiveChanges))]
        public void Emissive_change_is_detected_in_both_directions(Action<EmissiveCapability> change, string name)
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            change(b);

            Assert.That(Compare(b, a).Result, Is.False);
        }

        [Test]
        public void Emissive_message_names_the_array_element()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            b.GradientColours[2] = Vector3.Zero;
            b.GradientTimes[3] = 0.9f;

            Assert.That(Compare(a, b).Message, Does.StartWith("GradientColours[2] - "));

            b.GradientColours[2] = a.GradientColours[2];
            Assert.That(Compare(a, b).Message, Does.StartWith("GradientTimes[3] - "));
        }

        [Test]
        public void Emissive_message_names_the_property()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            b.EmissiveTiling = Vector2.Zero;

            Assert.That(Compare(a, b).Message, Does.StartWith("EmissiveTiling - "));
        }

        [Test]
        public void Emissive_arrays_of_different_length_are_different()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            b.GradientTimes = [0.1f, 0.2f, 0.3f];

            var (result, message) = Compare(a, b);

            Assert.That(result, Is.False);
            Assert.That(message, Is.EqualTo("GradientTimes - Different lengths (4 vs 3)"));
        }

        [Test]
        public void Emissive_arrays_longer_than_four_are_compared_in_full()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            a.GradientTimes = [0, 1, 2, 3, 4];
            b.GradientTimes = [0, 1, 2, 3, 5];

            Assert.That(Compare(a, b).Message, Does.StartWith("GradientTimes[4] - "));
        }

        [Test]
        public void Emissive_float_values_within_the_tolerance_are_equal()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            b.GradientTimes[1] += 0.0005f;
            b.GradientColours[1] += new Vector3(0.0005f);
            b.EmissiveStrength += 0.0005f;

            Assert.That(Compare(a, b).Result, Is.True);
        }

        [Test]
        public void Emissive_null_array_is_different_from_an_array()
        {
            var a = CreateNonDefaultEmissive();
            var b = CreateNonDefaultEmissive();
            b.GradientColours = null!;

            Assert.That(Compare(a, b).Result, Is.False);
            Assert.That(Compare(b, a).Result, Is.False);
            Assert.That(Compare(b, CreateNonDefaultEmissive().Also(x => x.GradientColours = null!)).Result, Is.True);
        }

        [Test]
        public void Properties_without_the_attribute_do_not_make_capabilities_different()
        {
            var tintA = new TintCapability();
            var tintB = new TintCapability { UseFactionColours = !tintA.UseFactionColours, DiffuseTintVariation = 5 };
            Assert.That(Compare(tintA, tintB).Result, Is.True);

            var bloodA = new BloodCapability();
            var bloodB = new BloodCapability { PreviewBlood = 1 };
            Assert.That(Compare(bloodA, bloodB).Result, Is.True);

            var metalA = new MetalRoughCapability();
            var metalB = new MetalRoughCapability { ScaleMult = 4 };
            metalB.Distortion.TexturePath = "other.dds";
            Assert.That(Compare(metalA, metalB).Result, Is.True);
        }

        [Test]
        public void Inherited_properties_are_compared()
        {
            var a = new MetalRoughCapability { UseAlpha = false };
            var b = new MetalRoughCapability { UseAlpha = true };

            var (result, message) = Compare(a, b);

            Assert.That(result, Is.False);
            Assert.That(message, Does.StartWith("UseAlpha - "));
        }

        [Test]
        public void Advanced_messages_name_the_property_that_differs()
        {
            var a = new AdvancedMaterialCapability();

            Assert.That(Compare(a, new AdvancedMaterialCapability { UseDecal = true }).Message, Does.StartWith("UseDecal - "));
            Assert.That(Compare(a, new AdvancedMaterialCapability { UseSkin = true }).Message, Does.StartWith("UseSkin - "));
            Assert.That(Compare(a, new AdvancedMaterialCapability { UseDirt = false }).Message, Does.StartWith("UseDirt - "));
            Assert.That(Compare(a, new AdvancedMaterialCapability { UvScale = new Vector2(5) }).Message, Does.StartWith("UvScale - "));
            Assert.That(Compare(a, new AdvancedMaterialCapability { TextureTransform = new Vector4(1) }).Message, Does.StartWith("TextureTransform - "));

            var decal = new AdvancedMaterialCapability();
            decal.DecalMask.TexturePath = "other.dds";
            Assert.That(Compare(a, decal).Message, Does.StartWith("DecalMask - "));
        }

        [Test]
        public void SpecGloss_and_Blood_textures_and_values_are_compared()
        {
            var spec = new SpecGlossCapability();
            spec.GlossMap.TexturePath = "other.dds";
            Assert.That(Compare(new SpecGlossCapability(), spec).Message, Does.StartWith("GlossMap - "));

            Assert.That(Compare(new BloodCapability(), new BloodCapability { UseBlood = false }).Message, Does.StartWith("UseBlood - "));
            Assert.That(Compare(new BloodCapability(), new BloodCapability { UvScale = new Vector2(3) }).Message, Does.StartWith("UvScale - "));
            var blood = new BloodCapability();
            blood.BloodMask.TexturePath = "other.dds";
            Assert.That(Compare(new BloodCapability(), blood).Message, Does.StartWith("BloodMask - "));
        }

        [Test]
        public void Capabilities_of_different_types_throw()
        {
            Assert.Throws<InvalidOperationException>(() => Compare(new MetalRoughCapability(), new SpecGlossCapability()));
            Assert.Throws<InvalidOperationException>(() => Compare(new TintCapability(), new AnimationCapability()));
        }

        [Test]
        public void Capabilities_without_compared_properties_are_always_equal()
        {
            Assert.That(Compare(new AnimationCapability(), new AnimationCapability { ApplyAnimation = true }).Result, Is.True);
            Assert.That(Compare(new CommonShaderParametersCapability(), new CommonShaderParametersCapability()).Result, Is.True);
        }

        static IEnumerable<Type> CapabilityTypes() => typeof(ICapability).Assembly.GetTypes()
            .Where(x => x.IsAbstract == false && x.IsClass && typeof(ICapability).IsAssignableFrom(x));

        [TestCaseSource(nameof(CapabilityTypes))]
        public void Every_capability_has_only_supported_compared_properties(Type type)
        {
            Assert.DoesNotThrow(() => CapabilityComparer.GetComparedProperties(type));
        }

        [TestCaseSource(nameof(CapabilityTypes))]
        public void Capability_equals_its_own_clone(Type type)
        {
            var cap = (ICapability)Activator.CreateInstance(type)!;

            var (result, message) = Compare(cap, cap.Clone());

            Assert.That(result, Is.True, message);
        }

        // Properties that are deliberately not part of the comparison. Any other property of a supported type must be marked [UseForEqualCompare]
        static readonly HashSet<string> s_excludedTypes = [nameof(TintCapability), nameof(AnimationCapability), nameof(CommonShaderParametersCapability)];
        static readonly HashSet<string> s_excludedProperties =
        [
            $"{nameof(MaterialBaseCapability)}.{nameof(MaterialBaseCapability.ScaleMult)}",
            $"{nameof(MetalRoughCapability)}.{nameof(MetalRoughCapability.Distortion)}",
            $"{nameof(MetalRoughCapability)}.{nameof(MetalRoughCapability.DistortionNoise)}",
            $"{nameof(MetalRoughCapability)}.{nameof(MetalRoughCapability.ApplyBuildingBlend)}",
            $"{nameof(BloodCapability)}.{nameof(BloodCapability.PreviewBlood)}",
        ];

        static object MutateValue(object value) => value switch
        {
            bool x => !x,
            int x => x + 1,
            float x => x + 1,
            string x => x + "_changed",
            Enum x => Enum.GetValues(x.GetType()).Cast<object>().First(y => y.Equals(x) == false),
            Vector2 x => x + new Vector2(1),
            Vector3 x => x + new Vector3(1),
            Vector4 x => x + new Vector4(1),
            TextureInput x => x.Clone().Also(y => y.TexturePath += "_changed"),
            _ => throw new NotSupportedException($"Can not change a {value.GetType()}"),
        };

        // Changes every value of the property, in place when it is an array or texture
        static void Mutate(object capability, PropertyInfo property)
        {
            var value = property.GetValue(capability)!;
            if (value is Array array)
            {
                for (var i = 0; i < array.Length; i++)
                    array.SetValue(MutateValue(array.GetValue(i)!), i);
            }
            else if (value is TextureInput texture)
            {
                texture.TexturePath += "_changed";
            }
            else
            {
                property.SetValue(capability, MutateValue(value));
            }
        }

        static IEnumerable<TestCaseData> ComparedProperties() => CapabilityTypes()
            .SelectMany(type => CapabilityComparer.GetComparedProperties(type).Select(property => new TestCaseData(type, property.Name).SetName($"{type.Name}_{property.Name}_is_compared")));

        [TestCaseSource(nameof(ComparedProperties))]
        public void Changing_a_compared_property_is_detected_and_named(Type type, string propertyName)
        {
            var a = (ICapability)Activator.CreateInstance(type)!;
            var b = (ICapability)Activator.CreateInstance(type)!;
            Mutate(b, type.GetProperty(propertyName)!);

            var (result, message) = Compare(a, b);

            Assert.That(result, Is.False);
            Assert.That(message, Does.StartWith(propertyName));
        }

        [TestCaseSource(nameof(CapabilityTypes))]
        public void Clone_copies_every_compared_property(Type type)
        {
            var original = (ICapability)Activator.CreateInstance(type)!;
            foreach (var property in CapabilityComparer.GetComparedProperties(type))
                Mutate(original, property);

            var (result, message) = Compare(original, original.Clone());

            Assert.That(result, Is.True, message);
        }

        [TestCaseSource(nameof(CapabilityTypes))]
        public void Every_property_that_could_be_compared_is_marked_or_explicitly_excluded(Type type)
        {
            if (s_excludedTypes.Contains(type.Name))
                return;

            var unmarked = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(x => x.CanRead && x.CanWrite && CapabilityComparer.IsSupported(x.PropertyType))
                .Where(x => x.GetCustomAttribute<UseForEqualCompareAttribute>() == null)
                .Select(x => $"{x.DeclaringType!.Name}.{x.Name}")
                .Where(x => s_excludedProperties.Contains(x) == false)
                .ToArray();

            Assert.That(unmarked, Is.Empty, "Mark with [UseForEqualCompare], or add to the exclusions of this test");
        }

        [Test]
        public void Every_emissive_property_is_compared()
        {
            var uncompared = typeof(EmissiveCapability).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(x => x.GetCustomAttribute<UseForEqualCompareAttribute>() == null)
                .Select(x => x.Name)
                .ToArray();

            Assert.That(uncompared, Is.Empty);
        }

        [Test]
        public void Compared_properties_are_listed_base_class_first()
        {
            var names = CapabilityComparer.GetComparedProperties(typeof(MetalRoughCapability)).Select(x => x.Name).ToArray();

            Assert.That(names, Is.EqualTo(new[] { "UseAlpha", "BaseColour", "MaterialMap", "NormalMap", "Mask" }));
        }

        class UnsupportedCapability : MaterialBaseCapability
        {
            [UseForEqualCompare]
            public Matrix Transform { get; set; }

            public override ICapability Clone() => new UnsupportedCapability();
        }

        [Test]
        public void A_compared_property_of_an_unsupported_type_fails_loudly()
        {
            Assert.Throws<NotSupportedException>(() => Compare(new UnsupportedCapability(), new UnsupportedCapability()));
        }
    }

    static class ObjectExtensions
    {
        public static T Also<T>(this T self, Action<T> action)
        {
            action(self);
            return self;
        }
    }
}
