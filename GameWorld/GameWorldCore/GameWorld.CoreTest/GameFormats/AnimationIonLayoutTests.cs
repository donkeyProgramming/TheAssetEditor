using Shared.ByteParsing;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;
using static Shared.GameFormats.Animation.AnimationFile;

namespace GameWorld.Core.Test.GameFormats;

public class AnimationIonLayoutTests
{
    [Test]
    public void IonVersion8_RoundTripsExtensionAndVersion7Body()
    {
        var source = IonFile(playTime: 0.5f, compatibleSkeletons: ["skeleton_b", "skeleton_c"]);

        var bytes = AnimationFile.ConvertToBytes(source);
        var loaded = AnimationFile.Create(new ByteChunk(bytes));

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Header.Version, Is.EqualTo(8));
            Assert.That(loaded.Header.AnimationTotalPlayTimeInSec, Is.EqualTo(0));
            Assert.That(loaded.Header.IonExtension, Is.Not.Null);
            Assert.That(loaded.Header.IonExtension!.PlayTimeInSec, Is.EqualTo(0.5f));
            Assert.That(loaded.Header.IonExtension.CompatibleSkeletonNames, Is.EqualTo(new[] { "skeleton_b", "skeleton_c" }));
            Assert.That(loaded.AnimationParts, Has.Count.EqualTo(1));
            Assert.That(loaded.AnimationParts[0].StaticFrame!.Transforms, Has.Count.EqualTo(1));
            Assert.That(loaded.AnimationParts[0].DynamicFrames, Has.Count.EqualTo(2));
            Assert.That(AnimationFile.ConvertToBytes(loaded), Is.EqualTo(bytes));
        });
    }

    [Test]
    public void PackedVersion8_WithNoBones_IsNotMistakenForIon()
    {
        // Bone count 0 is followed by the non-zero v8 unknown value, so the zero block that marks ION is absent
        var source = new AnimationFile
        {
            Header = new AnimationHeader { Version = 8, SkeletonName = "skeleton_a", AnimationTotalPlayTimeInSec = 1 },
            Bones = [],
            AnimationParts = [new AnimationPart { DeclaredFrameCount = 3 }],
        };

        var bytes = AnimationFile.ConvertToBytes(source);
        var loaded = AnimationFile.Create(new ByteChunk(bytes));

        Assert.That(loaded.Header.IonExtension, Is.Null);
        Assert.That(AnimationFile.ConvertToBytes(loaded), Is.EqualTo(bytes));
    }

    // The ION block is only valid under the ION header, so converting drops it and keeps its play time
    [TestCase(5u)]
    [TestCase(6u)]
    [TestCase(7u)]
    [TestCase(8u)]
    public void IonAnimation_ConvertedToAnotherVersion_SavesWithoutTheIonExtension(uint version)
    {
        var source = IonFile(playTime: 0.5f, compatibleSkeletons: ["skeleton_b"]);

        source.ConvertToVersion(version, source);
        var bytes = AnimationFile.ConvertToBytes(source);
        var loaded = AnimationFile.Create(new ByteChunk(bytes));

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Header.Version, Is.EqualTo(version));
            Assert.That(loaded.Header.IonExtension, Is.Null);
            Assert.That(loaded.Header.AnimationTotalPlayTimeInSec, Is.EqualTo(0.5f));
        });
    }

    // The skeleton list makes the header as long as the file wants, so the 512 bytes the preview reads can run out
    [Test]
    public void GetAnimationHeader_FromPackFile_ReadsAnIonSkeletonListLongerThanTheFirst512Bytes()
    {
        var names = Enumerable.Range(0, 20).Select(i => new string((char)('a' + i), 22)).ToArray();
        var bytes = AnimationFile.ConvertToBytes(IonFile(playTime: 0.5f, compatibleSkeletons: names));

        var header = AnimationFile.GetAnimationHeader(PackFile.CreateFromBytes("long_list.anim", bytes));

        Assert.Multiple(() =>
        {
            Assert.That(header.IonExtension, Is.Not.Null);
            Assert.That(header.IonExtension!.CompatibleSkeletonNames, Is.EqualTo(names));
            Assert.That(header.IonExtension.PlayTimeInSec, Is.EqualTo(0.5f));
        });
    }

    // With less than the ION block's zeros left in the first 512 bytes, there is no telling an ION file from a WH3 one
    [Test]
    public void GetAnimationHeader_FromPackFile_FindsTheIonExtensionWhenTheHeaderEndsJustBeforeThe512ByteLimit()
    {
        var source = IonFile(playTime: 0.5f, compatibleSkeletons: ["skeleton_b"]);
        source.Header.SkeletonName = new string('s', 512 - 10 - 18);   // 18 bytes of fixed header fields, leaving 10 of the 512
        var bytes = AnimationFile.ConvertToBytes(source);

        var header = AnimationFile.GetAnimationHeader(PackFile.CreateFromBytes("edge.anim", bytes));

        Assert.That(header.IonExtension, Is.Not.Null);
    }

    static AnimationFile IonFile(float playTime, string[] compatibleSkeletons)
    {
        var part = new AnimationPart
        {
            TranslationMappings = [new AnimationBoneMapping(10000), new AnimationBoneMapping(0)],
            RotationMappings = [new AnimationBoneMapping(10000), new AnimationBoneMapping(0)],
            StaticFrame = new Frame
            {
                Transforms = [new RmvVector3(1, 2, 3)],
                Quaternion = [new RmvVector4(0, 0, 0, 1)],
            },
            DynamicFrames =
            [
                new Frame { Transforms = [new RmvVector3(4, 5, 6)], Quaternion = [new RmvVector4(0, 0, 1, 0)] },
                new Frame { Transforms = [new RmvVector3(7, 8, 9)], Quaternion = [new RmvVector4(0, 1, 0, 0)] },
            ],
        };

        return new AnimationFile
        {
            Header = new AnimationHeader
            {
                Version = 8,
                Subversion = 2,
                FrameRate = 30,
                SkeletonName = "skeleton_a",
                IonExtension = new IonHeaderExtension { PlayTimeInSec = playTime, CompatibleSkeletonNames = [.. compatibleSkeletons] },
            },
            Bones =
            [
                new BoneInfo { Name = "root", Id = 0, ParentId = -1 },
                new BoneInfo { Name = "child", Id = 1, ParentId = 0 },
            ],
            AnimationParts = [part],
        };
    }
}
