using Editors.CscEditor.Data;

namespace Test.CscEditor
{
    public class CscNewSceneTests
    {
        [Test]
        public void A_new_scene_loads_takes_an_element_and_saves()
        {
            var scene = CscScene.Load(CscScene.CreateEmpty());
            Assert.That(scene.RootVersion, Is.EqualTo(6));
            Assert.That(scene.Elements, Is.Empty);
            Assert.That(scene.Duration, Is.EqualTo(10));

            scene.AddElement(CscElementFactory.Create(scene, CscElementKind.Locator));
            var reloaded = CscScene.Load(CscSceneWriter.Write(scene));

            Assert.That(reloaded.Elements, Has.Count.EqualTo(1));
            Assert.That(reloaded.Elements[0].Kind, Is.EqualTo(CscElementKind.Locator));
        }
    }
}
