using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Onglet « Modules » : socle, modules actifs par catégorie avec pastille, réglages dépliables, modules
    /// désactivés, déroulé du démarrage et sorties autorisées, catalogue d'ajout. Toute action passe par
    /// <see cref="XpModules"/> ; seule la fiche change, jamais la scène.
    /// </summary>
    public sealed class ModulesTab : IXpTab
    {
        internal const string StylePath = "Packages/com.evaveo.mrkit/Editor/Modules/Studio/Tabs/ModulesTab.uss";

        static readonly (ModuleCategory[] categories, string title)[] k_Groups =
        {
            (new[] { ModuleCategory.Platform }, "Plateforme"),
            (new[] { ModuleCategory.Space }, "Espace"),
            (new[] { ModuleCategory.Multiplayer }, "Multijoueur"),
            (new[] { ModuleCategory.Interaction }, "Interaction"),
            (new[] { ModuleCategory.Content, ModuleCategory.Media }, "Contenu et médias"),
            (new[] { ModuleCategory.Rendering }, "Rendu"),
            (new[] { ModuleCategory.Tools }, "Outils"),
        };

        const string k_Socle = "Rig · mains · manettes · laser · UI · barre d'état — toujours présents, sans réglage ici.";

        VisualElement m_Root;
        Action<string> m_Say;
        ExperienceDefinition m_Xp;
        readonly HashSet<string> m_Expanded = new();
        string m_Step;

        internal static string CategoryLabel(ModuleCategory c) => c switch
        {
            ModuleCategory.Content => "Contenu",
            ModuleCategory.Media => "Médias",
            _ => k_Groups.First(g => g.categories.Contains(c)).title,
        };

        public void Build(VisualElement root, Action<string> say)
        {
            m_Root = root is ScrollView scroll ? scroll.contentContainer : root;
            m_Say = say;
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
        }

        void Say(string message)
        {
            m_Say?.Invoke(message);
            Show(m_Xp);
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Root == null) return;
            m_Root.Clear();
            if (xp == null)
            {
                m_Root.Add(new Label("Sélectionner une XP dans la liste."));
                return;
            }
            if (PendingModuleAdd.Active)
            {
                var banner = new Label("Installation de " + PendingModuleAdd.Describe() + " — l'ajout reprendra après la recompilation.");
                banner.AddToClassList("mod-banner");
                m_Root.Add(banner);
            }

            var issues = XpModules.Diagnose(xp);
            var active = xp.Modules.Select((m, i) => (m, i)).Where(x => x.m != null && x.m.Enabled).ToList();
            var disabled = xp.Modules.Select((m, i) => (m, i)).Where(x => x.m != null && !x.m.Enabled).ToList();

            // En-tête
            var head = Card(string.IsNullOrEmpty(xp.DisplayName) ? xp.Id : xp.DisplayName);
            var headRow = Row();
            headRow.Add(Grow(new Label($"{active.Count} module{(active.Count > 1 ? "s" : "")} actif{(active.Count > 1 ? "s" : "")}" +
                                       (disabled.Count > 0 ? $", {disabled.Count} désactivé{(disabled.Count > 1 ? "s" : "")}" : "") +
                                       "  ·  " + (MRKitVersion.Unversioned ? "Kit (non versionné)" : "Kit v" + MRKitVersion.Current))));
            Button add = null;
            add = new Button(() => UnityEditor.PopupWindow.Show(add.worldBound, new ModuleCatalogPopup(xp, (message, id) =>
            {
                m_Expanded.Add(id);
                Say(message);
            }))) { text = "Ajouter un module" };
            add.AddToClassList("xp-btn-primary");
            add.SetEnabled(!PendingModuleAdd.Active);
            headRow.Add(add);
            head.Add(headRow);

            // Socle
            var socle = Card("Socle");
            var socleText = new Label(k_Socle);
            socleText.AddToClassList("mod-socle");
            socle.Add(socleText);

            // Modules actifs, par catégorie
            var modules = Card("Modules actifs");
            if (active.Count == 0) modules.Add(new Label("Aucun module : « Ajouter un module »."));
            var so = new SerializedObject(xp);
            var list = so.FindProperty("m_Modules");
            foreach (var (categories, title) in k_Groups)
            {
                var group = active.Where(x => categories.Contains(XpModules.Find(x.m.ModuleId)?.Category ?? ModuleCategory.Tools)).ToList();
                if (group.Count == 0) continue;
                var label = new Label(title.ToUpperInvariant());
                label.AddToClassList("mod-category");
                modules.Add(label);
                foreach (var (config, index) in group)
                    modules.Add(ActiveRow(xp, config, list.GetArrayElementAtIndex(index), so,
                        issues.Where(i => i.ModuleId == config.ModuleId).ToList()));
            }

            // Modules désactivés
            if (disabled.Count > 0)
            {
                var off = Card("Désactivés (réglages gardés)");
                foreach (var (config, _) in disabled) off.Add(DisabledRow(xp, config));
            }

            StartupCard(xp);
        }

        VisualElement ActiveRow(ExperienceDefinition xp, ModuleConfig config, SerializedProperty element, SerializedObject so,
            List<ModuleIssue> issues)
        {
            var id = config.ModuleId;
            var d = XpModules.Find(id);
            var box = new VisualElement();
            var row = Row();
            row.AddToClassList("mod-row");
            if (d?.Icon != null)
            {
                var icon = new Image { image = d.Icon };
                icon.AddToClassList("mod-icon");
                row.Add(icon);
            }
            var name = new Label(d != null && !string.IsNullOrEmpty(d.DisplayName) ? d.DisplayName : id) { tooltip = id };
            name.AddToClassList("mod-name");
            row.Add(name);
            var worst = XpModules.Worst(issues);
            var pill = new Label(PillText(worst)) { tooltip = string.Join("\n", issues.Select(i => i.Message)) };
            pill.AddToClassList("pill");
            pill.AddToClassList(PillClass(worst));
            row.Add(pill);
            if (worst == ModuleIssueKind.MissingPackage)
                row.Add(new Button(() => Say(XpModules.Add(xp, id))) { text = "Installer" });
            if (issues.Any(i => i.Kind == ModuleIssueKind.UpgradeAvailable))
                row.Add(new Button(() => Say(XpModules.Upgrade(xp))) { text = "Migrer" });
            var version = new Label($"v{config.Version}");
            version.AddToClassList("mod-version");
            row.Add(version);
            row.Add(new Button(() => AskRemove(xp, id)) { text = "Retirer" });
            var open = m_Expanded.Contains(id);
            row.Add(new Button(() =>
            {
                if (!m_Expanded.Remove(id)) m_Expanded.Add(id);
                Show(m_Xp);
            }) { text = open ? "▾" : "▸", tooltip = "Réglages" });
            box.Add(row);
            foreach (var i in issues.Where(i => i.Kind != ModuleIssueKind.Ready))
            {
                var sub = new Label(i.Message);
                sub.AddToClassList("mod-sub");
                box.Add(sub);
            }
            if (open)
            {
                var settings = new VisualElement();
                settings.AddToClassList("mod-settings");
                var field = new PropertyField(element, "Réglages");
                field.Bind(so);
                settings.Add(field);
                box.Add(settings);
            }
            return box;
        }

        VisualElement DisabledRow(ExperienceDefinition xp, ModuleConfig config)
        {
            var id = config.ModuleId;
            var d = XpModules.Find(id);
            var row = Row();
            row.AddToClassList("mod-row");
            var name = new Label(d != null && !string.IsNullOrEmpty(d.DisplayName) ? d.DisplayName : id) { tooltip = id };
            name.AddToClassList("mod-name");
            name.AddToClassList("mod-row--off");
            row.Add(name);
            row.Add(new Button(() => Say(XpModules.Add(xp, id))) { text = "Réactiver" });
            row.Add(new Button(() =>
            {
                if (EditorUtility.DisplayDialog("Supprimer les réglages", $"Supprimer de la fiche les réglages de {id} ? (Ctrl+Z pour annuler)",
                        "Supprimer", "Annuler"))
                    Say(XpModules.Remove(xp, id, true));
            }) { text = "Supprimer les réglages" });
            return row;
        }

        void AskRemove(ExperienceDefinition xp, string id)
        {
            var breaks = XpModules.WhatBreaks(xp, id);
            var text = $"Retirer {id} de {xp.Id} ? Ses réglages restent sur la fiche (module désactivé)." +
                       (breaks.Count > 0 ? "\n\nCe retrait touche aussi :\n• " + string.Join("\n• ", breaks) : "");
            switch (EditorUtility.DisplayDialogComplex("Retirer un module", text, "Retirer", "Annuler", "Retirer et supprimer les réglages"))
            {
                case 0: Say(XpModules.Remove(xp, id, false)); break;
                case 2: Say(XpModules.Remove(xp, id, true)); break;
            }
        }

        // ---------------------------------------------------------------- Démarrage

        void StartupCard(ExperienceDefinition xp)
        {
            var card = Card("Déroulé du démarrage");
            var steps = StartupPreview.Of(xp, out _, out var errors);
            if (steps.Count == 0)
            {
                card.Add(new Label("Aucune étape : le contenu démarre aussitôt."));
                return;
            }
            var chips = new VisualElement();
            chips.AddToClassList("step-row");
            for (var i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (i > 0)
                {
                    var arrow = new Label("→");
                    arrow.AddToClassList("step-arrow");
                    chips.Add(arrow);
                }
                var id = s.StepId;
                var chip = new Button(() => { m_Step = m_Step == id ? null : id; Show(m_Xp); })
                    { text = $"{id}  ({s.Phase})", tooltip = $"Module {s.ModuleId}" };
                chip.AddToClassList("step-chip");
                chip.EnableInClassList("step-chip--faulty", s.Faulty);
                chip.EnableInClassList("step-chip--on", m_Step == id);
                chips.Add(chip);
            }
            card.Add(chips);
            foreach (var e in errors)
            {
                var line = new Label(e);
                line.AddToClassList("xp-check");
                line.AddToClassList("xp-check-warn");
                card.Add(line);
            }
            var selected = steps.FirstOrDefault(s => s.StepId == m_Step);
            if (selected.StepId != null) card.Add(ExitsEditor(xp, selected));
        }

        VisualElement ExitsEditor(ExperienceDefinition xp, StepPreview step)
        {
            var box = new VisualElement();
            box.AddToClassList("step-detail");
            box.Add(new Label($"Sorties autorisées de « {step.StepId} » (module {step.ModuleId})"));
            var declared = step.Exits.Select(e => e.Id).ToList();
            if (declared.Count == 0)
            {
                box.Add(new Label("Cette étape ne déclare aucune sortie (erreur du module)."));
                return box;
            }
            // Sans règle = toutes autorisées, la première déclarée proposée en premier.
            var allowed = step.Allowed.Where(declared.Contains).ToList();
            if (allowed.Count == 0) allowed = declared.ToList();
            foreach (var exit in step.Exits)
            {
                var exitId = exit.Id;
                var text = ExitLabel(exit.Label);
                var toggle = new Toggle(text == exit.Label ? exitId : $"{text} ({exitId})") { value = allowed.Contains(exitId), tooltip = exit.Label };
                toggle.RegisterValueChangedCallback(e =>
                {
                    var next = declared.Where(x => x == exitId ? e.newValue : allowed.Contains(x)).ToList();
                    if (next.Count == 0)
                    {
                        toggle.SetValueWithoutNotify(true);
                        m_Say?.Invoke("ERREUR au moins une sortie doit rester autorisée");
                        return;
                    }
                    var first = allowed.FirstOrDefault(next.Contains) ?? next[0];
                    Say(XpModules.SetExitRule(xp, step.StepId, new[] { first }.Concat(next.Where(x => x != first)).ToList()));
                });
                box.Add(toggle);
            }
            var firstField = new DropdownField("Proposée en premier", allowed, allowed[0]);
            firstField.RegisterValueChangedCallback(e =>
                Say(XpModules.SetExitRule(xp, step.StepId, new[] { e.newValue }.Concat(allowed.Where(x => x != e.newValue)).ToList())));
            box.Add(firstField);
            return box;
        }

        /// <summary>Libellé d'une sortie : la clé du Kit traduite si la table est chargée, sinon la clé.</summary>
        static string ExitLabel(string key)
        {
            try
            {
                var text = TextSources.Current.Get("Kit", key, key);
                return string.IsNullOrEmpty(text) ? key : text;
            }
            catch (Exception) { return key; }
        }

        // ---------------------------------------------------------------- Mise en page

        static string PillText(ModuleIssueKind kind) => kind switch
        {
            ModuleIssueKind.MissingSetting => "réglage manquant",
            ModuleIssueKind.ExitToChoose => "sortie à choisir",
            ModuleIssueKind.MissingPackage => "paquet manquant",
            ModuleIssueKind.UpgradeAvailable => "mise à niveau",
            _ => "prêt",
        };

        static string PillClass(ModuleIssueKind kind) => kind switch
        {
            ModuleIssueKind.MissingSetting => "pill--setting",
            ModuleIssueKind.ExitToChoose => "pill--exit",
            ModuleIssueKind.MissingPackage => "pill--package",
            ModuleIssueKind.UpgradeAvailable => "pill--upgrade",
            _ => "pill--ready",
        };

        VisualElement Card(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("xp-card");
            var header = new Label(title.ToUpperInvariant());
            header.AddToClassList("xp-card-header");
            card.Add(header);
            m_Root.Add(card);
            return card;
        }

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("xp-row-tight");
            return row;
        }

        static T Grow<T>(T e) where T : VisualElement
        {
            e.style.flexGrow = 1;
            e.style.flexShrink = 1;
            return e;
        }
    }
}
