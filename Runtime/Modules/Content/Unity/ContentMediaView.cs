using System;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Media;
using Evaveo.MRKit.Video360;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.Video;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Media (spec §5) : joue le média de <c>xp.media</c> sur ce casque, calé sur l'horloge partagée
    /// (<c>xp.mstart</c>, <c>xp.mpos</c> en pause) : un casque qui arrive ou revient reprend à la même position, et se
    /// recale au-delà de la tolérance. Vidéo d'étape : dans la fiche, extrait <c>start</c> → <c>end</c> qui boucle tant
    /// que la voix off parle, son de la vidéo baissé tant qu'il y a une voix (<see cref="NarrationMix"/>). Vidéo 360 :
    /// lecteur du Kit (<see cref="MRVideo360Player"/>), maquette cachée pendant la vidéo. La fin est signalée au scénario
    /// (<see cref="ContentRuntime.MediaEnded"/>, pris en compte seulement sur le casque qui a la main).
    /// </summary>
    public sealed class ContentMediaView : IDisposable
    {
        /// <summary>Réglages, lus sur <see cref="DataXpContent"/>.</summary>
        public struct Settings
        {
            public VideoPlayer Player;
            public AudioSource VideoAudio;
            public AudioSource VoiceSource;
            public MRVideo360Player Video360;
            public GameObject HideDuring360;
            public float Tolerance;
            public float Duck;
            public float Volume;
        }

        readonly ContentRuntime m_Runtime;
        readonly ContentPanelView m_Panel;
        readonly Settings m_Settings;
        readonly MediaScreen m_Screen;
        readonly Narration m_Voice;

        string m_Entity;
        MediaSpec m_Spec;
        bool m_Ready;
        bool m_Ended;
        // Voix seule (média sans vidéo) : 1 = chargée, -1 = introuvable, 0 = en cours de chargement.
        int m_VoiceLoad;
        int m_Load;
        AsyncOperationHandle<VideoClip> m_ClipHandle;
        AsyncOperationHandle<AudioClip> m_VoiceHandle;
        bool m_BoardHidden;
        // Un saut en cours : la vidéo ne prend sa nouvelle position qu'à la fin du saut. Relancé à chaque image avant
        // d'aboutir, il ne finissait jamais et l'image restait figée (même piège qu'Experis, m_SeekingBack).
        float m_SeekUntil;

        /// <summary>Son coupé sur ce casque seulement (bouton local « mute »).</summary>
        public bool Muted { get; set; }

        float Volume => Muted ? 0f : m_Settings.Volume;

        public ContentMediaView(ContentRuntime runtime, ContentPanelView panel, Settings settings)
        {
            m_Runtime = runtime;
            m_Panel = panel;
            m_Settings = settings;
            if (settings.Player != null && settings.VideoAudio != null)
                m_Screen = new MediaScreen(settings.Player, settings.VideoAudio, new Vector2Int(1280, 720), "content");
            if (settings.VoiceSource != null)
                m_Voice = new Narration(settings.VoiceSource);
            if (settings.Video360 != null)
                settings.Video360.Finished += On360Finished;
            if (settings.Player != null)
                settings.Player.seekCompleted += OnSeekCompleted;
        }

        /// <summary>Chaque image : suit l'état (média, lecture, position).</summary>
        public void Tick()
        {
            var state = m_Runtime.State;
            var entity = state.Get(ContentKeys.Media);
            if (entity != m_Entity) Switch(entity);
            if (m_Spec == null) return;
            var playing = state.Get(ContentKeys.Playing) == "1";
            var elapsed = MediaSpec.Elapsed(state);
            if (m_Spec.Is360) Tick360(playing, elapsed);
            else if (string.IsNullOrEmpty(m_Spec.Clip)) TickVoiceOnly(playing, elapsed);
            else TickVideo(playing, elapsed);
        }

        // -------------------------------------------------------------------------------------------- source
        void Switch(string entity)
        {
            StopAll();
            m_Entity = entity;
            m_Spec = MediaSpec.Read(m_Runtime.Document.Find(entity));
            m_Ended = false;
            m_Ready = false;
            m_VoiceLoad = 0;
            if (m_Spec == null) return;
            var load = ++m_Load;
            if (m_Spec.Is360)
            {
                if (m_Settings.Video360 == null)
                {
                    MRKitLog.Warn("Content : vidéo 360 sans lecteur (MRVideo360Player) sur DataXpContent.");
                    return;
                }
                SetBoardHidden(true);
                m_Settings.Video360.Play(m_Spec.Clip);
                m_Ready = true;
                return;
            }
            m_Panel?.SetMediaTexture(m_Screen != null ? m_Screen.Texture : null);
            LoadVoice(load);
            LoadVideo(load);
        }

        void LoadVideo(int load)
        {
            if (m_Screen == null || string.IsNullOrEmpty(m_Spec.Clip)) return;
            if (!MediaSpec.IsAddress(m_Spec.Clip))
            {
                m_Ready = m_Screen.Load(null, m_Spec.Clip, m_Spec.Start);
                return;
            }
            m_ClipHandle = Addressables.LoadAssetAsync<VideoClip>(m_Spec.Clip);
            m_ClipHandle.Completed += h =>
            {
                if (load != m_Load) return;
                if (h.Status != AsyncOperationStatus.Succeeded || h.Result == null)
                {
                    MRKitLog.Error($"Content : pas de VideoClip Addressables « {m_Spec.Clip} ».");
                    return;
                }
                m_Ready = m_Screen.Load(h.Result, null, m_Spec.Start);
            };
        }

        void LoadVoice(int load)
        {
            if (m_Voice == null || string.IsNullOrEmpty(m_Spec.Voice)) { m_VoiceLoad = -1; return; }
            ContentVoice.Resolve(m_Spec.Voice, key =>
            {
                if (load != m_Load) return;
                m_VoiceHandle = Addressables.LoadAssetAsync<AudioClip>(key);
                m_VoiceHandle.Completed += h =>
                {
                    if (load != m_Load) return;
                    if (h.Status == AsyncOperationStatus.Succeeded && h.Result != null) { m_Voice.Load(h.Result); m_VoiceLoad = 1; }
                    else { MRKitLog.Error($"Content : pas d'AudioClip Addressables « {key} »."); m_VoiceLoad = -1; }
                };
            });
        }

        // ------------------------------------------------------------------------------------------- lecture
        void TickVideo(bool playing, double elapsed)
        {
            if (m_Screen == null || !m_Ready || !m_Screen.IsPrepared) return;
            var voiceLength = m_Voice != null && m_Voice.HasClip ? m_Voice.Length : 0f;
            var end = m_Spec.End > m_Spec.Start ? m_Spec.End : m_Screen.Length;
            var at = NarrationMix.At(elapsed, voiceLength, m_Spec.Start, end);
            var volume = NarrationMix.VideoVolume(Volume, voiceLength > 0f, m_Settings.Duck);

            // Recalage : seulement une fois la vidéo lancée (une image sortie) et le saut précédent laissé finir ; pendant un
            // saut, time vaut encore l'ancienne position.
            var decoding = m_Settings.Player != null && m_Settings.Player.frame >= 0;
            if (Time.unscaledTime >= m_SeekUntil && (decoding || m_SeekUntil == 0f) && Math.Abs(m_Screen.Time - at.VideoTime) > m_Settings.Tolerance)
            {
                m_Screen.Seek(at.VideoTime);
                m_SeekUntil = Time.unscaledTime + 1.5f;
            }
            m_Screen.SetPlaying(playing && at.VideoPlaying, volume);

            if (m_Voice != null && m_Voice.HasClip)
            {
                m_Voice.SetVolume(Volume);
                if (!playing || at.NarrationOver)
                {
                    if (m_Voice.IsPlaying) m_Voice.SetPlaying(false, Volume);
                }
                else if (!m_Voice.IsPlaying || Math.Abs(m_Voice.Time - at.NarrationTime) > m_Settings.Tolerance)
                    m_Voice.PlayFrom(at.NarrationTime, Volume);
            }

            if (playing && !at.VideoPlaying && (voiceLength <= 0f || at.NarrationOver) && !m_Ended)
            {
                m_Ended = true;
                m_Runtime.MediaEnded(m_Entity, m_Spec.Kind);
            }
        }

        /// <summary>
        /// Média sans vidéo (voix seule, <c>kind</c> = <c>audio</c>) : la voix joue calée sur l'horloge partagée, sa fin
        /// lève <c>mediaEnd</c> ; une voix introuvable compte comme dite (le scénario ne reste pas bloqué).
        /// </summary>
        void TickVoiceOnly(bool playing, double elapsed)
        {
            if (m_VoiceLoad < 0)
            {
                if (playing && !m_Ended) { m_Ended = true; m_Runtime.MediaEnded(m_Entity, m_Spec.Kind); }
                return;
            }
            if (m_VoiceLoad == 0 || m_Voice == null || !m_Voice.HasClip) return;
            var at = NarrationMix.At(elapsed, m_Voice.Length, 0, 0);
            m_Voice.SetVolume(Volume);
            if (!playing || at.NarrationOver)
            {
                if (m_Voice.IsPlaying) m_Voice.SetPlaying(false, Volume);
            }
            else if (!m_Voice.IsPlaying || Math.Abs(m_Voice.Time - at.NarrationTime) > m_Settings.Tolerance)
                m_Voice.PlayFrom(at.NarrationTime, Volume);
            if (playing && at.NarrationOver && !m_Ended)
            {
                m_Ended = true;
                m_Runtime.MediaEnded(m_Entity, m_Spec.Kind);
            }
        }

        void OnSeekCompleted(VideoPlayer _) { }

        void Tick360(bool playing, double elapsed)
        {
            var player = m_Settings.Video360;
            if (player == null || !m_Ready) return;
            var s = player.State;
            if (s.Playing != playing)
            {
                if (playing) player.Resume();
                else player.Pause();
            }
            if (Video360State.NeedsSeek(s.Time, elapsed, m_Settings.Tolerance * 4)) player.Seek(elapsed);
        }

        void On360Finished()
        {
            if (m_Spec == null || !m_Spec.Is360 || m_Ended) return;
            m_Ended = true;
            m_Runtime.MediaEnded(m_Entity, m_Spec.Kind);
        }

        // ---------------------------------------------------------------------------------------------- fin
        void StopAll()
        {
            m_Load++;
            m_SeekUntil = 0f;
            m_Screen?.Stop();
            m_Voice?.Stop();
            if (m_Spec != null && m_Spec.Is360 && m_Settings.Video360 != null && m_Settings.Video360.IsOpen)
                m_Settings.Video360.Close();
            SetBoardHidden(false);
            if (m_ClipHandle.IsValid()) Addressables.Release(m_ClipHandle);
            if (m_VoiceHandle.IsValid()) Addressables.Release(m_VoiceHandle);
            m_ClipHandle = default;
            m_VoiceHandle = default;
            m_Panel?.SetMediaTexture(null);
        }

        void SetBoardHidden(bool hidden)
        {
            var board = m_Settings.HideDuring360;
            if (board == null || m_BoardHidden == hidden) return;
            m_BoardHidden = hidden;
            board.SetActive(!hidden);
        }

        public void Dispose()
        {
            StopAll();
            m_Screen?.Dispose();
            if (m_Settings.Video360 != null) m_Settings.Video360.Finished -= On360Finished;
            if (m_Settings.Player != null) m_Settings.Player.seekCompleted -= OnSeekCompleted;
        }
    }
}
