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
    /// Langues tab: the XP's texts and the Kit's shared ones as a spreadsheet (key × en fr el mt ar), editable,
    /// empty cells flagged ⚠, a « manquants en … » filter and each language's completion; below, the Google Sheet
    /// connection of each table (Tester / Tirer / Pousser) and this computer's OAuth client.
    /// </summary>
    [XpTabForModule("Localization", Label = "Langues", Icon = "d_TextAsset Icon")]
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

            var bar = new VisualElement();
            bar.AddToClassList("xp-row");
            m_Filter = new DropdownField("Afficher", new List<string> { "Tout" }, 0);
            m_Filter.RegisterValueChangedCallback(_ => Refill());
            bar.Add(m_Filter);
            var newKey = new TextField { style = { minWidth = 180, marginLeft = 8 } };
            bar.Add(newKey);
            bar.Add(new Button(() =>
            {
                var table = LocTables.XpTable(m_Xp?.Id);
                if (table == null) { Say("ERREUR pas de table pour cette XP : la créer d'abord."); return; }
                LocTables.AddKey(table, newKey.value);
                AssetDatabase.SaveAssets();
                newKey.value = "";
                Reload();
            }) { text = "Ajouter la clé" });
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
            var codes = LocTables.Codes;
            BuildColumns(codes);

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
                    title = LocRules.NativeName(c) + $" ({c})",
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
