namespace Evaveo.MRKit.Phone
{
    /// <summary>Étape de l'accompagnement « poser la maquette sur la table » au téléphone.</summary>
    public enum PhoneGuideState
    {
        /// <summary>Caméra refusée : explication et bouton vers les réglages.</summary>
        CameraDenied,
        /// <summary>Balayer la table du regard du téléphone, rien de trouvé encore.</summary>
        Scan,
        /// <summary>Une table est détectée : toucher pour poser.</summary>
        Found,
        /// <summary>Plateau posé en aperçu : pincer, tourner, valider.</summary>
        Adjust,
        /// <summary>Validé : l'XP tourne.</summary>
        Placed,
        /// <summary>Suivi perdu après la pose : plateau caché jusqu'au retour du suivi.</summary>
        Lost,
    }

    /// <summary>Ce qui gêne la détection, lu sur la session AR ou sur la distance à la table.</summary>
    public enum PhoneScanIssue
    {
        None,
        /// <summary>Caméra en cours de démarrage.</summary>
        Initializing,
        TooDark,
        TooFast,
        /// <summary>Surface trop unie pour être suivie.</summary>
        NoFeatures,
        TooClose,
        TooFar,
    }

    /// <summary>Ce que le téléphone voit à une frame (rempli par <see cref="PhoneTablePlacer"/>).</summary>
    public struct PhoneScanInput
    {
        public bool CameraGranted;
        public bool Tracking;
        public PhoneScanIssue Issue;
        /// <summary>Au moins un plan horizontal (dessus de table) est suivi.</summary>
        public bool PlaneFound;
        /// <summary>L'utilisateur a touché une table cette frame (pose prise par le placeur).</summary>
        public bool Tapped;
        /// <summary>Des bords de table sont proposés (profondeur brute).</summary>
        public bool Proposal;
        /// <summary>Un premier coin est touché, le second est attendu.</summary>
        public bool CornerPending;
    }

    /// <summary>
    /// Accompagnement de la détection de table au téléphone (logique pure, testée) : dit à chaque frame où en est
    /// l'utilisateur, quel message et quel conseil afficher, et quels boutons montrer. Le plateau n'est jamais posé
    /// sans un toucher de l'utilisateur ; perdu après la pose, il est caché, pas deviné.
    /// </summary>
    public sealed class PhoneTableGuide
    {
        /// <summary>Secondes de balayage sans table avant les conseils renforcés et « Recommencer ».</summary>
        public float SlowAfterSeconds = 20f;

        /// <summary>Secondes sans suivi après la pose avant de cacher le plateau (un raté d'une frame ne compte pas).</summary>
        public float LostAfterSeconds = 0.6f;

        float m_ScanTime;
        float m_UntrackedTime;
        PhoneScanIssue m_Issue;
        bool m_Proposal;
        bool m_CornerPending;

        public PhoneGuideState State { get; private set; } = PhoneGuideState.Scan;

        /// <summary>Balayage trop long : conseils renforcés, bouton « Recommencer ».</summary>
        public bool Slow => (State == PhoneGuideState.Scan || State == PhoneGuideState.Found) && m_ScanTime >= SlowAfterSeconds;

        /// <summary>Clé du message principal (table « Kit »).</summary>
        public string MessageKey => m_CornerPending && State is PhoneGuideState.Scan or PhoneGuideState.Found or PhoneGuideState.Adjust
            ? "phone.corner2"
            : State switch
        {
            PhoneGuideState.Found when m_Proposal => "phone.edges",
            PhoneGuideState.CameraDenied => "phone.cam.denied",
            PhoneGuideState.Scan => "phone.scan",
            PhoneGuideState.Found => "phone.found",
            PhoneGuideState.Adjust => "phone.adjust",
            PhoneGuideState.Lost => "phone.lost",
            _ => null,
        };

        /// <summary>Clé du conseil sous le message (null : aucun).</summary>
        public string HintKey
        {
            get
            {
                if (State != PhoneGuideState.Scan && State != PhoneGuideState.Found && State != PhoneGuideState.Lost)
                    return null;
                var issue = m_Issue switch
                {
                    PhoneScanIssue.Initializing => "phone.hint.init",
                    PhoneScanIssue.TooDark => "phone.hint.dark",
                    PhoneScanIssue.TooFast => "phone.hint.fast",
                    PhoneScanIssue.NoFeatures => "phone.hint.features",
                    PhoneScanIssue.TooClose => "phone.hint.close",
                    PhoneScanIssue.TooFar => "phone.hint.far",
                    _ => null,
                };
                return issue ?? (Slow ? "phone.hint.slow" : null);
            }
        }

        public bool ShowSettings => State == PhoneGuideState.CameraDenied;
        public bool ShowValidate => State == PhoneGuideState.Adjust;
        public bool ShowRestart => State == PhoneGuideState.Adjust || State == PhoneGuideState.Lost || Slow;

        /// <summary>Contours des tables détectées montrés (avant validation seulement).</summary>
        public bool ShowPlanes => State == PhoneGuideState.Scan || State == PhoneGuideState.Found || State == PhoneGuideState.Adjust;

        /// <summary>Le geste « balayer » est animé à l'écran.</summary>
        public bool ShowSweep => State == PhoneGuideState.Scan;

        /// <summary>Le plateau doit être caché (perte de suivi après la pose).</summary>
        public bool HideBoard => State == PhoneGuideState.Lost;

        public void Tick(float dt, PhoneScanInput input)
        {
            m_Proposal = input.Proposal;
            m_CornerPending = input.CornerPending;
            m_Issue = input.Tracking ? input.Issue is PhoneScanIssue.TooClose or PhoneScanIssue.TooFar ? input.Issue : PhoneScanIssue.None : input.Issue;
            if (!input.CameraGranted)
            {
                State = PhoneGuideState.CameraDenied;
                return;
            }
            switch (State)
            {
                case PhoneGuideState.CameraDenied:
                    State = PhoneGuideState.Scan;
                    m_ScanTime = 0f;
                    break;
                case PhoneGuideState.Scan:
                case PhoneGuideState.Found:
                    m_ScanTime += dt;
                    if (input.Tapped && input.Tracking)
                        State = PhoneGuideState.Adjust;
                    else
                        State = input.Tracking && input.PlaneFound ? PhoneGuideState.Found : PhoneGuideState.Scan;
                    break;
                case PhoneGuideState.Placed:
                case PhoneGuideState.Lost:
                    m_UntrackedTime = input.Tracking ? 0f : m_UntrackedTime + dt;
                    State = m_UntrackedTime >= LostAfterSeconds ? PhoneGuideState.Lost : PhoneGuideState.Placed;
                    break;
            }
        }

        /// <summary>« Valider » : la pose est gardée, l'XP démarre.</summary>
        public void Validate()
        {
            if (State == PhoneGuideState.Adjust)
            {
                State = PhoneGuideState.Placed;
                m_UntrackedTime = 0f;
            }
        }

        /// <summary>« Recommencer » : retour au balayage, chrono remis à zéro.</summary>
        public void Restart()
        {
            if (State == PhoneGuideState.CameraDenied)
                return;
            State = PhoneGuideState.Scan;
            m_ScanTime = 0f;
            m_UntrackedTime = 0f;
        }
    }
}
