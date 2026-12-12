using System.ComponentModel.DataAnnotations;

namespace Editors.Audio.Shared.AudioProject.Models
{
    // The choices of HircSettings
    public enum ContainerType
    {
        [Display(Name = "Random")] Random,
        [Display(Name = "Sequence")] Sequence
    }

    public enum RandomType
    {
        [Display(Name = "Standard")] Standard,
        [Display(Name = "Shuffle")] Shuffle
    }

    public enum PlayMode
    {
        [Display(Name = "Step")] Step,
        [Display(Name = "Continuous")] Continuous
    }

    public enum PlaylistEndBehaviour
    {
        [Display(Name = "Restart")] Restart,
        [Display(Name = "Play In Reverse Order")] PlayInReverseOrder
    }

    public enum LoopingType
    {
        [Display(Name = "Disabled")] Disabled,
        [Display(Name = "Finite Looping")] FiniteLooping,
        [Display(Name = "Infinite Looping")] InfiniteLooping,
    }

    public enum TransitionType
    {
        [Display(Name = "Disabled")] Disabled,
        [Display(Name = "Xfade (amp)")] XfadeAmp,
        [Display(Name = "Xfade (power)")] XfadePower,
        [Display(Name = "Delay")] Delay,
        [Display(Name = "Sample Accurate")] SampleAccurate,
        [Display(Name = "Trigger Rate")] TriggerRate
    }
}
