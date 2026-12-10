using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Étape « table » (phase Space, avant le rôle) : attend que le plateau soit sur la table scannée. VR : plateau
    /// sur la table de la pièce virtuelle. Sans accès à la pièce : plateau devant le joueur. Pas de table au bout de
    /// <c>searchSeconds</c> : 1er manque = échec (sorties <c>retry</c> = relancer le scan, <c>front</c> = devant,
    /// <c>virtual</c> = devant sur la table de repli) ; la recherche continue, et un 2e manque pose le plateau devant.
    /// Porté de <c>XpBootstrap.TickTable</c> et de l'ancien flux d'accueil (TableFound / TableMissing / UseFront).
    /// </summary>
    public sealed class TableStep : IStartupStep, IWaitsForUser
    {
        public const string StepId = "table";
        public const string ExitRetry = "retry";
        public const string ExitFront = "front";
        public const string ExitVirtual = "virtual";

        readonly TableStartup m_State;
        readonly ITableDriver m_Driver;
        readonly float m_SearchSeconds;
        readonly Func<string, string> m_Text;
        StepHandle m_Handle;
        bool m_Running;
        float m_Wait;
        int m_Misses;
        bool m_Phone;

        public TableStep(TableStartup state, ITableDriver driver, float searchSeconds, Func<string, string> text)
        {
            m_State = state ?? throw new ArgumentNullException(nameof(state));
            m_Driver = driver ?? throw new ArgumentNullException(nameof(driver));
            m_SearchSeconds = searchSeconds;
            m_Text = text ?? (key => key);
        }

        public string Id => StepId;

        /// <summary>Téléphone : l'utilisateur pose la maquette à son rythme, guidé ; jamais de sorties « bloqué ».</summary>
        public bool WaitsForUser => m_Phone;

        public StartupPhase Phase => StartupPhase.Space;

        /// <summary>Libellés lus à chaque accès : la table de traduction peut arriver après la construction.</summary>
        public IReadOnlyList<StepExit> Exits => new[]
        {
            new StepExit(ExitRetry, m_Text("anchor.retry")),
            new StepExit(ExitFront, m_Text("kit.exit.front")),
            new StepExit(ExitVirtual, m_Text("anchor.virtual")),
        };

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            m_Wait = 0f;
            m_Misses = 0;
            m_Phone = false;
            // Téléphone : l'utilisateur pose lui-même le plateau, guidé à l'écran (PhoneTableGuide) ; l'étape attend
            // qu'il valide. Jamais de plateau deviné, donc ni délai ni « devant moi ».
            if (Evaveo.MRKit.Phone.PhoneMode.Active)
            {
                m_Phone = true;
                Evaveo.MRKit.Phone.PhoneMode.Request();   // le guide du téléphone (PhoneGuideUI) porte le message
                Tick(0f);
                return;
            }
            if (m_Driver.HasVrTable)
            {
                m_Driver.PlaceOnVrTable();
                Finish();
                return;
            }
            if (!m_State.SceneGranted)
            {
                Front(false);
                return;
            }
            m_Handle.Status(m_Text("anchor.look"));
            Tick(0f);
        }

        public void Tick(float dt)
        {
            if (!m_Running)
                return;
            if (m_Phone)
            {
                if (Evaveo.MRKit.Phone.PhoneMode.Validated)
                    Finish();
                return;
            }
            if (m_Driver.OnTable)
            {
                Finish();
                return;
            }
            m_Wait += dt;
            if (m_Wait < m_SearchSeconds)
                return;
            m_Wait = 0f;
            m_Misses++;
            if (m_Misses >= 2)
            {
                Front(false);
                return;
            }
            m_Handle.Fail(m_Text("anchor.notfound"));
        }

        public void TakeExit(string exitId)
        {
            if (!m_Running || m_Phone)
                return;
            switch (exitId)
            {
                case ExitRetry:
                    m_Driver.RequestScan();
                    m_Wait = 0f;
                    m_Handle.Status(m_Text("anchor.look"));
                    break;
                case ExitFront:
                    Front(false);
                    break;
                case ExitVirtual:
                    Front(true);
                    break;
            }
        }

        void Front(bool fallbackTable)
        {
            m_Driver.PlaceInFront(fallbackTable);
            Finish();
        }

        void Finish()
        {
            m_Running = false;
            m_Handle.Done();
        }
    }
}
