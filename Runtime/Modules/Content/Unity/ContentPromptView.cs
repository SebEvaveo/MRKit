using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Remplit la bulle au-dessus de la table quand c'est au visiteur de jouer (<see cref="ContentPrompt"/>) : la consigne
    /// après la voix, les réponses dès qu'elles sont permises. Un appui sur une réponse = le même déclencheur <c>button</c>
    /// que la barre ; un appui sur la bulle pendant qu'un guide parle = la fin de sa réplique, le scénario suit son cours.
    /// </summary>
    public sealed class ContentPromptView : IDisposable
    {
        /// <summary>Silence (s) entre la voix et la consigne : un pas qui enchaîne ne la fait pas clignoter.</summary>
        const float k_Settle = 0.15f;
        /// <summary>Une réplique ne se passe pas dans ses premiers instants : l'appui visait la réponse d'avant.</summary>
        const long k_SkipAfterMs = 700;

        readonly ContentRuntime m_Runtime;
        readonly ContentControls m_Controls;
        readonly ContentTexts m_Texts;
        readonly GuideBubble m_Bubble;
        readonly Func<bool> m_Presenter;
        readonly Func<string> m_Role;
        readonly Func<bool> m_CanAct;
        readonly Func<bool> m_GuideWrites;
        readonly ContentPrompt m_Prompt = new ContentPrompt();
        List<ContentControls.Button> m_Choices = new List<ContentControls.Button>();
        string m_Hint, m_OnScreen, m_Signature = "";
        float m_HintSince;
        bool m_HintGone;

        /// <summary>
        /// Une consigne sans réponse à toucher s'efface après ce délai (s) : elle ne reste pas devant la maquette. Pas celle
        /// d'un pas qui attend un geste (<see cref="ContentPrompt.Waits"/>, ex. une devinette) : on doit pouvoir la relire.
        /// </summary>
        public float HintSeconds = 10f;

        /// <param name="canAct">Les gestes de ce casque comptent (il a la main, ou ils partent à l'hôte).</param>
        /// <param name="guideWrites">Un guide a en ce moment sa réplique écrite dans la bulle : la consigne attend.</param>
        public ContentPromptView(ContentRuntime runtime, ContentControls controls, ContentTexts texts, GuideBubble bubble,
            Func<bool> presenter, Func<bool> canAct, Func<string> role, Func<bool> guideWrites)
        {
            m_Runtime = runtime;
            m_Controls = controls;
            m_Texts = texts;
            m_Bubble = bubble;
            m_Presenter = presenter;
            m_CanAct = canAct;
            m_Role = role;
            m_GuideWrites = guideWrites;
            m_Bubble.ChoiceClicked += OnChoice;
            m_Bubble.Skipped += OnSkip;
            TextSources.Changed += Forget;
        }

        void Forget() => m_Signature = null;   // langue changée : tout réécrire

        /// <summary>Une fois par image, après les guides.</summary>
        public void Tick()
        {
            if (m_Bubble == null) return;
            var state = m_Runtime.State;
            var role = m_Role();
            var hint = m_GuideWrites() ? null : m_Prompt.Hint(m_Controls, m_Runtime.Document, state, role, m_OnScreen);
            if (hint != m_Hint)
            {
                m_Hint = hint;
                m_HintSince = Time.time;
                m_HintGone = false;
            }
            m_Choices = ContentPrompt.Choices(m_Controls, state, m_Presenter(), m_CanAct(), role);
            m_Bubble.PanelBelow = !string.IsNullOrEmpty(state.Get(ContentKeys.Quiz));
            var age = Time.time - m_HintSince;
            if (m_Choices.Count == 0 && age > HintSeconds && !ContentPrompt.Waits(m_Runtime.Document, state)) m_HintGone = true;
            var text = hint != null && age >= k_Settle && !m_HintGone ? hint : null;
            m_OnScreen = text;
            var signature = text + "#" + string.Join("|", m_Choices.ConvertAll(c => c.Id + ":" + c.Label));
            if (signature != m_Signature)
            {
                m_Signature = signature;
                m_Bubble.SetPrompt(text != null ? m_Texts.Get(text, "") : null, m_Choices.ConvertAll(c => m_Texts.Get(c.Label, c.Id)));
            }
            m_Bubble.CanSkip = m_CanAct() && !string.IsNullOrEmpty(state.Get(ContentKeys.Speaker))
                               && state.NowMs - ContentNumbers.Long(state.Get(ContentKeys.LineStart)) >= k_SkipAfterMs;
        }

        void OnChoice(int index)
        {
            if (index >= 0 && index < m_Choices.Count) m_Runtime.Button(m_Choices[index].Id);
        }

        void OnSkip() => m_Runtime.SkipLine();

        public void Dispose()
        {
            TextSources.Changed -= Forget;
            if (m_Bubble == null) return;
            m_Bubble.ChoiceClicked -= OnChoice;
            m_Bubble.Skipped -= OnSkip;
            m_Bubble.SetPrompt(null, null);
            m_Bubble.CanSkip = false;
        }
    }
}
