using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Écran d'accompagnement de la détection de table au téléphone : carte en bas de l'écran (message, conseil,
    /// boutons Valider / Recommencer / Ouvrir les réglages) et geste « balayer » animé, lus à chaque frame sur
    /// <see cref="PhoneTableGuide"/>. Textes de la table « Kit » (5 langues). Caché une fois la maquette validée.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class PhoneGuideUI : MonoBehaviour
    {
        const string k_Table = "Kit";

        [SerializeField, Tooltip("Placer whose guide this screen shows.")]
        PhoneTablePlacer m_Placer;

        [SerializeField, Tooltip("Card background.")]
        Color m_CardColor = new(0.06f, 0.07f, 0.09f, 0.88f);

        [SerializeField, Tooltip("Main button colour (Valider).")]
        Color m_AccentColor = new(0.23f, 0.55f, 0.95f, 1f);

        [SerializeField, Min(10f), Tooltip("Message font size, in panel pixels.")]
        float m_MessageSize = 34f;

        [SerializeField, Min(10f), Tooltip("Hint font size, in panel pixels.")]
        float m_HintSize = 26f;

        [SerializeField, Min(0.2f), Tooltip("Seconds of one left-right sweep of the phone pictogram.")]
        float m_SweepSeconds = 1.6f;

        VisualElement m_Card;
        Label m_Message;
        Label m_Hint;
        Button m_Validate;
        Button m_Restart;
        Button m_Settings;
        VisualElement m_Sweep;
        VisualElement m_Phone;

        void OnEnable()
        {
            var document = GetComponent<UIDocument>();
            Evaveo.MRKit.Desktop.DesktopScreenUI.Ignore(document);   // déjà à plat, sa carte reste en bas de l'écran
            var root = document.rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;
            root.style.flexGrow = 1;
            root.style.justifyContent = Justify.FlexEnd;

            m_Sweep = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Sweep.style.flexGrow = 1;
            m_Sweep.style.alignItems = Align.Center;
            m_Sweep.style.justifyContent = Justify.Center;
            m_Phone = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Phone.style.width = 90;
            m_Phone.style.height = 160;
            SetBorder(m_Phone, 6, Color.white, 18);
            m_Sweep.Add(m_Phone);
            root.Add(m_Sweep);

            m_Card = new VisualElement();
            m_Card.style.backgroundColor = m_CardColor;
            m_Card.style.marginLeft = m_Card.style.marginRight = m_Card.style.marginBottom = 24;
            m_Card.style.paddingLeft = m_Card.style.paddingRight = 28;
            m_Card.style.paddingTop = m_Card.style.paddingBottom = 24;
            SetBorder(m_Card, 0, Color.clear, 24);
            m_Message = NewLabel(m_MessageSize, Color.white);
            m_Hint = NewLabel(m_HintSize, new Color(1f, 0.85f, 0.45f));
            m_Hint.style.marginTop = 10;
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 18;
            m_Restart = NewButton("phone.restart", new Color(1f, 1f, 1f, 0.15f), () => m_Placer.Restart());
            m_Settings = NewButton("phone.cam.settings", m_AccentColor, () => m_Placer.OpenSettings());
            m_Validate = NewButton("phone.validate", m_AccentColor, () => m_Placer.Validate());
            row.Add(m_Restart);
            row.Add(m_Settings);
            row.Add(m_Validate);
            m_Card.Add(m_Message);
            m_Card.Add(m_Hint);
            m_Card.Add(row);
            root.Add(m_Card);
            TextSources.Changed += Relabel;
        }

        void OnDisable() => TextSources.Changed -= Relabel;

        void Relabel()
        {
            m_Restart.text = L("phone.restart");
            m_Settings.text = L("phone.cam.settings");
            m_Validate.text = L("phone.validate");
        }

        void Update()
        {
            if (m_Placer == null || m_Card == null)
                return;
            var guide = m_Placer.Guide;
            var message = PhoneMode.Requested ? guide.MessageKey : null;
            Show(m_Card, message != null);
            if (message == null)
            {
                Show(m_Sweep, false);
                return;
            }
            m_Message.text = L(message);
            var hint = guide.HintKey;
            m_Hint.text = hint == null ? "" : L(hint);
            Show(m_Hint, hint != null);
            Show(m_Validate, guide.ShowValidate);
            Show(m_Restart, guide.ShowRestart);
            Show(m_Settings, guide.ShowSettings);
            Show(m_Sweep, guide.ShowSweep);
            if (guide.ShowSweep)
            {
                // Pictogramme du téléphone qui balaye de gauche à droite, légèrement incliné dans le sens du geste.
                var t = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / m_SweepSeconds);
                m_Phone.style.translate = new Translate(t * 120f, 0f);
                m_Phone.style.rotate = new Rotate(new Angle(t * 12f));
            }
        }

        static string L(string key) => TextSources.Current.Get(k_Table, key, key);

        Label NewLabel(float size, Color color)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = color;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            return label;
        }

        Button NewButton(string key, Color color, System.Action click)
        {
            var button = new Button(click) { text = L(key) };
            button.style.fontSize = m_HintSize;
            button.style.color = Color.white;
            button.style.backgroundColor = color;
            button.style.minHeight = 72;
            button.style.paddingLeft = button.style.paddingRight = 28;
            button.style.marginLeft = button.style.marginRight = 8;
            SetBorder(button, 0, Color.clear, 36);
            return button;
        }

        static void SetBorder(VisualElement e, float width, Color color, float radius)
        {
            e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = width;
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = color;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
        }

        static void Show(VisualElement e, bool visible) => e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
