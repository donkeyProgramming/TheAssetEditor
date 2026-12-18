using GameWorld.Core.Animation;
using Shared.Core.Events;

namespace Editors.KeyframeEditor.Commands
{
    public class SetDurationCommand : IAeUndoCommandCommand
    {
        public string HintText => "Set duration";

        public bool IsMutation => true;

        AnimationClip _animation;
        float _seconds;
        float _oldSeconds;

        public void Configure(AnimationClip animation, float seconds)
        {
            _animation = animation;
            _seconds = seconds;
            _oldSeconds = animation.PlayTimeInSec;
        }

        public void Execute() => _animation.PlayTimeInSec = _seconds;

        public void Undo() => _animation.PlayTimeInSec = _oldSeconds;
    }
}
