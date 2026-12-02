using UnityEngine;

namespace Evaveo.MRKit.Media
{
    /// <summary>
    /// A voice-over on its own <see cref="AudioSource"/>, driven like a <see cref="MediaScreen"/>: load, play / pause,
    /// start again, stop. It knows when it was heard to the end (<see cref="Finished"/>), which a video beside it needs
    /// to decide whether to loop its picture or stop (<see cref="NarrationMix"/>).
    /// </summary>
    public sealed class Narration
    {
        readonly AudioSource m_Source;
        bool m_Started;
        bool m_Paused;

        public Narration(AudioSource source)
        {
            m_Source = source;
            m_Source.playOnAwake = false;
            m_Source.loop = false;
            m_Source.spatialBlend = 0f;
        }

        public AudioClip Clip => m_Source.clip;

        public bool HasClip => m_Source.clip != null;

        public bool IsPlaying => m_Source.isPlaying;

        /// <summary>Where it is in the clip (seconds).</summary>
        public float Time => m_Source.time;

        /// <summary>Length of the clip (seconds), 0 without one.</summary>
        public float Length => HasClip ? m_Source.clip.length : 0f;

        /// <summary>Started, then heard to its last sample (not paused, not stopped before).</summary>
        public bool Finished => HasClip && m_Started && !m_Paused && !m_Source.isPlaying;

        /// <summary>Has a clip and is not yet heard to the end: playing, paused, or not started.</summary>
        public bool Pending => HasClip && !Finished;

        /// <summary>New clip (null = none), stopped, from its start.</summary>
        public void Load(AudioClip clip)
        {
            m_Source.Stop();
            m_Source.clip = clip;
            // A clip without preloaded data is only loaded by Play: a headset that catches up (PlayFrom) sets the time
            // on a clip still loading and, on the Quest, hears nothing (guests had no voice-over, 2026-11-27).
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();
            m_Source.time = 0f;
            m_Started = false;
            m_Paused = false;
        }

        /// <summary>Plays from where it was (its start the first time), or pauses. A finished narration stays finished:
        /// <see cref="Restart"/> plays it again.</summary>
        public void SetPlaying(bool playing, float volume)
        {
            m_Source.volume = volume;
            if (!HasClip)
                return;
            if (playing)
            {
                if (m_Source.isPlaying || Finished)
                    return;
                if (m_Paused)
                    m_Source.UnPause();
                else
                    m_Source.Play();
                m_Started = true;
                m_Paused = false;
            }
            else if (m_Source.isPlaying)
            {
                m_Source.Pause();
                m_Paused = true;
            }
        }

        public void SetVolume(float volume) => m_Source.volume = volume;

        /// <summary>From the start again; plays at once when <paramref name="play"/>.</summary>
        public void Restart(bool play, float volume)
        {
            m_Source.Stop();
            m_Source.time = 0f;
            m_Started = false;
            m_Paused = false;
            SetPlaying(play, volume);
        }

        public void Stop()
        {
            m_Source.Stop();
            m_Started = false;
            m_Paused = false;
        }

        /// <summary>
        /// Plays from <paramref name="seconds"/> (catching up with another headset, see <see cref="NarrationMix.At"/>).
        /// At or past the end: heard to the end (<see cref="MarkHeard"/>).
        /// </summary>
        public void PlayFrom(float seconds, float volume)
        {
            m_Source.volume = volume;
            if (!HasClip)
                return;
            if (seconds >= m_Source.clip.length - 0.05f)
            {
                MarkHeard();
                return;
            }
            if (!m_Source.isPlaying)
                m_Source.Play();   // Plays first: a clip without preloaded data is only loaded by Play.
            m_Source.time = Mathf.Max(0f, seconds);
            m_Started = true;
            m_Paused = false;
        }

        /// <summary>Stopped and counted as heard to the end (<see cref="Finished"/>): another headset already heard it all.</summary>
        public void MarkHeard()
        {
            m_Source.Stop();
            m_Started = HasClip;
            m_Paused = false;
        }
    }

    /// <summary>Where a step's voice-over and video are <c>elapsed</c> seconds after they started together.</summary>
    public struct NarrationPosition
    {
        /// <summary>Seconds into the voice-over (its length once over).</summary>
        public float NarrationTime;
        /// <summary>The voice-over was heard to the end.</summary>
        public bool NarrationOver;
        /// <summary>Time in the video file.</summary>
        public double VideoTime;
        /// <summary>The video still plays (false: it stopped at its part's start, ready to play again).</summary>
        public bool VideoPlaying;
    }

    /// <summary>
    /// How a short video and a longer voice-over play together (storyboard Experis: an 8 s clip, a 25 s voice): the
    /// picture loops until the voice is over, and when there is a voice-over the video's own sound stays in the
    /// background the whole time, even once the voice is over (Seb, 2026-11-26: it must never compete with it).
    /// Pure logic.
    /// </summary>
    public static class NarrationMix
    {
        /// <summary>The video reached the end of its part: start it again (the voice is still speaking) or stop.</summary>
        public static bool LoopVideo(bool narrationPending) => narrationPending;

        /// <summary>The video's volume: <paramref name="volume"/>, times <paramref name="duck"/> as long as there is a
        /// voice-over (speaking, paused or over); full volume without one.</summary>
        public static float VideoVolume(float volume, bool hasNarration, float duck) =>
            hasNarration ? volume * Mathf.Clamp01(duck) : volume;

        /// <summary>
        /// Where voice-over and video are <paramref name="elapsed"/> seconds after both started from their start, with
        /// the rules above: the part <paramref name="partStart"/> → <paramref name="partEnd"/> loops while the voice
        /// speaks, and stops at the first end of part reached once the voice is over (or at its first end without a
        /// voice: <paramref name="narrationLength"/> 0). <paramref name="partEnd"/> ≤ <paramref name="partStart"/> =
        /// end unknown (video not prepared): the video just runs on. Lets a late headset join a step mid-way.
        /// </summary>
        public static NarrationPosition At(double elapsed, float narrationLength, double partStart, double partEnd)
        {
            elapsed = System.Math.Max(0, elapsed);
            var p = new NarrationPosition
            {
                NarrationOver = narrationLength > 0f && elapsed >= narrationLength,
                NarrationTime = narrationLength > 0f ? (float)System.Math.Min(elapsed, narrationLength) : 0f,
            };
            var part = partEnd - partStart;
            if (part <= 0)
            {
                p.VideoTime = partStart + elapsed;
                p.VideoPlaying = true;
                return p;
            }
            // The video stops at the first end of part where the voice is no longer pending.
            var loops = narrationLength > 0f ? System.Math.Max(1, System.Math.Ceiling(narrationLength / part)) : 1;
            if (elapsed >= loops * part)
            {
                p.VideoTime = partStart;
                p.VideoPlaying = false;
                return p;
            }
            p.VideoTime = partStart + elapsed % part;
            p.VideoPlaying = true;
            return p;
        }
    }
}
