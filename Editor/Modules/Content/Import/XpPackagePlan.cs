using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content.Import
{
    public enum XpFileAction { Add, Update, Same, Remove }

    public sealed class XpPlannedFile
    {
        /// <summary>Relatif au dossier du paquet de l'XP (<c>Storyboard/</c>), ou <see cref="XpPackagePlan.ContentFile"/>.</summary>
        public string Path;
        public XpFileAction Action;
        /// <summary>Retouché dans Unity depuis le dernier import : copié dans la sauvegarde avant d'être remplacé.</summary>
        public bool LocalEdit;
        public string Sha;
        public long Size;
    }

    /// <summary>
    /// Ce qu'un import ferait, calculé sans rien écrire : XP visée (par identifiant storyboard, sinon par code), fichiers
    /// ajoutés / mis à jour / retirés, contenu Kit converti. <see cref="XpPackageImporter.Apply"/> l'exécute.
    /// </summary>
    public sealed class XpPackagePlan
    {
        public const string Format = "mrkit-xp-package";
        public const int MaxFormatVersion = 1;
        /// <summary>Sous-dossier de l'XP où vivent les fichiers du paquet (gérés par l'import).</summary>
        public const string PackageDir = "Storyboard";
        /// <summary>Fichier caché (Unity ne l'importe pas) : identifiant, version, empreintes des fichiers gérés.</summary>
        public const string RecordFile = ".mrkit-import.json";
        public const string BackupDir = ".mrkit-backup";
        public const string Generated = "content/content.generated.json";
        /// <summary>Contenu Kit final, relatif au dossier de l'XP.</summary>
        public const string ContentFile = "Content/content.json";
        /// <summary>Retouches locales, relatif au dossier de l'XP : jamais écrasé par l'import.</summary>
        public const string OverridesFile = "Content/content.overrides.json";

        public string PackagePath, Uid, Code, Title, Version, PreviousVersion, PackageHash, DefaultLanguage, ExportedAt;
        public Dictionary<string, object> Manifest;
        public List<string> Languages = new List<string>(), Errors = new List<string>(), Warnings = new List<string>(), Notes = new List<string>();
        /// <summary>Id Kit de l'XP (fiche), dossier de l'XP, dossier du paquet.</summary>
        public string XpId, XpFolder;
        public string PackageFolder => XpFolder + "/" + PackageDir;
        public bool IsNew, NeedsAdopt, SamePackage, IncludesMedia;
        /// <summary>Raison du refus ; null = l'import peut se faire.</summary>
        public string Conflict;
        public List<XpPlannedFile> Files = new List<XpPlannedFile>();
        /// <summary>Problèmes du contenu converti tel que le lit le Kit (<see cref="ContentLoader"/>).</summary>
        public List<string> ContentProblems = new List<string>();

        internal byte[] ContentBytes;
        internal Dictionary<string, string> PreviousFiles = new Dictionary<string, string>();

        public bool CanApply => Conflict == null;
        public int Count(XpFileAction a) => Files.Count(f => f.Action == a);
        public int LocalEdits => Files.Count(f => f.LocalEdit && f.Action != XpFileAction.Same);

        // ------------------------------------------------------------------------------------------------- calcul
        public static XpPackagePlan Make(string zipPath, bool adopt = false, string root = null)
        {
            var plan = new XpPackagePlan { PackagePath = zipPath };
            try { Fill(plan, zipPath, adopt, (root ?? StudioSettings.instance.XpRoot).TrimEnd('/')); }
            catch (Exception e) { plan.Conflict = "Paquet illisible : " + e.Message; }
            plan.Files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            return plan;
        }

        static void Fill(XpPackagePlan plan, string zipPath, bool adopt, string root)
        {
            using var zip = OpenZip(zipPath);
            var manEntry = zip.GetEntry("manifest.json");
            if (manEntry == null) { plan.Conflict = "Ce fichier n'est pas un paquet XP : manifest.json absent."; return; }
            if (!(MiniJson.Parse(ReadText(manEntry)) is Dictionary<string, object> man)) { plan.Conflict = "manifest.json n'est pas un objet."; return; }
            plan.Manifest = man;
            if (MiniJson.Str(man, "format") != Format) { plan.Conflict = "Format inconnu : " + MiniJson.Str(man, "format"); return; }
            if ((MiniJson.Num(man, "formatVersion") ?? 0) > MaxFormatVersion)
            {
                plan.Conflict = "Paquet d'une version plus récente du storyboard : mettre à jour le Kit.";
                return;
            }

            var xp = MiniJson.Obj(man, "xp") ?? new Dictionary<string, object>();
            plan.Uid = MiniJson.Str(xp, "uid");
            plan.Code = MiniJson.Str(xp, "code");
            plan.Title = MiniJson.Str(xp, "title");
            plan.Version = Json.Text(xp, "version");
            plan.ExportedAt = MiniJson.Str(man, "exportedAt");
            plan.PackageHash = MiniJson.Str(man, "packageHash");
            plan.Languages = Json.Strings(MiniJson.Arr(man, "languages"));
            plan.DefaultLanguage = MiniJson.Str(man, "defaultLanguage") ?? plan.Languages.FirstOrDefault();
            if (plan.DefaultLanguage != null && plan.Languages.Remove(plan.DefaultLanguage)) plan.Languages.Insert(0, plan.DefaultLanguage);
            plan.IncludesMedia = man.TryGetValue("includesMedia", out var im) && im is bool b && b;
            var validation = MiniJson.Obj(man, "validation");
            plan.Errors = Json.Strings(MiniJson.Arr(validation, "errors"));
            plan.Warnings = Json.Strings(MiniJson.Arr(validation, "warnings"));
            if (string.IsNullOrEmpty(plan.Uid)) { plan.Conflict = "Le paquet n'a pas d'identifiant d'XP (xp.uid)."; return; }
            if (string.IsNullOrWhiteSpace(plan.Code))
            {
                plan.Conflict = "L'XP n'a pas de code : le renseigner dans le storyboard (Saisie › Expérience) puis exporter à nouveau.";
                return;
            }

            // L'XP : d'abord par identifiant (survit à un changement de code), sinon par code.
            ImportRecord rec = null;
            foreach (var (folder, r) in ExistingRecords(root))
                if (r.uid == plan.Uid) { plan.XpFolder = folder; rec = r; break; }
            if (rec != null)
            {
                plan.XpId = rec.xpId ?? Path.GetFileName(plan.XpFolder);
                plan.PreviousVersion = rec.version;
                plan.SamePackage = !string.IsNullOrEmpty(plan.PackageHash) && rec.packageHash == plan.PackageHash;
                if (rec.code != plan.Code) plan.Notes.Add($"Le code de l'XP a changé ({rec.code} → {plan.Code}) : l'XP garde son id « {plan.XpId} ».");
                plan.PreviousFiles = rec.files ?? new Dictionary<string, string>();
            }
            else
            {
                plan.XpId = IdFromCode(plan.Code);
                if (plan.XpId == null) { plan.Conflict = $"Code « {plan.Code} » sans lettre ni chiffre : impossible d'en faire un id d'XP."; return; }
                plan.XpFolder = root + "/" + plan.XpId;
                var other = ReadRecord(plan.XpFolder + "/" + PackageDir);
                if (other != null)
                {
                    plan.Conflict = $"{plan.XpFolder} contient déjà une autre XP du storyboard ({other.code}, identifiant {other.uid}). Changer le code de l'XP dans le storyboard.";
                    return;
                }
                if (Directory.Exists(plan.XpFolder))
                {
                    plan.NeedsAdopt = true;
                    if (!adopt)
                    {
                        plan.Conflict = $"L'XP « {plan.XpId} » existe déjà ({plan.XpFolder}) mais n'a jamais reçu de paquet. Cocher « Reprendre l'XP existante » pour la mettre à jour : ses fichiers hors du paquet sont gardés.";
                        return;
                    }
                }
                else plan.IsNew = true;
            }

            // Fichiers du paquet → Storyboard/
            var seen = new HashSet<string>();
            byte[] generated = null;
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith("/")) continue;
                var rel = e.FullName;
                if (!SafeRel(rel)) { plan.Conflict = "Chemin refusé dans le paquet : " + rel; return; }
                if (rel == RecordFile || rel.StartsWith(BackupDir + "/")) continue;
                if (rel == Generated) generated = ReadBytes(e);
                string sha;
                using (var st = e.Open()) sha = Sha(st);
                seen.Add(rel);
                plan.Files.Add(Planned(plan, rel, plan.PackageFolder + "/" + rel, sha, e.Length));
            }

            // Contenu Kit = conversion du contenu généré + retouches locales.
            if (generated != null)
            {
                var content = StoryboardContent.Convert(Encoding.UTF8.GetString(generated), plan.XpId, plan.Notes);
                var overrides = plan.XpFolder + "/" + OverridesFile;
                if (File.Exists(overrides))
                {
                    try
                    {
                        if (MiniJson.Parse(File.ReadAllText(overrides)) is Dictionary<string, object> ov && ov.Count > 0)
                        {
                            content = (Dictionary<string, object>)ContentMerge.Merge(content, ov);
                            plan.Notes.Add($"Retouches locales appliquées ({OverridesFile}).");
                        }
                    }
                    catch (FormatException e) { plan.Warnings.Add($"{OverridesFile} ignoré, JSON invalide : {e.Message}"); }
                }
                var text = MiniJsonWriter.Write(content);
                plan.ContentBytes = new UTF8Encoding(false).GetBytes(text);
                plan.ContentProblems = ContentLoader.Load(text).Problems;
                seen.Add(ContentFile);
                plan.Files.Add(Planned(plan, ContentFile, plan.XpFolder + "/" + ContentFile, Sha(plan.ContentBytes), plan.ContentBytes.Length));
            }
            else plan.Warnings.Add("Le paquet ne contient pas de " + Generated + " : le contenu Kit n'est pas touché.");

            // Fichiers du précédent import absents du nouveau paquet
            foreach (var kv in plan.PreviousFiles)
            {
                if (seen.Contains(kv.Key) || !SafeRel(kv.Key)) continue;
                if (kv.Key == ContentFile) continue;   // jamais retiré : seul un paquet avec contenu le remplace
                if (!plan.IncludesMedia && kv.Key.StartsWith("media/")) continue;   // paquet léger : médias gardés
                var abs = plan.PackageFolder + "/" + kv.Key;
                if (!File.Exists(abs)) continue;
                var disk = ShaFile(abs);
                plan.Files.Add(new XpPlannedFile { Path = kv.Key, Action = XpFileAction.Remove, Sha = disk, LocalEdit = disk != kv.Value, Size = new FileInfo(abs).Length });
            }
            if (!plan.IncludesMedia) plan.Notes.Add("Paquet sans médias : les images et vidéos déjà importées sont gardées.");
        }

        static XpPlannedFile Planned(XpPackagePlan plan, string rel, string abs, string sha, long size)
        {
            var f = new XpPlannedFile { Path = rel, Sha = sha, Size = size, Action = XpFileAction.Add };
            if (!File.Exists(abs)) return f;
            var disk = ShaFile(abs);
            f.Action = disk == sha ? XpFileAction.Same : XpFileAction.Update;
            // Retouché depuis le dernier import, ou présent avant la reprise d'une XP existante.
            f.LocalEdit = plan.PreviousFiles.TryGetValue(rel, out var prev) ? prev != disk : f.Action == XpFileAction.Update;
            return f;
        }

        /// <summary>« SOL-01 » → « SOL01 », « 3D tour » → « Xp3Dtour » : lettres et chiffres, commence par une lettre (règle des id d'XP).</summary>
        public static string IdFromCode(string code)
        {
            var id = Regex.Replace(code ?? "", "[^A-Za-z0-9]", "");
            if (id.Length == 0) return null;
            return char.IsLetter(id[0]) ? id : "Xp" + id;
        }

        // ------------------------------------------------------------------------------------------- enregistrement
        [Serializable]
        internal sealed class ImportRecord
        {
            public string uid, code, xpId, version, packageHash, importedAt, generator;
            public Dictionary<string, string> files = new Dictionary<string, string>();

            public string ToJson() => MiniJsonWriter.Write(new Dictionary<string, object>
            {
                ["uid"] = uid, ["code"] = code, ["xpId"] = xpId, ["version"] = version, ["packageHash"] = packageHash,
                ["importedAt"] = importedAt, ["generator"] = generator,
                ["files"] = files.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => (object)kv.Value),
            });

            public static ImportRecord FromJson(string json)
            {
                if (!(MiniJson.Parse(json) is Dictionary<string, object> o)) return null;
                var r = new ImportRecord
                {
                    uid = MiniJson.Str(o, "uid"), code = MiniJson.Str(o, "code"), xpId = MiniJson.Str(o, "xpId"),
                    version = MiniJson.Str(o, "version"), packageHash = MiniJson.Str(o, "packageHash"),
                    importedAt = MiniJson.Str(o, "importedAt"), generator = MiniJson.Str(o, "generator"),
                };
                var files = MiniJson.Obj(o, "files");
                if (files != null)
                    foreach (var kv in files)
                        if (kv.Value is string s) r.files[kv.Key] = s;
                return r;
            }
        }

        static IEnumerable<(string folder, ImportRecord record)> ExistingRecords(string root)
        {
            if (!Directory.Exists(root)) yield break;
            foreach (var d in Directory.GetDirectories(root))
            {
                var folder = d.Replace('\\', '/');
                var r = ReadRecord(folder + "/" + PackageDir);
                if (r != null) yield return (folder, r);
            }
        }

        internal static ImportRecord ReadRecord(string packageFolder)
        {
            var p = packageFolder + "/" + RecordFile;
            if (!File.Exists(p)) return null;
            try { return ImportRecord.FromJson(File.ReadAllText(p)); }
            catch (FormatException) { return null; }
        }

        // ------------------------------------------------------------------------------------------------ outils
        internal static bool SafeRel(string p) =>
            !string.IsNullOrEmpty(p) && !p.StartsWith("/") && !p.Contains("\\") && !p.Contains(":") &&
            !p.Split('/').Any(seg => seg == ".." || seg == "." || seg.Length == 0) && !System.IO.Path.IsPathRooted(p);

        internal static ZipArchive OpenZip(string path) => new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read, false);
        internal static string ReadText(ZipArchiveEntry e) { using var r = new StreamReader(e.Open(), Encoding.UTF8); return r.ReadToEnd(); }
        static byte[] ReadBytes(ZipArchiveEntry e) { using var st = e.Open(); using var ms = new MemoryStream(); st.CopyTo(ms); return ms.ToArray(); }
        static string Sha(Stream st) { using var h = SHA256.Create(); return Hex(h.ComputeHash(st)); }
        internal static string Sha(byte[] b) { using var h = SHA256.Create(); return Hex(h.ComputeHash(b)); }
        internal static string ShaFile(string p) { using var st = File.OpenRead(p); return Sha(st); }
        static string Hex(byte[] b) { var sb = new StringBuilder(b.Length * 2); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
    }
}
