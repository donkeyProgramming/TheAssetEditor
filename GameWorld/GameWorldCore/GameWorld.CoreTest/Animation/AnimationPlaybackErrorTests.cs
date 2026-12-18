using System.Windows.Threading;
using GameWorld.Core.Animation;
using GameWorld.Core.Animation.AnimationChange;
using GameWorld.Core.Components;
using Microsoft.Xna.Framework;
using Moq;
using Shared.Core.Services;
using Shared.GameFormats.Animation;

namespace GameWorld.CoreTest.Animation;

internal class AnimationPlaybackErrorTests
{
    class FailingRule : ILocalSpaceAnimationRule
    {
        public int Calls { get; private set; }
        public void TransformFrameLocalSpace(AnimationFrame frame, int boneId, float time)
        {
            Calls++;
            throw new InvalidOperationException("rule failed");
        }
    }

    static GameSkeleton CreateSkeleton(AnimationPlayer player)
    {
        var file = new AnimationFile { Bones = [new AnimationFile.BoneInfo { Id = 0, ParentId = -1, Name = "root" }] };
        file.Header.SkeletonName = "test";
        var frame = new AnimationFile.Frame();
        frame.Transforms.Add(new(0, 0, 0));
        frame.Quaternion.Add(new(0, 0, 0, 1));
        file.AnimationParts.Add(new AnimationFile.AnimationPart { DynamicFrames = [frame] });
        return new GameSkeleton(file, player);
    }

    [Test]
    public void AnAnimationThatFails_StopsAndIsReportedOnce_AfterTheFrame()
    {
        var player = new AnimationPlayer { IsEnabled = true };
        var skeleton = CreateSkeleton(player);
        player.SetAnimation(new AnimationClip(), skeleton, allowAnimationsFromDifferentSkeletons: true);
        var rule = new FailingRule();
        player.AnimationRules.Add(rule);

        var dialogs = new Mock<IStandardDialogs>();
        var component = new AnimationsContainerComponent(dialogs.Object, new LocalizationManager());
        component.RegisterAnimationPlayer(player, "player");

        component.Update(new GameTime());
        dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never, "the frame is still being drawn");
        component.Update(new GameTime());
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

        Assert.That(rule.Calls, Is.EqualTo(1));
        Assert.That(player.AnimationClip, Is.Null);
        dialogs.Verify(x => x.ShowExceptionWindow(It.Is<Exception>(e => e.Message == "rule failed"), It.IsAny<string>()), Times.Once);
    }

    [Test]
    public void CurrentFrameWithZeroDuration_DoesNotDivideByZero()
    {
        var player = new AnimationPlayer { IsEnabled = true };
        var skeleton = CreateSkeleton(player);
        var clip = new AnimationClip
        {
            PlayTimeInSec = 0,
        };

        Assert.DoesNotThrow(() =>
        {
            player.SetAnimation(clip, skeleton, allowAnimationsFromDifferentSkeletons: true);
            player.CurrentFrame = 1;
        });
        Assert.That(player.FrameCount(), Is.EqualTo(0));
    }
}
