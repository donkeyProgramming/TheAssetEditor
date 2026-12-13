using Shared.ByteParsing;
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
