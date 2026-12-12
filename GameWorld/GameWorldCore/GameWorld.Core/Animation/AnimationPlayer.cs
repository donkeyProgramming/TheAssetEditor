using GameWorld.Core.Animation.AnimationChange;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameWorld.Core.Animation
{
    public class AnimationFrame
    {
        public class BoneKeyFrame
        {
            public int BoneIndex { get; set; }
            public int ParentBoneIndex { get; set; }
            public Quaternion Rotation { get; set; }
            public Vector3 Translation { get; set; }
            public Vector3 Scale { get; set; }
            public Matrix WorldTransform { get; set; }

            public void ComputeWorldMatrixFromComponents()
            {
                var rotation = Rotation;
                var translation = Translation;
                var scale = Scale;
                WorldTransform = Matrix.CreateScale(scale) * Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(translation);
            }
        }

        public List<BoneKeyFrame> BoneTransforms = new List<BoneKeyFrame>();


        public Matrix GetSkeletonAnimatedWorld(GameSkeleton gameSkeleton, int boneIndex)
        {
            var output = gameSkeleton.GetWorldTransform(boneIndex) * BoneTransforms[boneIndex].WorldTransform;
            return output;
        }

        public Matrix GetSkeletonAnimatedWorldDiff(GameSkeleton gameSkeleton, int boneIndex0, int boneIndex1)
        {
            var bone0Transform = GetSkeletonAnimatedWorld(gameSkeleton, boneIndex0);
            var bone1Transform = GetSkeletonAnimatedWorld(gameSkeleton, boneIndex1);

            return bone1Transform * Matrix.Invert(bone0Transform);
        }

        public int GetParentBoneIndex(GameSkeleton gameSkeleton, int boneIndex)
        {
            return BoneTransforms[boneIndex].ParentBoneIndex;
        }
    }


    public delegate void FrameChanged(int currentFrame);
    public class AnimationPlayer
    {
        private static readonly ILogger _logger = Logging.Create<AnimationPlayer>();

        public event FrameChanged OnFrameChanged;

        GameSkeleton _skeleton;
        TimeSpanExtension _timeSinceStart;
        AnimationFrame _currentAnimFrame;
        AnimationClip _animationClip;
        GameSkeleton Skeleton { get { return _skeleton; } }
        public AnimationClip AnimationClip { get { return _animationClip; } }

        public bool IsPlaying { get; private set; } = true;
        public bool IsEnabled { get; set; } = false;
        public bool LoopAnimation { get; set; } = true;
        public bool MarkedForRemoval { get; set; } = false;

        private Exception? _playbackError;
        private bool _hasPlaybackFailed;

        public List<IAnimationChangeRule> AnimationRules { get; set; } = new List<IAnimationChangeRule>();

        private int TimeUsToFrame(long timeUs)
        {
            var frameCount = FrameCount();
            if (frameCount <= 0 || _animationClip.MicrosecondsPerFrame <= 0)
                return 0;

            var frame = (int)(timeUs / _animationClip.MicrosecondsPerFrame);
            return MathUtil.EnsureRange(frame, 0, frameCount - 1);
        }

        private long FrameToStartTimeUs(int frame)
        {
            var frameCount = FrameCount();
            if (frameCount <= 0 || _animationClip.MicrosecondsPerFrame <= 0)
                return 0;

            var lengthUs = GetAnimationLengthUs();
            var lastFrameUs = Math.Max(0L, lengthUs - _animationClip.MicrosecondsPerFrame);
            return MathUtil.EnsureRange(_animationClip.MicrosecondsPerFrame * frame, 0L, lastFrameUs);
        }

        public int CurrentFrame
        {
            get => _animationClip == null ? 0 : TimeUsToFrame(_timeSinceStart.TotalMicrosecondsAsLong);
            set
            {
                if (CurrentFrame == value)
                    return;

                if (_animationClip != null)
                {
                    var frameIndex = MathUtil.EnsureRange(value, 0, FrameCount() - 1);
                    var timeInUs = FrameToStartTimeUs(frameIndex);
                    _timeSinceStart = TimeSpanExtension.FromMicroseconds(timeInUs);
                    OnFrameChanged?.Invoke(CurrentFrame);
                }
                else
                {
                    OnFrameChanged?.Invoke(0);
                }
                Refresh();
            }
        }

        public void SetAnimation(AnimationClip animation, GameSkeleton skeleton, bool allowAnimationsFromDifferentSkeletons = false)
        {
            if (allowAnimationsFromDifferentSkeletons == false && animation != null && _skeleton != null)
            {
                if (animation.AnimationBoneCount != skeleton.BoneCount)
                    throw new Exception("This animation does not work for this skeleton!");
            }

            AnimationRules.Clear();
            _skeleton = skeleton;
            _animationClip = animation;
            _timeSinceStart = new TimeSpanExtension();
            _hasPlaybackFailed = false;
            Refresh();
        }

        /// <summary>The error that stopped the animation, once per animation; null when there is none. The animation is
        /// sampled while a frame is drawn, so the owner asks for it and shows it afterwards.</summary>
        public Exception? TakePlaybackError()
        {
            var error = _playbackError;
            _playbackError = null;
            return error;
        }

        public void Update(GameTime gameTime)
        {
            var animationLengthUs = GetAnimationLengthUs();
            if (animationLengthUs != 0 && IsPlaying && IsEnabled)
            {
                _timeSinceStart.TimeSpan += gameTime.ElapsedGameTime;
                if (_timeSinceStart.TotalMicrosecondsAsLong >= animationLengthUs)
                {
                    if (LoopAnimation)
                    {
                        _timeSinceStart = new TimeSpanExtension();
                    }
                    else
                    {
                        _timeSinceStart = TimeSpanExtension.FromMicroseconds(animationLengthUs);
                        IsPlaying = false;
                    }
                }

                OnFrameChanged?.Invoke(CurrentFrame);
            }

            Refresh();
        }

        public void Refresh()
        {
            try
            {
                if (IsEnabled == false)
                {
                    _currentAnimFrame = null;
                    return;
                }
                float sampleT = 0;
                var animationLengthUs = GetAnimationLengthUs();
                if (animationLengthUs != 0)
                    sampleT = (float)_timeSinceStart.TotalMicrosecondsAsLong / animationLengthUs;
                _currentAnimFrame = AnimationSampler.Sample(sampleT, _skeleton, _animationClip, AnimationRules, !IsPlaying);
                _skeleton?.Update();
            }
            catch (Exception e)
            {
                // Drop the animation first, or the next frame fails the same way
                _animationClip = null;
                AnimationRules.Clear();
                _timeSinceStart = new TimeSpanExtension();
                _currentAnimFrame = null;
                if (_hasPlaybackFailed)
                    return;

                _hasPlaybackFailed = true;
                _playbackError = e;
                _logger.Here().Error(e, $"Playing an animation on skeleton '{_skeleton?.SkeletonName}' failed");
            }
        }

        public void Play() { IsPlaying = true; IsEnabled = true; }

        public void Pause() { IsPlaying = false; }
        public void Stop()
        {
            IsPlaying = false;
            _currentAnimFrame = null;
            IsEnabled = false;
            _skeleton?.Update();
        }

        public int GetFps()
        {
            if (_animationClip == null)
                return 0;
            var fps = _animationClip.DynamicFrames.Count / _animationClip.PlayTimeInSec;
            return (int)fps;
        }

        /// <summary>Directly overrides the sampled frame for this tick (e.g. cross-fade blending
        /// across multiple clips) - bypasses SetAnimation/CurrentFrame's normal single-clip
        /// sampling. Overwritten again on the next call that touches CurrentFrame/Refresh.</summary>
        public void SetManualFrame(AnimationFrame frame) => _currentAnimFrame = frame;

        public AnimationFrame GetCurrentAnimationFrame() => _currentAnimFrame;
        public int FrameCount() => _animationClip != null ? _animationClip.DynamicFrames.Count() : 0;
        public long GetAnimationLengthUs() => _animationClip?.PlayTimeUs ?? 0;
        public long GetTimeUs() => _timeSinceStart.TotalMicrosecondsAsLong;
    }
}
