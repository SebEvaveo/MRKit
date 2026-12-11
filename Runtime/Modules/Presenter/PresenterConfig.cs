using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>Réglages du module « Presenter » (personnage présentateur) sur la fiche de l'XP.</summary>
    [Serializable]
    public sealed class PresenterConfig : ModuleConfig
    {
        [SerializeField, Tooltip("Prefab du personnage : MRPresenter à la racine, EvaboxFace + EvaboxSpeaker, Animator humanoïde.")]
        GameObject m_Prefab;
        [SerializeField, Tooltip("Ce qu'il dit et où il va (asset SO_Presenter_<Perso>, menu MRKit/Personnage).")]
        PresenterScript m_Script;
        [SerializeField, Tooltip("Échelle du personnage : 1 = taille réelle, debout à côté de la table.")]
        float m_Scale = 1f;
        [SerializeField, Tooltip("Hauteur du sol sous le plateau (m) : là où il pose les pieds. Table standard : 0,75.")]
        float m_FloorBelowBoard = 0.75f;
        [SerializeField, Tooltip("Attente après la pose du plateau avant qu'il apparaisse (s).")]
        float m_StartDelay = 1f;

        public override string ModuleId => PresenterModule.ModuleId;
        public override int CurrentVersion => 1;

        public GameObject Prefab => m_Prefab;
        public PresenterScript Script => m_Script;
        public float Scale => Mathf.Max(0.01f, m_Scale);
        public float FloorBelowBoard => m_FloorBelowBoard;
        public float StartDelay => m_StartDelay;

        public override IMRModule CreateModule() => new PresenterModule(this);

        public override string Validate()
        {
            if (m_Prefab == null) return "Présentateur : prefab du personnage manquant";
            if (m_Prefab.GetComponent<MRPresenter>() == null) return "Présentateur : le prefab n'a pas de MRPresenter à sa racine";
            if (m_Script == null) return "Présentateur : script (SO_Presenter_…) manquant";
            return null;
        }
    }
}
