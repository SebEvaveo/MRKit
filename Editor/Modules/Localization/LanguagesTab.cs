using Evaveo.MRKit.Editor;
using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Localization;
using Evaveo.MRKit.Localization.Editor;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Langues tab: the project's languages (= its locales, + / −), the XP's language profile (languages offered, language
    /// it is written in ★, default, mode, fallback), the missing-texts report; then the XP's texts and the Kit's shared
    /// ones as a spreadsheet (key × the XP's languages), editable, empty cells flagged ⚠, a « manquants en … » filter and
    /// each language's completion; below, the Google Sheet connection of each table and this computer's OAuth client.
    /// </summary>
    [XpTabForModule("Localization", Label = "Langues", Icon = "d_TextAsset Icon", AlwaysVisible = true)]
    public sealed class LanguagesTab : IXpTab
    {
        const string k_Missing = "⚠";

        Action<string> m_Say;
        ExperienceDefinition m_Xp;
        Label m_Stats;
        DropdownField m_Filter;
        MultiColumnListView m_Grid;
        VisualElement m_Connection;
        VisualElement m_Create;
        Label m_Conflicts;
        VisualElement m_Project;
        VisualElement m_Profile;
        Label m_Report;
        readonly List<LocGrid.Row> m_Rows = new();
        LocGrid m_Model;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;

            var setup = new VisualElement();
            setup.AddToClassList("xp-row");
            setup.Add(new Button(() => { Say(KitLocSetup.Ensure()); Reload(); }) { text = "Mettre en place les langues" });
            m_Create = new VisualElement();
            m_Create.AddToClassList("xp-row");
            setup.Add(m_Create);
            root.Add(setup);

            var projectTitle = new Label("Langues du projet");
            projectTitle.AddToClassList("xp-title");
            root.Add(projectTitle);
            m_Project = new VisualElement();
            root.Add(m_Project);
            var profileTitle = new Label("Langues de cette XP");
            profileTitle.AddToClassList("xp-title");
            profileTitle.style.marginTop = 8;
            root.Add(profileTitle);
            m_Profile = new VisualElement();
            root.Add(m_Profile);
            m_Report = new Label { style = { whiteSpace = WhiteSpace.Normal, marginTop = 4, opacity = 0.85f } };
            root.Add(m_Report);

            var bar = new VisualElement();
            bar.AddToClassList("xp-row");
            m_Filter = new DropdownField("Afficher", new List<string> { "Tout" }, 0);
            m_Filter.RegisterValueChangedCallback(_ => Refill());
            bar.Add(m_Filter);
            var newKey = new TextField("Nouvelle clé") { style = { minWidth = 320, marginLeft = 8 }, tooltip = "Clé à ajouter à la table de l'XP ; Entrée pour valider." };
            bar.Add(newKey);
            void AddKeyNow()
            {
                var table = LocTables.XpTable(m_Xp?.Id);
                if (table == null) { Say($"ERREUR pas de table pour {m_Xp?.Id} : « Créer la table » en haut de l'onglet."); return; }
                var key = (newKey.value ?? "").Trim();
                var message = LocTables.AddKey(table, key);
                Say(message);
                if (!message.StartsWith("OK")) return;
                AssetDatabase.SaveAssets();
                newKey.value = "";
                m_Filter.index = 0;
                Reload();
                Reveal(key);
            }
            newKey.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter) AddKeyNow(); });
            bar.Add(new Button(AddKeyNow) { text = "Ajouter la clé" });
            root.Add(bar);

            m_Stats = new Label { style = { marginTop = 4, opacity = 0.8f } };
            root.Add(m_Stats);

            m_Grid = new MultiColumnListView
            {
                itemsSource = m_Rows,
                fixedItemHeight = 24,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                style = { minHeight = 300, flexGrow = 1, marginTop = 4 },
            };
            root.Add(m_Grid);

            var title = new Label("Connexion Google Sheets");
            title.AddToClassList("xp-title");
            title.style.marginTop = 12;
            root.Add(title);
            m_Connection = new VisualElement();
            root.Add(m_Connection);
            m_Conflicts = new Label { style = { whiteSpace = WhiteSpace.Normal, color = new Color(1f, 0.6f, 0.3f) } };
            root.Add(m_Conflicts);
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            Reload();
        }

        void Say(string s) => m_Say?.Invoke(s);

        void Reload()
        {
            BuildProject();
            BuildProfile();
            var (offered, _) = LocReport.ProfileOf(m_Xp);
            var codes = m_Xp != null && LocReport.ConfigOf(m_Xp) != null ? offered : (List<string>)LocTables.Codes.ToList();
            BuildColumns(codes);
            m_Report.text = m_Xp == null ? "" : "Textes manquants (chaîne de repli de chaque langue) :\n" + LocReport.Of(m_Xp).Describe();

            var kit = LocTables.KitTable;
            var xpTable = LocTables.XpTable(m_Xp?.Id);
            m_Create.Clear();
            if (m_Xp != null && xpTable == null)
                m_Create.Add(new Button(() => { LocTables.CreateXpTable(m_Xp.Id); AssetDatabase.SaveAssets(); Say($"OK table « {m_Xp.Id} » créée."); Reload(); })
                    { text = $"Créer la table « {m_Xp.Id} »" });

            var tables = LocTables.XpTables(m_Xp?.Id);
            m_Model = new LocGrid(codes, tables.SelectMany(t => LocTables.Rows(t, false)).Concat(LocTables.Rows(kit, true)));
            var choices = new List<string> { "Tout" };
            choices.AddRange(codes.Select(c => $"Manquants en {c}"));
            var keep = m_Filter.index;
            m_Filter.choices = choices;
            m_Filter.index = keep >= 0 && keep < choices.Count ? keep : 0;
            m_Stats.text = codes.Count == 0
                ? "Langues non installées : « Mettre en place les langues »."
                : string.Join("   ", codes.Select(c => $"{c} {Mathf.RoundToInt(m_Model.Completion(c) * 100)} % ({m_Model.Missing(c)} manquants)"))
                  + $"   ·   {m_Model.Rows.Count} clés (Kit = partagées)";
            Refill();
            BuildConnection(tables.Select(t => t.TableCollectionName).ToList());
        }

        /// <summary>Scrolls the grid to the XP row of <paramref name="key"/> and selects it.</summary>
        void Reveal(string key)
        {
            var at = m_Rows.FindIndex(r => r.Key == key && !r.Shared);
            if (at < 0) return;
            m_Grid.schedule.Execute(() => { m_Grid.ScrollToItem(at); m_Grid.SetSelection(at); });
        }

        void Refill()
        {
            m_Rows.Clear();
            if (m_Model != null)
            {
                var i = m_Filter.index;
                var code = i > 0 && i - 1 < m_Model.Codes.Count ? m_Model.Codes[i - 1] : null;
                m_Rows.AddRange(m_Model.Filter(code));
            }
            m_Grid.RefreshItems();
        }

        void BuildColumns(IReadOnlyList<string> codes)
        {
            m_Grid.columns.Clear();
            m_Grid.columns.Add(new Column
            {
                title = "clé",
                width = 220,
                makeCell = () => new Label(),
                bindCell = (e, i) =>
                {
                    var r = m_Rows[i];
                    ((Label)e).text = r.Shared ? $"Kit · {r.Key}" : r.Key;
                    e.style.opacity = r.Shared ? 0.6f : 1f;
                },
            });
            foreach (var code in codes)
            {
                var c = code;
                m_Grid.columns.Add(new Column
                {
                    title = (c == Authored ? "★ " : "") + LocRules.NativeName(c) + $" ({c})",
                    width = 200,
                    stretchable = true,
                    makeCell = () =>
                    {
                        var f = new TextField { isDelayed = true };
                        f.style.unityTextGenerator = TextGeneratorType.Advanced;
                        if (LocRules.IsRtl(c))
                            f.languageDirection = LanguageDirection.RTL;
                        f.RegisterValueChangedCallback(ev =>
                        {
                            if (f.userData is not LocGrid.Row row || ev.newValue == ev.previousValue)
                                return;
                            var collection = LocalizationEditorSettings.GetStringTableCollection(row.Table);
                            if (collection == null)
                                return;
                            LocTables.SetCell(collection, row.Key, c, ev.newValue);
                            row.Values[c] = ev.newValue;
                            AssetDatabase.SaveAssets();
                            KitLoc.Reload();
                            Mark(f, ev.newValue);
                        });
                        return f;
                    },
                    bindCell = (e, i) =>
                    {
                        var f = (TextField)e;
                        var row = m_Rows[i];
                        f.userData = row;
                        var v = row.Get(c) ?? "";
                        f.SetValueWithoutNotify(v);
                        Mark(f, v);
                    },
                });
            }
        }

        string Authored
        {
            get
            {
                var config = LocReport.ConfigOf(m_Xp);
                return config == null ? null : string.IsNullOrEmpty(config.AuthoredLanguage) ? LocLanguages.Source : config.AuthoredLanguage;
            }
        }

        void BuildProject()
        {
            m_Project.Clear();
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            row.style.flexWrap = Wrap.Wrap;
            var source = LocLanguages.Source;
            foreach (var code in LocLanguages.Codes)
            {
                var c = code;
                var chip = new VisualElement { style = { flexDirection = FlexDirection.Row, marginRight = 8 } };
                var name = new Label($"{LocRules.NativeName(c)} ({c}){(c == source ? " · source" : "")}{(LocRules.IsRtl(c) ? " · rtl" : "")}")
                    { style = { unityTextGenerator = TextGeneratorType.Advanced, unityTextAlign = TextAnchor.MiddleLeft } };
                chip.Add(name);
                if (c != source)
                    chip.Add(new Button(() =>
                    {
                        if (!EditorUtility.DisplayDialog("Retirer une langue",
                                $"Retirer « {c} » du projet ? Ses tables (Kit et toutes les XP) sont supprimées. Les colonnes du Google Sheet restent.",
                                "Retirer", "Annuler"))
                            return;
                        Say(LocLanguages.Remove(c));
                        Reload();
                    }) { text = "−", tooltip = $"Retirer {c} du projet" });
                row.Add(chip);
            }
            m_Project.Add(row);

            var add = new VisualElement();
            add.AddToClassList("xp-row");
            var newCode = new TextField("Nouvelle langue (code)") { style = { minWidth = 280 }, tooltip = "Code ISO : it, es, de, pt-BR… ; Entrée pour valider." };
            var native = new TextField("Nom affiché (vide = celui de la culture)") { style = { minWidth = 380 } };
            add.Add(newCode);
            add.Add(native);
            void AddLanguageNow()
            {
                var code = (newCode.value ?? "").Trim();
                if (code.Length == 0) { Say("ERREUR taper le code de la langue (ex. « it »)."); return; }
                Say($"Ajout de la langue « {code} » (une table par collection, quelques secondes)…");
                var name = native.value;
                EditorApplication.delayCall += () => { Say(LocLanguages.Add(code, name)); Reload(); };
            }
            newCode.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter) AddLanguageNow(); });
            add.Add(new Button(AddLanguageNow) { text = "+ Ajouter la langue" });
            add.Add(new Button(() => { Say(LocLanguages.MoveToProject()); Reload(); })
                { text = "Ranger dans le projet", tooltip = $"Déplace réglages et locales encore dans le paquet vers {LocLanguages.Folder}" });
            m_Project.Add(add);
        }

        void BuildProfile()
        {
            m_Profile.Clear();
            var config = LocReport.ConfigOf(m_Xp);
            if (m_Xp == null || config == null)
            {
                m_Profile.Add(new Label(m_Xp == null ? "Sélectionner une XP." : "Pas de module Langues sur cette fiche : l'XP n'est pas traduite (les langues du projet ci-dessus restent réglables)."));
                if (m_Xp != null)
                {
                    var xpId = m_Xp.Id;
                    m_Profile.Add(new Button(() => { Say(XpCli.AddModule(xpId, "Localization")); Reload(); })
                        { text = "Ajouter le module Langues à cette fiche", style = { alignSelf = Align.FlexStart } });
                }
                return;
            }
            var id = m_Xp.Id;
            var project = LocLanguages.Codes;
            var chosen = config.Languages.ToList();

            var offered = new VisualElement();
            offered.AddToClassList("xp-row");
            offered.style.flexWrap = Wrap.Wrap;
            offered.Add(new Label("Proposées :") { style = { unityTextAlign = TextAnchor.MiddleLeft, marginRight = 6 } });
            foreach (var code in project)
            {
                var c = code;
                var t = new Toggle($"{c}") { value = chosen.Count == 0 || chosen.Contains(c), style = { marginRight = 8 } };
                t.RegisterValueChangedCallback(ev =>
                {
                    var now = (chosen.Count == 0 ? project.ToList() : chosen).Where(x => x != c).ToList();
                    if (ev.newValue) now.Add(c);
                    var list = project.Where(now.Contains).ToList();
                    Say(XpLang.SetXp(id, "languages", list.Count == project.Count ? "" : string.Join(", ", list)));
                    Reload();
                });
                offered.Add(t);
            }
            m_Profile.Add(offered);

            var row = new VisualElement();
            row.AddToClassList("xp-row");
            var none = "—";
            var options = new List<string> { none };
            options.AddRange(project);
            DropdownField Pick(string label, string field, string value, string tooltip)
            {
                var d = new DropdownField(label, options, Math.Max(0, options.IndexOf(string.IsNullOrEmpty(value) ? none : value))) { tooltip = tooltip };
                d.RegisterValueChangedCallback(ev => { Say(XpLang.SetXp(id, field, ev.newValue == none ? "" : ev.newValue)); Reload(); });
                return d;
            }
            row.Add(Pick("★ Écrite en", "authored", config.AuthoredLanguage, "Langue d'écriture : repli de toute langue où un texte manque (— = source du projet)."));
            row.Add(Pick("Par défaut", "default", config.DefaultLanguage, "Langue au premier lancement (— = système, sinon langue d'écriture)."));
            var mode = new EnumField("Mode", config.Mode) { tooltip = "Choice : le joueur choisit. Forced : langue par défaut imposée, pas de sélecteur. System : langue de l'appareil." };
            mode.RegisterValueChangedCallback(ev => { Say(XpLang.SetXp(id, "mode", ev.newValue.ToString())); Reload(); });
            row.Add(mode);
            m_Profile.Add(row);

            var fallback = new TextField("Repli avant ★ (ex. « en »)") { value = string.Join(", ", config.Fallback), isDelayed = true };
            fallback.RegisterValueChangedCallback(ev => { Say(XpLang.SetXp(id, "fallback", ev.newValue)); Reload(); });
            m_Profile.Add(fallback);
            var problem = config.Validate();
            if (!string.IsNullOrEmpty(problem))
                m_Profile.Add(new Label("⚠ " + problem) { style = { color = new Color(1f, 0.6f, 0.3f) } });
        }

        static void Mark(TextField f, string value)
        {
            var missing = string.IsNullOrEmpty(value);
            f.tooltip = missing ? $"{k_Missing} à traduire" : "";
            f.style.backgroundColor = missing ? new Color(0.55f, 0.35f, 0.1f, 0.35f) : StyleKeyword.Null;
        }

        void BuildConnection(List<string> xpTables)
        {
            m_Connection.Clear();
            var cred = SheetLink.LoadCredentials();
            var id = new TextField("Client ID OAuth") { value = cred.clientId ?? "" };
            var secret = new TextField("Client secret") { value = cred.clientSecret ?? "", isPasswordField = true };
            var save = new Button(() =>
            {
                SheetLink.SaveCredentials(new SheetLink.Credentials { clientId = id.value.Trim(), clientSecret = secret.value.Trim() });
                Say($"OK identifiants enregistrés sur ce poste ({SheetLink.CredentialsPath}, non versionné).");
            }) { text = "Enregistrer (ce poste)" };
            m_Connection.Add(new Label("Identifiants Google de ce poste — jamais dans Plastic. La 1re action ouvre le navigateur pour autoriser.")
                { style = { opacity = 0.7f, whiteSpace = WhiteSpace.Normal } });
            m_Connection.Add(id);
            m_Connection.Add(secret);
            m_Connection.Add(save);

            foreach (var t in xpTables)
                m_Connection.Add(TableConnection(t));
            m_Connection.Add(TableConnection(KitLoc.KitTable));
        }

        VisualElement TableConnection(string table)
        {
            var box = new VisualElement { style = { marginTop = 8 } };
            var link = SheetLink.Get(table);
            var head = new Label($"Table « {table} »");
            head.AddToClassList("xp-title");
            box.Add(head);
            var sheet = new TextField("Google Sheet (URL ou ID)") { value = link.spreadsheetId ?? "" };
            var tab = new TextField("Onglet") { value = string.IsNullOrEmpty(link.tab) ? table : link.tab };
            box.Add(sheet);
            box.Add(tab);
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            row.Add(new Button(() =>
            {
                SheetLink.Set(new SheetLink.Link { table = table, spreadsheetId = SheetLink.ParseSpreadsheetId(sheet.value), tab = tab.value.Trim() });
                sheet.value = SheetLink.Get(table).spreadsheetId;
                Say($"OK liaison de « {table} » enregistrée ({SheetLink.LinksPath}).");
            }) { text = "Enregistrer la liaison" });
            row.Add(new Button(() => Say(SheetLink.Test(table))) { text = "Tester" });
            row.Add(new Button(() =>
            {
                var path = EditorUtility.OpenFilePanel($"Onglet « {table} » en TSV", "", "tsv,txt");
                if (string.IsNullOrEmpty(path))
                    return;
                var dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(LocalizationEditorSettings.GetStringTableCollection(table)));
                Say(LocTsvImport.Import(table, dir, path));
                Reload();
            }) { text = "Importer un TSV…" });
            row.Add(new Button(() => { Say(SheetLink.Pull(table)); Reload(); }) { text = "⇩ Tirer du Sheet" });
            row.Add(new Button(() =>
            {
                var conflicts = new List<SheetMerge.Conflict>();
                Say(SheetLink.Push(table, conflicts));
                m_Conflicts.text = conflicts.Count == 0 ? "" :
                    "Conflits non poussés (modifiés dans Unity ET dans le Sheet depuis le dernier tirage) :\n" +
                    string.Join("\n", conflicts.Select(c => $"  {c.Key} [{c.Code}] — Unity : « {c.Local} » / Sheet : « {c.Remote} »"));
            }) { text = "⇧ Pousser vers le Sheet" });
            box.Add(row);
            return box;
        }
    }
}
