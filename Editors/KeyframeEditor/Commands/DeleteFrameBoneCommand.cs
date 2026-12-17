using GameWorld.Core.Animation;
using Shared.Core.Events;

namespace Editors.KeyframeEditor.Commands
{
    public class DeleteFrameBoneCommand : IAeUndoCommandCommand
    {
        public string HintText => "Delete frame";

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
            _animation.DynamicFrames.RemoveAt(_frameToInsert);
        }

        public void Undo()
        {
            _animation.DynamicFrames = _backupFrames;
        }
    }
}
