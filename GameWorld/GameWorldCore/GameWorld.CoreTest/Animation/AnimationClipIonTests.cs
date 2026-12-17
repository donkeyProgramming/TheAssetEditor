using GameWorld.Core.Animation;
using Shared.ByteParsing;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;

// An ION animation keeps its length in the ION extension: (frames - 1) / frameRate
namespace GameWorld.Core.Test.Animation;

[TestFixture]
internal class AnimationClipIonTests
{
    const int FrameCount = 5;
    const float FrameRate = 30;
    const float IonPlayTime = (FrameCount - 1) / FrameRate;

    [Test]
    public void Constructor_IonAnimation_UsesThePlayTimeOfTheIonExtension()
    {
        var clip = new AnimationClip(CreateIonFile(), CreateSkeleton());

        Assert.That(clip.PlayTimeInSec, Is.EqualTo(IonPlayTime).Within(0.0001f));
    }

    [Test]
    public void ConvertToFileFormat_IonAnimation_KeepsTheFrameRate()
    {
        var skeleton = CreateSkeleton();
        var clip = new AnimationClip(CreateIonFile(), skeleton);

        var saved = clip.ConvertToFileFormat(skeleton);

        Assert.That(saved.Header.FrameRate, Is.EqualTo(FrameRate));
    }

    // An ION file's parts are not packed version 8 parts, so they are not reused as the source of a packed version 8 save
    [Test]
    public void ConvertToFileFormat_Version8WithIonSource_SavesAPlainVersion8File()
    {
        var skeleton = CreateSkeleton();
        var source = CreateIonFile();
        var clip = new AnimationClip(source, skeleton);

        var saved = clip.ConvertToFileFormat(skeleton, 8, source: source);
        var loaded = AnimationFile.Create(new ByteChunk(AnimationFile.ConvertToBytes(saved)));

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Header.Version, Is.EqualTo(8));
            Assert.That(loaded.Header.IonExtension, Is.Null);
            Assert.That(loaded.AnimationParts, Has.Count.EqualTo(1));
            Assert.That(loaded.AnimationParts[0].DynamicFrames, Has.Count.EqualTo(FrameCount));
            Assert.That(loaded.Header.AnimationTotalPlayTimeInSec, Is.EqualTo(IonPlayTime).Within(0.001f));
        });
    }

    static AnimationFile CreateIonFile()
    {
        var file = CreateFile(FrameCount);
        file.Header.Version = 8;
        file.Header.FrameRate = FrameRate;
        file.Header.AnimationTotalPlayTimeInSec = 0;
        file.Header.IonExtension = new AnimationFile.IonHeaderExtension { PlayTimeInSec = IonPlayTime };
        return file;
    }

    static GameSkeleton CreateSkeleton() => new(CreateFile(1), new AnimationPlayer());

    static AnimationFile CreateFile(int frameCount)
    {
        var file = new AnimationFile
        {
            Bones = [new AnimationFile.BoneInfo { Id = 0, Name = "root", ParentId = -1 }],
        };
        file.Header.SkeletonName = "ion_skeleton";
        file.Header.AnimationTotalPlayTimeInSec = 1;

        var part = new AnimationFile.AnimationPart();
        part.TranslationMappings.Add(new AnimationFile.AnimationBoneMapping(0));
        part.RotationMappings.Add(new AnimationFile.AnimationBoneMapping(0));
        for (var i = 0; i < frameCount; i++)
        {
            var frame = new AnimationFile.Frame();
            frame.Transforms.Add(new RmvVector3(i, 0, 0));
            frame.Quaternion.Add(new RmvVector4(0, 0, 0, 1));
            part.DynamicFrames.Add(frame);
        }
        file.AnimationParts.Add(part);
        return file;
    }
}
