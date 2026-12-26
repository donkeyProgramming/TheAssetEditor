using System.Text.Json;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using GameWorld.Core.Components;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Shared.Ui.BaseDialogs.MathViews;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SceneNodeEditor
{
    public class CapabilitySectionTests
    {
        AssetEditorTestRunner _runner = null!;
        KitbasherViewModel _editor = null!;
        Rmv2MeshNode _mesh = null!;
        CapabilitySectionFactory _factory = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, true);
            _editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(TestFiles.RmvFilePathKarl)!;

            var sceneManager = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            _mesh = sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false)[0];
            _factory = _runner.GetRequiredServiceInCurrentEditorScope<CapabilitySectionFactory>();
        }

        [TearDown]
        public void TearDown() => _runner.Dispose();

        static IEnumerable<FieldViewModel> Fields(CapabilitySectionViewModel section) => section.Rows.SelectMany(x => x.Fields);

        [Test]
        public void Capabilities_without_a_section_have_no_editor()
        {
            Assert.That(_factory.Create(new CommonShaderParametersCapability(), _mesh), Is.Null);
            Assert.That(_factory.Create(new AnimationCapability(), _mesh), Is.Null);
        }

        [Test]
        public void There_is_one_row_for_each_descriptor_row()
        {
            var descriptor = CapabilityDescriptorBuilder.Build(typeof(TintCapability))!;

            var section = _factory.Create(new TintCapability(), _mesh)!;

            Assert.That(section.Rows.Select(x => x.Fields.Count), Is.EqualTo(descriptor.Rows.Select(x => x.Fields.Count)));
            Assert.That(section.Order, Is.EqualTo(descriptor.Order));
        }

        [Test]
        public void Editing_a_float_writes_to_the_capability_and_marks_the_tab_unsaved()
        {
            var capability = new TintCapability();
            var section = _factory.Create(capability, _mesh)!;
            _editor.HasUnsavedChanges = false;

            Fields(section).OfType<FloatFieldViewModel>().Single().Value = 0.5f;

            Assert.That(capability.DiffuseTintVariation, Is.EqualTo(0.5f));
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Editing_one_element_of_an_array_only_changes_that_element()
        {
            var capability = new TintCapability();
            var section = _factory.Create(capability, _mesh)!;
            var colours = Fields(section).Editors<ColourPickerViewModel>().ToList();
            Assert.That(colours, Has.Count.EqualTo(4)); // The tint colour, then the three faction colours

            colours[2].PickedColor = System.Windows.Media.Color.FromRgb(0, 0, 255);

            Assert.That(capability.FactionColours[0], Is.EqualTo(new Microsoft.Xna.Framework.Vector3(1, 0, 0)));
            Assert.That(capability.FactionColours[1].Z, Is.GreaterThan(0.9f));
            Assert.That(capability.FactionColours[1].Y, Is.EqualTo(0));
            Assert.That(capability.FactionColours[2], Is.EqualTo(new Microsoft.Xna.Framework.Vector3(0, 0, 1)));
            Assert.That(capability.DiffuseTintColour, Is.EqualTo(Microsoft.Xna.Framework.Vector3.Zero));
        }

        [Test]
        public void Editing_a_vector_writes_to_the_capability()
        {
            var capability = new TintCapability();
            var section = _factory.Create(capability, _mesh)!;

            Fields(section).Editors<Vector4ViewModel>().First().X.Value = 0.25;

            Assert.That(capability.DiffuseTintMask.X, Is.EqualTo(0.25f));
        }

        [Test]
        public void Toggling_a_flag_enables_the_editors_that_depend_on_it()
        {
            var capability = new AdvancedMaterialCapability { UseDirt = false, UseDecal = false, UseSkin = false };
            var section = _factory.Create(capability, _mesh)!;
            var fields = Fields(section).ToList();
            var useDirt = fields.OfType<BoolFieldViewModel>().First();
            var dirtMap = fields.WithEditor<ShaderTextureViewModel>().First();
            var uvScale = fields.WithEditor<Vector2ViewModel>().Single();

            Assert.That(dirtMap.IsEnabled, Is.False);
            Assert.That(uvScale.IsEnabled, Is.False);
            Assert.That(useDirt.IsEnabled, Is.True);

            useDirt.Value = true;

            Assert.That(capability.UseDirt, Is.True);
            Assert.That(dirtMap.IsEnabled, Is.True);
            Assert.That(uvScale.IsEnabled, Is.True);
        }

        [Test]
        public void A_row_is_enabled_when_any_of_its_editors_is()
        {
            var section = _factory.Create(new AdvancedMaterialCapability { UseDirt = false, UseDecal = false, UseSkin = false }, _mesh)!;

            var disabledRows = section.Rows.Where(x => x.IsEnabled == false).ToList();

            Assert.That(disabledRows, Is.Not.Empty);
            Assert.That(disabledRows.SelectMany(x => x.Fields).All(x => x.IsEnabled == false), Is.True);
        }

        [Test]
        public void The_float_input_is_narrower_when_it_shares_a_row()
        {
            var section = _factory.Create(new EmissiveCapability(), _mesh)!;
            var floats = Fields(section).OfType<FloatFieldViewModel>().ToList();

            Assert.That(floats.Where(x => x.InlineLabel == null).Select(x => x.InputWidth), Is.All.EqualTo(100));
            Assert.That(floats.Where(x => x.InlineLabel != null).Select(x => x.InputWidth), Is.All.EqualTo(50));
        }

        [Test]
        public void Every_label_the_sections_use_exists_in_the_language_file()
        {
            var resources = new LanguageResources("Kitbasher", typeof(KitbasherPlugin).Assembly);
            using var stream = resources.Open("En")!;
            var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;

            var types = new[] { typeof(MetalRoughCapability), typeof(SpecGlossCapability), typeof(AdvancedMaterialCapability), typeof(BloodCapability), typeof(TintCapability), typeof(EmissiveCapability) };
            var missing = new List<string>();
            foreach (var section in types.Select(x => CapabilityDescriptorBuilder.Build(x)!))
            {
                if (strings.ContainsKey(section.TitleKey) == false)
                    missing.Add(section.TitleKey);

                foreach (var row in section.Rows)
                {
                    if (strings.ContainsKey(row.First.LabelKey) == false)
                        missing.Add(row.First.LabelKey);

                    foreach (var inline in row.Fields.Select(x => x.InlineLabelKey).OfType<string>())
                    {
                        if (strings.ContainsKey(inline) == false)
                            missing.Add(inline);
                    }
                }
            }

            Assert.That(missing, Is.Empty);
        }
    }
}
