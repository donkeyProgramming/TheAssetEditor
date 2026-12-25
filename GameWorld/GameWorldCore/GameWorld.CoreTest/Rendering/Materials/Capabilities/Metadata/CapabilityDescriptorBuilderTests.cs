using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Test.Rendering.Materials.Capabilities.Metadata
{
    [TestFixture]
    public class CapabilityDescriptorBuilderTests
    {
        // One string per row, with the fields on it separated by commas
        static string[] Rows(Type capability) => CapabilityDescriptorBuilder.Build(capability)!.Rows
            .Select(row => string.Join(",", row.Fields.Select(field => field.Name)))
            .ToArray();

        static FieldDescriptor Field(Type capability, string name) => CapabilityDescriptorBuilder.Build(capability)!.Rows
            .SelectMany(x => x.Fields)
            .Single(x => x.Name == name);

        static string[] EnabledBy(Type capability, string name) => Field(capability, name).EnabledWhen.Select(x => x.Name).ToArray();

        [Test]
        public void Capabilities_without_a_section_are_not_editable()
        {
            Assert.That(CapabilityDescriptorBuilder.Build(typeof(CommonShaderParametersCapability)), Is.Null);
            Assert.That(CapabilityDescriptorBuilder.Build(typeof(AnimationCapability)), Is.Null);
        }

        [Test]
        public void The_sections_are_ordered_by_the_attribute()
        {
            var types = new[] { typeof(MetalRoughCapability), typeof(SpecGlossCapability), typeof(AdvancedMaterialCapability), typeof(BloodCapability), typeof(TintCapability), typeof(EmissiveCapability) };

            var orders = types.Select(x => CapabilityDescriptorBuilder.Build(x)!.Order).ToArray();

            Assert.That(orders, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
        }

        [Test]
        public void MetalRough_shows_alpha_and_the_textures()
        {
            Assert.That(Rows(typeof(MetalRoughCapability)), Is.EqualTo(new[] { "UseAlpha", "BaseColour", "MaterialMap", "NormalMap", "Mask" }));
        }

        [Test]
        public void SpecGloss_shows_alpha_and_the_textures()
        {
            Assert.That(Rows(typeof(SpecGlossCapability)), Is.EqualTo(new[] { "UseAlpha", "DiffuseMap", "SpecularMap", "GlossMap", "NormalMap", "Mask" }));
        }

        [Test]
        public void Advanced_shows_the_toggles_first()
        {
            Assert.That(Rows(typeof(AdvancedMaterialCapability)), Is.EqualTo(new[]
            {
                "UseDirt", "UseDecal", "UseSkin", "DirtMap", "DirtMask", "SkinMask", "DecalMask", "UvScale", "TextureTransform"
            }));
        }

        [Test]
        public void Advanced_enables_the_editors_from_the_toggles()
        {
            var type = typeof(AdvancedMaterialCapability);

            Assert.That(EnabledBy(type, "UseDirt"), Is.Empty);
            Assert.That(EnabledBy(type, "DirtMap"), Is.EqualTo(new[] { "UseDirt" }));
            Assert.That(EnabledBy(type, "DirtMask"), Is.EqualTo(new[] { "UseDirt" }));
            Assert.That(EnabledBy(type, "SkinMask"), Is.EqualTo(new[] { "UseSkin" }));
            Assert.That(EnabledBy(type, "DecalMask"), Is.EqualTo(new[] { "UseDecal" }));
            Assert.That(EnabledBy(type, "UvScale"), Is.EqualTo(new[] { "UseDirt", "UseSkin" }));
            Assert.That(EnabledBy(type, "TextureTransform"), Is.EqualTo(new[] { "UseDecal" }));
        }

        [Test]
        public void Advanced_uv_scale_is_enabled_by_either_dirt_or_skin()
        {
            var capability = new AdvancedMaterialCapability { UseDirt = false, UseSkin = false };
            var uvScale = Field(typeof(AdvancedMaterialCapability), "UvScale");
            Assert.That(uvScale.IsEnabled(capability), Is.False);

            capability.UseSkin = true;
            Assert.That(uvScale.IsEnabled(capability), Is.True);

            capability.UseSkin = false;
            capability.UseDirt = true;
            Assert.That(uvScale.IsEnabled(capability), Is.True);
        }

        [Test]
        public void Blood_hides_the_preview_value()
        {
            Assert.That(Rows(typeof(BloodCapability)), Is.EqualTo(new[] { "UseBlood", "UvScale", "BloodMask" }));
        }

        [Test]
        public void Tint_shares_rows_and_shows_each_faction_colour()
        {
            Assert.That(Rows(typeof(TintCapability)), Is.EqualTo(new[]
            {
                "ApplyCapability",
                "DiffuseTintMask",
                "DiffuseTintColour,DiffuseTintVariation",
                "UseFactionColours,FactionColours[0],FactionColours[1],FactionColours[2]",
                "Faction3Mask",
            }));
        }

        [Test]
        public void Tint_labels_the_extra_field_on_a_row_and_not_the_colours()
        {
            var section = CapabilityDescriptorBuilder.Build(typeof(TintCapability))!;
            var tintRow = section.Rows[2];
            var factionRow = section.Rows[3];

            Assert.That(tintRow.Fields[0].LabelKey, Is.EqualTo("KitbashTool.TintView.TintColour"));
            Assert.That(tintRow.Fields[0].InlineLabelKey, Is.Null);
            Assert.That(tintRow.Fields[1].InlineLabelKey, Is.EqualTo("KitbashTool.TintView.Variation"));
            Assert.That(factionRow.Fields.Select(x => x.InlineLabelKey), Is.All.Null);
            Assert.That(factionRow.First.LabelKey, Is.EqualTo("KitbashTool.TintView.UseFactionColours"));
        }

        [Test]
        public void Emissive_puts_each_gradient_colour_and_time_on_a_row()
        {
            Assert.That(Rows(typeof(EmissiveCapability)), Is.EqualTo(new[]
            {
                "Emissive", "EmissiveDistortion", "EmissiveDirection", "EmissiveDistortStrength", "EmissiveFresnelStrength", "EmissiveTint",
                "GradientColours[0],GradientTimes[0]",
                "GradientColours[1],GradientTimes[1]",
                "GradientColours[2],GradientTimes[2]",
                "GradientColours[3],GradientTimes[3]",
                "EmissiveSpeed", "EmissivePulseSpeed", "EmissivePulseStrength", "EmissiveStrength", "EmissiveTiling",
            }));
        }

        [Test]
        public void Emissive_numbers_the_gradient_labels_from_one()
        {
            var section = CapabilityDescriptorBuilder.Build(typeof(EmissiveCapability))!;
            var gradientRows = section.Rows.Where(x => x.First.Property.Name == nameof(EmissiveCapability.GradientColours)).ToList();

            Assert.That(gradientRows.Select(x => x.First.LabelKey), Is.EqualTo(new[]
            {
                "KitbashTool.Emissive.Gradient1", "KitbashTool.Emissive.Gradient2", "KitbashTool.Emissive.Gradient3", "KitbashTool.Emissive.Gradient4"
            }));
            Assert.That(gradientRows.Select(x => x.Fields[1].InlineLabelKey), Is.All.EqualTo("KitbashTool.Emissive.Time"));
        }

        [Test]
        public void Fields_use_the_property_name_as_the_label_unless_overridden()
        {
            Assert.That(Field(typeof(MetalRoughCapability), "BaseColour").LabelKey, Is.EqualTo("KitbashTool.MetalRough.BaseColour"));
            Assert.That(Field(typeof(BloodCapability), "UseBlood").LabelKey, Is.EqualTo("KitbashTool.BloodView.ReceivesBlood"));
            Assert.That(Field(typeof(EmissiveCapability), "EmissiveSpeed").LabelKey, Is.EqualTo("KitbashTool.Emissive.Speed"));
        }

        [Test]
        public void Field_kinds_follow_the_property_types()
        {
            Assert.That(Field(typeof(MetalRoughCapability), "UseAlpha").Kind, Is.EqualTo(FieldKind.Bool));
            Assert.That(Field(typeof(MetalRoughCapability), "BaseColour").Kind, Is.EqualTo(FieldKind.Texture));
            Assert.That(Field(typeof(BloodCapability), "UvScale").Kind, Is.EqualTo(FieldKind.Vector2));
            Assert.That(Field(typeof(TintCapability), "DiffuseTintMask").Kind, Is.EqualTo(FieldKind.Vector4));
            Assert.That(Field(typeof(TintCapability), "DiffuseTintColour").Kind, Is.EqualTo(FieldKind.Colour));
            Assert.That(Field(typeof(TintCapability), "DiffuseTintVariation").Kind, Is.EqualTo(FieldKind.Float));
            Assert.That(Field(typeof(TintCapability), "FactionColours[1]").Kind, Is.EqualTo(FieldKind.Colour));
        }

        [Test]
        public void Array_fields_read_and_write_their_own_element()
        {
            var capability = new TintCapability();
            var second = Field(typeof(TintCapability), "FactionColours[1]");

            second.SetValue(capability, new Vector3(0.1f, 0.2f, 0.3f));

            Assert.That(second.GetValue(capability), Is.EqualTo(new Vector3(0.1f, 0.2f, 0.3f)));
            Assert.That(capability.FactionColours[0], Is.EqualTo(new Vector3(1, 0, 0)));
            Assert.That(capability.FactionColours[1], Is.EqualTo(new Vector3(0.1f, 0.2f, 0.3f)));
        }

        [Test]
        public void Plain_fields_read_and_write_the_property()
        {
            var capability = new MetalRoughCapability();
            var alpha = Field(typeof(MetalRoughCapability), "UseAlpha");

            alpha.SetValue(capability, true);

            Assert.That(capability.UseAlpha, Is.True);
            Assert.That(alpha.GetValue(capability), Is.EqualTo(true));
        }

        [MaterialSection("Test.Section", 0)]
        class BaseWithProperties
        {
            public bool BaseFirst { get; set; }
            public float BaseSecond { get; set; }
        }

        [MaterialSection("Test.Section", 0)]
        class DerivedWithProperties : BaseWithProperties
        {
            public Vector2 Third { get; set; }
            public string Unsupported { get; set; } = "";
            public int AlsoUnsupported { get; set; }
            [HideInEditor] public bool Hidden { get; set; }
            public float Fourth { get; set; }
        }

        [Test]
        public void Properties_are_ordered_base_class_first_then_by_declaration_and_unsupported_types_are_skipped()
        {
            Assert.That(Rows(typeof(DerivedWithProperties)), Is.EqualTo(new[] { "BaseFirst", "BaseSecond", "Third", "Fourth" }));
        }

        [MaterialSection("Test.Section", 0)]
        class BadEnabledWhen
        {
            public float Value { get; set; }

            [EnabledWhen(nameof(Value))]
            public float Other { get; set; }
        }

        [Test]
        public void Enabled_when_must_name_a_bool_property()
        {
            Assert.Throws<InvalidOperationException>(() => CapabilityDescriptorBuilder.Build(typeof(BadEnabledWhen)));
        }
    }
}
