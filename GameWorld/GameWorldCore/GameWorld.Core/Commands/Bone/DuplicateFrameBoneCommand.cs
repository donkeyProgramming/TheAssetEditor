using System.Collections.Generic;
using GameWorld.Core.Animation;
using GameWorld.Core.Commands;
using Shared.Core.Events;

namespace GameWorld.Core.Commands.Bone
{
    public class DuplicateFrameBoneCommand : IAeUndoCommandCommand
    {
        public string HintText => "duplicate/add frame";

        public bool IsMutation => true;

        List<AnimationClip.KeyFrame> _backupFrames = new();
        AnimationClip _animation;
        int _frameToInsert;

        public void Configure(AnimationClip animation, int frameToInsert)
        {
            _animation = animation;
            _frameToInsert = frameToInsert;

            foreach (var frame in _animation.DynamicFrames)
            {
                _backupFrames.Add(frame.Clone());
            }
        }

        public void Execute()
        {
            var clone = _animation.DynamicFrames[_frameToInsert].Clone();
            _animation.DynamicFrames.Insert(_frameToInsert, clone);
        }

        public void Undo()
        {
            _animation.DynamicFrames = _backupFrames;
        }
    }
}
