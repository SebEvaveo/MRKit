using System;
using UnityEngine;
using UnityEngine.Video;

namespace Evaveo.MRKit.Media
{
    /// <summary>
    /// One moment of a guided visit outside its steps: the welcome, the end. A title, a message, a second paragraph
    /// (an instruction, a call to action), an optional voice-over and an optional video. Data only; the Kit's
    /// <c>MRStoryCard</c> shows it.
    /// </summary>
    [Serializable]
    public sealed class StoryCard
    {
        public string Title = "";
        [TextArea(2, 5)] public string Message = "";
        [Tooltip("Second paragraph: what to do (welcome), the call to action (end). Empty: none.")]
        [TextArea(2, 4)] public string Detail = "";

        [Tooltip("The voice-over, read when the card opens. Empty: silent.")]
        public AudioClip Narration;
        [Tooltip("The voice-over's text, as written (kept with the clip, not shown).")]
        [TextArea(3, 8)] public string NarrationText = "";

        [Tooltip("The card's video (imported clip). Empty: the file below.")]
        public VideoClip Video;
        [Tooltip("Or a video file in Assets/StreamingAssets, or a URL. Both empty: no video, the card is text only.")]
        public string VideoFile = "";

        public bool IsEmpty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Message);

        public bool HasVideo => Video != null || !string.IsNullOrWhiteSpace(VideoFile);

        /// <summary>Message and detail, a blank line between them.</summary>
        public string Body => string.IsNullOrWhiteSpace(Detail) ? Message ?? "" : $"{Message}\n\n{Detail}";
    }
}
