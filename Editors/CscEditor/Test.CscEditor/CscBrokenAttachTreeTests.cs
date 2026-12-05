using Editors.CscEditor.Data;
using Shared.GameFormats.Esf;

namespace Test.CscEditor
{
    /// <summary>Every vanilla .csc lists each element once in its attach groups. A broken one that lists an element twice,
    /// or an id it doesn't have, in another's place must still open and save (undo snapshots are saves).</summary>
    public class CscBrokenAttachTreeTests
    {
        // Two locators; the attach section lists the first, then attachedSecond in the second's place.
        static (byte[] Bytes, int FirstId, int SecondId) BuildScene(Func<int, int, int> attachedSecond)
        {
            var scratch = CscScene.Load(CscSceneRoundTripTests.BuildEmptySceneBytes());
            scratch.AddElement(CscElementFactory.Create(scratch, CscElementKind.Locator));
            scratch.AddElement(CscElementFactory.Create(scratch, CscElementKind.Locator));
            var first = scratch.Elements[0].Id;
            var second = scratch.Elements[1].Id;

            var fields = CscSceneRoundTripTests.RootFieldsWithTopLevelAttach(scratch, [first, attachedSecond(first, second)]);
            return (CscSceneRoundTripTests.WriteRoot(fields), first, second);
        }

        [Test]
        public void AnElementListedTwiceInAnothersPlace_OpensWithBothAtTheTop_AndSaves()
        {
            var (bytes, first, second) = BuildScene((first, _) => first);

            var scene = CscScene.Load(bytes);

            Assert.That(scene.RootElements.Select(x => x.Id), Is.EqualTo(new[] { first, second }));
            var reloaded = CscScene.Load(CscSceneWriter.Write(scene));
            Assert.That(reloaded.RootElements.Select(x => x.Id), Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void AnUnknownIdInAnElementsPlace_OpensWithTheElementAtTheTop_AndSaves()
        {
            var (bytes, first, second) = BuildScene((_, _) => 999);

            var scene = CscScene.Load(bytes);

            Assert.That(scene.RootElements.Select(x => x.Id), Is.EqualTo(new[] { first, second }));
            var reloaded = CscScene.Load(CscSceneWriter.Write(scene));
            Assert.That(reloaded.RootElements.Select(x => x.Id), Is.EqualTo(new[] { first, second }));
        }
    }
}
