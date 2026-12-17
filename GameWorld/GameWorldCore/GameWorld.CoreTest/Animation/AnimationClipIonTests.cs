using GameWorld.Core.Animation;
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
