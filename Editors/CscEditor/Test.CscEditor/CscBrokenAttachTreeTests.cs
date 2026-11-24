using Editors.CscEditor.Data;
using Shared.GameFormats.Esf;

namespace Test.CscEditor
{
    /// <summary>Every vanilla .csc lists each element once in its attach groups. A broken one can list an element twice,
    /// or an id it doesn't have, in another's place: it used to open but never save, and every edit said it couldn't be
    /// undone (undo snapshots are saves).</summary>
    public class CscBrokenAttachTreeTests
    {
        // Two locators; the attach section lists the first, then attachedSecond in the second's place.
        static (byte[] Bytes, int FirstId, int SecondId) BuildScene(Func<int, int, int> attachedSecond)
        {
            var scratch = CscScene.Load(BuildEmptySceneBytes());
            scratch.AddElement(CscElementFactory.Create(scratch, CscElementKind.Locator));
            scratch.AddElement(CscElementFactory.Create(scratch, CscElementKind.Locator));
            var first = scratch.Elements[0].Id;
            var second = scratch.Elements[1].Id;

            var fields = new List<EsfNode>(scratch.HeaderFields) { EsfNode.Leaf(EsfNodeKind.U32, 2u, optimized: true) };
            foreach (var element in scratch.Elements)
            {
                fields.Add(EsfNode.Leaf(EsfNodeKind.Ascii, element.GroupLabel));
                fields.AddRange(element.Records);
            }

            fields.Add(EsfNode.Leaf(EsfNodeKind.U32, 1u, optimized: true));                    // attach group count
            fields.Add(EsfNode.Leaf(EsfNodeKind.U32, unchecked((uint)-1), optimized: true));  // parent -1
            fields.Add(EsfNode.Leaf(EsfNodeKind.U32, 2u, optimized: true));                    // child count
            foreach (var id in new[] { first, attachedSecond(first, second) })
            {
                fields.Add(EsfNode.Leaf(EsfNodeKind.U32, (uint)id, optimized: true));
                fields.Add(EsfNode.NewRecord("ATTACH_TO_PARAMETERS", 0, EsfRecordFlags.IsRecordNode,
                    [[EsfNode.Leaf(EsfNodeKind.U32, unchecked((uint)-1), optimized: true)]]));
            }

            return (Write(fields), first, second);
        }

        static byte[] BuildEmptySceneBytes()
        {
            var fields = new List<EsfNode>
            {
                EsfNode.Leaf(EsfNodeKind.F32, 20f),
                EsfNode.Leaf(EsfNodeKind.Coord3d, new Coord3d(0, 0, 0)),
                EsfNode.Leaf(EsfNodeKind.F32, 0f),
                EsfNode.Leaf(EsfNodeKind.Ascii, ""),
                EsfNode.Leaf(EsfNodeKind.F32, 0f),
                EsfNode.Leaf(EsfNodeKind.Ascii, ""),
                EsfNode.Leaf(EsfNodeKind.U32, 0u, optimized: true),
                EsfNode.Leaf(EsfNodeKind.Coord3d, new Coord3d(0, 0, 0)),
                EsfNode.Leaf(EsfNodeKind.Coord3d, new Coord3d(0, 0, 0)),
                EsfNode.Leaf(EsfNodeKind.F32, 1f),
                EsfNode.Leaf(EsfNodeKind.U32, 0u, optimized: true),
                EsfNode.Leaf(EsfNodeKind.U32, 0u, optimized: true),
            };
            return Write(fields);
        }

        static byte[] Write(List<EsfNode> rootFields)
        {
            var doc = new EsfDocument
            {
                Signature = EsfSignature.Caab,
                Unknown1 = 0,
                CreationDate = 123456,
                Root = EsfNode.NewRecord("ROOT", 5, EsfRecordFlags.IsRecordNode, [rootFields]),
            };
            using var stream = new MemoryStream();
            EsfWriter.Write(doc, stream);
            return stream.ToArray();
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
            Assert.DoesNotThrow(() => CscSceneWriter.Write(scene));
        }
    }
}
