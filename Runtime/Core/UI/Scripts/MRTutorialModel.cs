using System;

namespace Evaveo.MRKit.UI
{
    /// <summary>The gestures the controls tutorial teaches, in order. <see cref="Done"/>: not running.</summary>
    public enum MRTutorialStep
    {
        Aim = 0,
        Pinch = 1,
        Touch = 2,
        Done = 3,
    }

    /// <summary>
    /// The controls tutorial's steps, pure logic (<see cref="MRTutorial"/> shows them and reports the gestures): aim
    /// with the ray, pinch, touch a tag or a button with the finger. A step ends when its own gesture is done, or when
    /// it is skipped; a gesture of another step changes nothing.
    /// </summary>
    public sealed class MRTutorialModel
    {
        public MRTutorialStep Step { get; private set; } = MRTutorialStep.Done;

        public bool Running => Step != MRTutorialStep.Done;

        /// <summary>The step changed (started, done, skipped, stopped).</summary>
        public event Action<MRTutorialStep> Changed;

        /// <summary>From the first step, even when already running.</summary>
        public void Start() => Set(MRTutorialStep.Aim);

        public void Stop() => Set(MRTutorialStep.Done);

        /// <summary>The current step is passed without its gesture.</summary>
        public void Skip()
        {
            if (Running)
                Set(Step + 1);
        }

        /// <summary>A gesture was done: the step it belongs to ends, if it is the current one.</summary>
        public void Report(MRTutorialStep gesture)
        {
            if (Running && gesture == Step)
                Set(Step + 1);
        }

        void Set(MRTutorialStep step)
        {
            if (step == Step && step == MRTutorialStep.Done)
                return;
            Step = step;
            Changed?.Invoke(step);
        }
    }
}
