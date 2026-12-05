using AnimationEditor.MountAnimationCreator.Services;
using Editors.RiderAnimationEditor;
using GameWorld.Core.Animation;
using Microsoft.Xna.Framework;
using Shared.Core.PackFiles;
using Test.TestingUtility.Shared;
using static Test.TestingUtility.Shared.VanillaRiders;

namespace Test.RiderAnimationEditor
{
    // The two vanilla riders are different performances, so they're compared on the pelvis; a round trip exactly
    public class RiderAttachmentConverterTests
    {
        // Slots where the two vanilla riders do the same thing, so their poses are comparable
        static readonly string[] Locomotion = ["STAND", "WALK_1", "RUN_1", "CHARGE", "TURN_LEFT_90"];
        static readonly string[] Slots = [.. Locomotion, "ATTACK_1", "COMBAT_IDLE_1"];

        // Disposing it disposes the runner the packs were loaded into
        record Pair(AssetEditorTestRunner Runner, GameSkeleton Rider, GameSkeleton Mount, AnimationClip MountClip, AnimationClip Attached, AnimationClip Synchronized, RiderAttachmentConverter Converter) : IDisposable
        {
            public void Dispose() => Runner.Dispose();
        }

        static Pair Load(string slot)
        {
            var runner = VanillaRiders.Load(new RiderAnimationEditorPlugin());
            var pfs = runner.PackFileService;
            var rider = Skeleton(pfs, @"animations\skeletons\humanoid01.anim");
            var mount = Skeleton(pfs, @"animations\skeletons\horse01.anim");
            var tech = Skeleton(pfs, TechSkeleton);
            var mountClip = SlotClip(pfs, Set(pfs, MountSet), slot, mount);
            var attached = SlotClip(pfs, Set(pfs, AttachedSet), "RIDER_" + slot, rider);
            var synchronized = SlotClip(pfs, Set(pfs, SynchronizedSet), "RIDER_" + slot, rider);
            return new Pair(runner, rider, mount, mountClip, attached, synchronized, new RiderAttachmentConverter(rider, mount, mountClip, tech, tech.GetBoneIndexByName(AttachBone)));
        }

        [TestCaseSource(nameof(Locomotion))]
        public void AttachedToSynchronized_SitsWhereTheVanillaSynchronizedRiderSits(string slot)
        {
            using var p = Load(slot);
            var converted = p.Converter.ToSynchronized(p.Attached);
            var pelvis = p.Rider.GetBoneIndexByName("root");

            var frames = Math.Min(converted.DynamicFrames.Count, p.Synchronized.DynamicFrames.Count);
            for (var f = 0; f < frames; f++)
            {
                Assert.That((World(p.Rider, converted, f, pelvis) - World(p.Rider, p.Synchronized, f, pelvis)).Length(), Is.LessThan(0.1f), $"pelvis, frame {f}");
                Assert.That(World(p.Rider, converted, f, 0).Y, Is.EqualTo(0).Within(1e-4), $"animroot on the ground, frame {f}");
            }
            Assert.That(RiderAttachmentConverter.IsAttached(converted), Is.False);
        }

        [TestCaseSource(nameof(Locomotion))]
        public void SynchronizedToAttached_SitsWhereTheVanillaAttachedRiderSits(string slot)
        {
            using var p = Load(slot);
            var converted = p.Converter.ToAttached(p.Synchronized);
            var pelvis = p.Rider.GetBoneIndexByName("root");

            var frames = Math.Min(converted.DynamicFrames.Count, p.Attached.DynamicFrames.Count);
            for (var f = 0; f < frames; f++)
                Assert.That((World(p.Rider, converted, f, pelvis) - World(p.Rider, p.Attached, f, pelvis)).Length(), Is.LessThan(0.1f), $"pelvis, frame {f}");
            Assert.That(RiderAttachmentConverter.IsAttached(converted), Is.True);
        }

        // Animroot can't come back from attached, which keeps it at the origin, so vanilla's own wandering
        // synchronized animroot is lost. The rebuilt one follows the mount's; every other bone comes back.
        [TestCaseSource(nameof(Slots))]
        public void RoundTrip_KeepsEveryBoneButAnimroot(string slot)
        {
            using var p = Load(slot);
            foreach (var (original, back) in new[] {
                (p.Attached, p.Converter.ToAttached(p.Converter.ToSynchronized(p.Attached))),
                (p.Synchronized, p.Converter.ToSynchronized(p.Converter.ToAttached(p.Synchronized))) })
            {
                // Vanilla stores animroot and its children slightly off unit length, which no rewritten pose keeps
                var normalised = original.Clone();
                foreach (var frame in normalised.DynamicFrames)
                    foreach (var bone in p.Rider.GetDirectChildBones(0).Append(0))
                        frame.Rotation[bone] = Quaternion.Normalize(frame.Rotation[bone]);

                for (var f = 0; f < normalised.DynamicFrames.Count; f++)
                    for (var bone = 1; bone < p.Rider.BoneCount; bone++)
                        Assert.That((World(p.Rider, normalised, f, bone) - World(p.Rider, back, f, bone)).Length(), Is.LessThan(1e-4f), $"{p.Rider.BoneNames[bone]}, frame {f}");
            }
        }

        [Test]
        public void IsAttached_TellsTheVanillaSetsApart()
        {
            using var p = Load("STAND");
            Assert.That(RiderAttachmentConverter.IsAttached(p.Attached), Is.True);
            Assert.That(RiderAttachmentConverter.IsAttached(p.Synchronized), Is.False);
        }

        [TestCase("RIDER_DEATH_STAND_1", true)]
        [TestCase("RIDER_COMBAT_12", true)]
        [TestCase("RIDER_COMBAT_IDLE_1", false)]
        [TestCase("RIDER_COMBAT_READY", false)]
        [TestCase("RIDER_RUN_1", false)]
        public void StaysSynchronized(string slot, bool expected) => Assert.That(RiderAttachmentConverter.StaysSynchronized(slot), Is.EqualTo(expected));
    }
}
