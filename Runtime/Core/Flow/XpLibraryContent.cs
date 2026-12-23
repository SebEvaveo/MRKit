using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Contenu de l'APK unique (fiche en livraison « APK unique ») : une bibliothèque des XP publiées en données, posée
    /// sur la table scannée (bord côté utilisateur, en pupitre), sinon devant lui. Pour chaque XP : vignette,
    /// description, version, taille, état (à télécharger, téléchargée, APK à mettre à jour) ; Télécharger, Ouvrir,
    /// Supprimer du casque ; « Actualiser » relit le manifeste (nouvelles XP, nouvelles versions). Manifeste,
    /// catalogue et vignettes sont gardés sur le casque : hors ligne, les XP téléchargées restent jouables.
    /// </summary>
    public sealed class XpLibraryContent : MonoBehaviour, IXpContent
    {
        [Tooltip("Le prefab de la bibliothèque du kit (PF_MRLibraryPanel).")]
        [SerializeField] GameObject m_PanelPrefab;

        [Header("Placement sur la table")]
        [Tooltip("Garde entre le bas du panneau et le dessus de table, en mètres (le panneau est posé, il ne traverse pas la table).")]
        [SerializeField, Range(0f, 0.2f)] float m_Clearance = 0.02f;
        [Tooltip("Distance du bord de table vers l'intérieur, en mètres (négatif : au-delà du bord).")]
        [SerializeField, Range(-0.3f, 0.5f)] float m_Inset = 0.12f;
        [Tooltip("Inclinaison en pupitre, en degrés (0 = debout face à l'utilisateur).")]
        [SerializeField, Range(0f, 80f)] float m_Tilt = 25f;
        [Tooltip("Échelle du panneau (1 = taille du prefab).")]
        [SerializeField, Range(0.2f, 3f)] float m_Scale = 1f;
        [Tooltip("Largeur du panneau en part de la longueur du bord de table où il se pose (bornée ci-dessous).")]
        [SerializeField, Range(0.3f, 1f)] float m_EdgeFraction = 0.75f;
        [Tooltip("Largeur du panneau, en mètres : minimum et maximum.")]
        [SerializeField] Vector2 m_WidthRange = new(0.45f, 0.9f);

        [Header("Réseau")]
        [Tooltip("Délai d'attente du serveur de données, en secondes, avant de passer sur ce qui est déjà sur le casque.")]
        [SerializeField, Min(1)] int m_TimeoutSeconds = 6;

        XpContext m_Context;
        MRLibraryPanel m_Panel;
        GameObject m_Root;
        XpDataManifest m_Manifest;
        Dictionary<string, string> m_Stamps;
        Dictionary<string, Dictionary<string, string>> m_Layouts;
        readonly Dictionary<string, long> m_ToDownload = new();
        readonly Dictionary<string, Texture2D> m_Thumbnails = new();
        // Un catalogue par XP : id → (publication chargée, son locator).
        readonly Dictionary<string, (int Version, IResourceLocator Locator)> m_Catalogs = new();
        bool m_Online;
        bool m_Busy;
        string m_BusyId;
        Rect? m_PlacedOn;
        bool m_Placed;

        static string CacheDir => Path.Combine(Application.persistentDataPath, "XpData", XpData.Platform);

        // Fichiers sur casque / PC, mémoire dans le navigateur (multi-support étape 5).
        IXpDataCache m_Cache;
        IXpDataCache Cache => m_Cache ??= XpDataCaches.ForPlatform(CacheDir);

        public void Begin(XpContext ctx)
        {
            m_Context = ctx;
            var config = ctx.Definition != null ? ctx.Definition.GetModule<BuildConfig>() : null;
            if (m_PanelPrefab == null)
            {
                Debug.LogError("XpLibraryContent: no panel prefab (PF_MRLibraryPanel expected).", this);
                return;
            }
            m_Root = Instantiate(m_PanelPrefab, ctx.Board);
            m_Root.name = "XP Library";
            m_Panel = m_Root.GetComponentInChildren<MRLibraryPanel>(true);
            if (m_Panel == null)
            {
                Debug.LogError("XpLibraryContent: the panel prefab has no MRLibraryPanel.", this);
                return;
            }
            var def = ctx.Definition;
            m_Panel.SetTitle(def != null && !string.IsNullOrEmpty(def.DisplayName) ? def.DisplayName : "Expériences",
                def != null ? def.Description ?? "" : "");
            m_Panel.Selected += _ => ShowSelected();
            m_Panel.RefreshClicked += Refresh;
            XpHub.Back();   // revenue d'une XP : sa scène est libérée
            m_Stamps = XpData.LoadStamps();
            m_Layouts = XpData.LoadLayouts();

            if (config == null || string.IsNullOrWhiteSpace(config.DataUrl))
            {
                m_Panel.SetStatus("Pas d'adresse de données (module Studio).");
                return;
            }
            XpData.BaseUrl = config.DataUrl.Trim().TrimEnd('/');
            XpDataEmbedded.Install();
            StartCoroutine(PlaceOnTable());
            Refresh();
        }

        public void End()
        {
            StopAllCoroutines();
            if (m_Root != null) Destroy(m_Root);
        }

        // ── Placement ─────────────────────────────────────────────────────────

        /// <summary>Sur le bord de la table côté utilisateur ; reposé tant que le scan affine la table, jamais après une prise en main.</summary>
        IEnumerator PlaceOnTable()
        {
            var grab = m_Panel.GetComponentInParent<MRGrabbablePanel>(true);
            var grabbed = false;
            if (grab != null) grab.Grabbed += () => grabbed = true;
            var target = grab != null ? grab.transform : m_Panel.transform;
            target.localScale *= m_Scale; // multiplie l'échelle du prefab (0,04 : 1 px UI = 0,4 mm)
            while (!grabbed)
            {
                var top = m_Context.TableTop;
                var head = MRButtonPanel.ResolveCamera();
                // Taille et place ne se reprennent qu'au changement de table (le scan affine) : le contenu (état,
                // téléchargement, sélection) ne redimensionne ni ne déplace jamais le panneau.
                if (head != null && head.transform.localPosition.sqrMagnitude > 0.0001f && (!m_Placed || !Same(top, m_PlacedOn)))
                {
                    Place(target, top, head.transform.position);
                    Evaveo.MRKit.Core.MRKitLog.Info($"library: panel placed {(top.HasValue ? $"on the table {top.Value}" : "around the board (no table under it)")} at {target.position:F2}");
                    m_PlacedOn = top;
                    m_Placed = true;
                }
                yield return new WaitForSeconds(0.5f);
            }
        }

        static bool Same(Rect? a, Rect? b) =>
            a.HasValue == b.HasValue && (!a.HasValue || (Vector2.Distance(a.Value.center, b.Value.center) < 0.02f && Vector2.Distance(a.Value.size, b.Value.size) < 0.02f));

        void Place(Transform target, Rect? top, Vector3 headWorld)
        {
            var board = m_Context.Board;
            // Sans table mesurée : un rectangle de 60 cm autour du plateau.
            var rect = top ?? new Rect(-0.3f, -0.3f, 0.6f, 0.6f);
            var head = board.InverseTransformPoint(headWorld);
            // Bord du côté de l'utilisateur : l'axe sur lequel la tête dépasse le plus du dessus de table.
            var dx = head.x < rect.center.x ? rect.xMin - head.x : head.x - rect.xMax;
            var dz = head.z < rect.center.y ? rect.yMin - head.z : head.z - rect.yMax;
            Vector3 outward, edge;
            if (dz >= dx)
            {
                var front = head.z < rect.center.y;
                outward = front ? Vector3.back : Vector3.forward;
                edge = new Vector3(Mathf.Clamp(head.x, rect.xMin + 0.3f, rect.xMax - 0.3f), 0f, front ? rect.yMin : rect.yMax);
                if (rect.width < 0.6f) edge.x = rect.center.x;
            }
            else
            {
                var left = head.x < rect.center.x;
                outward = left ? Vector3.left : Vector3.right;
                edge = new Vector3(left ? rect.xMin : rect.xMax, 0f, Mathf.Clamp(head.z, rect.yMin + 0.3f, rect.yMax - 0.3f));
                if (rect.height < 0.6f) edge.z = rect.center.y;
            }
            // Largeur : une part du bord de table, bornée ; la hauteur en découle (MRLibraryPanel), fixée jusqu'à la prochaine table.
            var edgeLength = Mathf.Abs(outward.z) > 0.5f ? rect.width : rect.height;
            var widthMetres = Mathf.Clamp(edgeLength * m_EdgeFraction, m_WidthRange.x, m_WidthRange.y);
            if (m_Panel.MetresPerPixel > 0f) m_Panel.Width = widthMetres / m_Panel.MetresPerPixel;
            // Bas du panneau juste au-dessus du dessus de table : le centre est à la demi-hauteur inclinée.
            var halfHeight = m_Panel.HeightPixels * m_Panel.MetresPerPixel * 0.5f;
            var lift = halfHeight * Mathf.Cos(m_Tilt * Mathf.Deg2Rad) + m_Clearance;
            var local = edge - outward * (m_Inset - halfHeight * Mathf.Sin(m_Tilt * Mathf.Deg2Rad)) + Vector3.up * lift;
            target.position = board.TransformPoint(local);
            var worldOutward = board.TransformDirection(outward);
            target.rotation = Quaternion.LookRotation(-worldOutward, board.up) * Quaternion.Euler(m_Tilt, 0f, 0f);
        }

        // ── Liste ─────────────────────────────────────────────────────────────

        void Refresh()
        {
            if (!m_Busy) StartCoroutine(LoadManifest());
        }

        IEnumerator LoadManifest()
        {
            m_Busy = true;
            m_Panel.SetStatus("Recherche des expériences…");
            byte[] bytes = null;
            yield return Fetch(Url(XpData.ManifestFile), m_TimeoutSeconds, b => bytes = b);
            m_Online = bytes != null;
            string json = null;
            if (m_Online)
            {
                json = System.Text.Encoding.UTF8.GetString(bytes);
                Cache.Write(XpData.ManifestFile, bytes);
            }
            else if (Cache.Read(XpData.ManifestFile) is { } saved)
                json = System.Text.Encoding.UTF8.GetString(saved);

            m_Manifest = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<XpDataManifest>(json);
            // Ancien format (un catalogue commun) : entrées sans catalogue propre, ignorées.
            m_Manifest?.xps.RemoveAll(x => x == null || string.IsNullOrEmpty(x.catalog));
            m_Manifest = XpDataEmbedded.Merge(m_Manifest, XpDataEmbedded.Entries, Compatible);

            // Catalogue de chaque XP tout de suite (si possible) : il donne ce qui reste à télécharger.
            m_ToDownload.Clear();
            foreach (var entry in m_Manifest?.xps.Where(Compatible).ToList() ?? new List<XpDataEntry>())
            {
                yield return Measure(entry);
                // Hors ligne, publication plus récente connue mais pas téléchargée : la version embarquée reste jouable.
                if (m_Online || (m_ToDownload.TryGetValue(entry.id, out var left) && left == 0)) continue;
                if (XpDataEmbedded.Find(entry.id) is not { } mine || XpDataEmbedded.Contains(entry)) continue;
                m_Manifest.xps[m_Manifest.xps.IndexOf(entry)] = mine;
                m_ToDownload.Remove(entry.id);
                yield return Measure(mine);
            }
            foreach (var entry in m_Manifest?.xps ?? new List<XpDataEntry>())
                if (!string.IsNullOrEmpty(entry.thumbnail) && !m_Thumbnails.ContainsKey(entry.id))
                    yield return LoadThumbnail(entry);

            m_Busy = false;
            if (m_Manifest == null || m_Manifest.xps.Count == 0)
            {
                m_Panel.SetItems(null);
                m_Panel.SetDetail(null);
                m_Panel.SetStatus(m_Online ? "Aucune expérience publiée." : $"Serveur injoignable : connecter {Device} au réseau, puis Actualiser.");
                yield break;
            }
            m_Panel.SetItems(m_Manifest.xps.Select(e => new MRLibraryPanel.Item { Id = e.id, Title = Label(e), Subtitle = State(e).Short }));
            m_Panel.SetStatus((m_Online ? $"Publiées le {m_Manifest.published}" : "Hors ligne") + $" · Hub v{Application.version}");
            ShowSelected();
        }

        /// <summary>Charge le catalogue de <paramref name="entry"/> et note ce qui reste à télécharger.</summary>
        IEnumerator Measure(XpDataEntry entry)
        {
            yield return EnsureCatalog(entry, false);
            if (!m_Catalogs.ContainsKey(entry.id)) yield break;
            var size = Addressables.GetDownloadSizeAsync(entry.scene);
            yield return size;
            if (size.Status == AsyncOperationStatus.Succeeded) m_ToDownload[entry.id] = size.Result;
            size.Release();
        }

        // ── Détail ────────────────────────────────────────────────────────────

        (string Short, string Badge, MRLibraryPanel.BadgeKind Kind) State(XpDataEntry e)
        {
            if (!Compatible(e)) return ("Hub à mettre à jour", "Nécessite une mise à jour du Hub", MRLibraryPanel.BadgeKind.Warning);
            if (m_BusyId == e.id) return ("Téléchargement…", "Téléchargement en cours", MRLibraryPanel.BadgeKind.Muted);
            if (!m_ToDownload.TryGetValue(e.id, out var left)) return ("État inconnu", "Catalogue indisponible", MRLibraryPanel.BadgeKind.Muted);
            if (left == 0 && XpDataEmbedded.Contains(e)) return ("Incluse dans le Hub", "Prête : incluse dans le Hub", MRLibraryPanel.BadgeKind.Ok);
            return left == 0
                ? ($"Sur {Device}", $"Prête : sur {Device}", MRLibraryPanel.BadgeKind.Ok)
                : ($"À télécharger ({Mb(left)})", $"À télécharger : {Mb(left)}", MRLibraryPanel.BadgeKind.Muted);
        }

        void ShowSelected()
        {
            var e = m_Manifest?.xps.FirstOrDefault(x => x.id == m_Panel.SelectedId);
            if (e == null)
            {
                m_Panel.SetDetail(null);
                return;
            }
            var state = State(e);
            var detail = new MRLibraryPanel.Detail
            {
                Title = Label(e),
                Badge = state.Badge,
                BadgeKind = state.Kind,
                Text = string.IsNullOrWhiteSpace(e.description) ? "Pas de description sur la fiche de cette expérience." : e.description,
                Picture = m_Thumbnails.TryGetValue(e.id, out var picture) ? picture : null,
            };
            detail.Facts.Add(("Version", string.IsNullOrEmpty(e.appVersion) ? $"d{e.version}" : $"{e.appVersion} · d{e.version}"));
            detail.Facts.Add(("Taille", e.size > 0 ? Mb(e.size) : "—"));
            detail.Facts.Add(("Publiée le", string.IsNullOrEmpty(e.published) ? m_Manifest.published : e.published));
            var needs = Needs(e);
            if (needs.Count > 0) detail.Facts.Add(("Demande", string.Join(", ", needs)));

            var ready = m_ToDownload.TryGetValue(e.id, out var left) && left == 0;
            var compatible = Compatible(e);
            var busy = m_BusyId != null;
            // Boutons toujours actifs (une touche 3D désactivée n'affiche plus son texte) : le clic dit pourquoi il
            // ne peut pas agir.
            bool CanAct(bool needsNetwork)
            {
                if (busy) { m_Panel.SetStatus("Patientez : un téléchargement est en cours."); return false; }
                if (!compatible) { m_Panel.SetStatus("Installez le Hub à jour pour cette expérience."); return false; }
                if (needsNetwork && !m_Online) { m_Panel.SetStatus($"Hors ligne : connectez {Device} au réseau, puis Actualiser."); return false; }
                return true;
            }
            if (busy && m_BusyId == e.id)
                detail.Actions.Add(new MRLibraryPanel.Command { Label = "Téléchargement en cours…", Primary = true, OnClick = () => CanAct(false) });
            else
            {
                detail.Actions.Add(new MRLibraryPanel.Command
                {
                    Label = ready ? "Ouvrir" : "Télécharger et ouvrir",
                    Primary = true,
                    OnClick = () => { if (CanAct(!ready)) StartCoroutine(Open(e, true)); },
                });
                if (!ready)
                    detail.Actions.Add(new MRLibraryPanel.Command
                    {
                        Label = "Télécharger",
                        OnClick = () => { if (CanAct(true)) StartCoroutine(Open(e, false)); },
                    });
                else if (!XpDataEmbedded.Contains(e))   // embarquée : dans l'APK, rien à supprimer
                    detail.Actions.Add(new MRLibraryPanel.Command
                    {
                        Label = $"Supprimer de {Device}",
                        OnClick = () => { if (CanAct(false)) StartCoroutine(Delete(e)); },
                    });
            }
            m_Panel.SetDetail(detail);
            if (!compatible)
            {
                // Diagnostic visible sans câble : ce qui manque au code de l'APK, ou les empreintes (publication ancienne).
                if (e.layout is { Count: > 0 } && m_Layouts is { Count: > 0 })
                {
                    var missing = XpData.Missing(e, m_Layouts);
                    detail.Facts.Add(("Manque au Hub", string.Join(", ", missing.Take(6)) + (missing.Count > 6 ? $" (+{missing.Count - 6})" : "")));
                }
                else
                {
                    var apkStamp = m_Stamps != null && m_Stamps.TryGetValue(e.id, out var s) ? s : "absente";
                    detail.Facts.Add(("Code du Hub", apkStamp));
                    detail.Facts.Add(("Code publié", e.stamp ?? "—"));
                }
                m_Panel.SetDetail(detail);
                m_Panel.SetStatus($"Hub v{Application.version} : cette expérience attend un Hub plus récent.");
            }
        }

        static List<string> Needs(XpDataEntry e)
        {
            var needs = new List<string>();
            if (e.modules == null) return needs;
            if (e.modules.Any(m => m.StartsWith("Placement.Table"))) needs.Add("une table");
            if (e.modules.Contains("Net")) needs.Add("le réseau local");
            if (e.modules.Any(m => m.StartsWith("Hands"))) needs.Add("les mains");
            if (e.modules.Contains("Video360")) needs.Add("vidéo 360");
            return needs;
        }

        // ── Actions ───────────────────────────────────────────────────────────

        IEnumerator Open(XpDataEntry e, bool open)
        {
            if (m_BusyId != null) yield break;
            m_BusyId = e.id;
            ShowSelected();
            yield return EnsureCatalog(e, true);
            if (!m_Catalogs.ContainsKey(e.id))
            {
                Fail("Catalogue indisponible : vérifier le réseau, puis Actualiser.");
                yield break;
            }
            // Garde-fou : la scène doit être dans le catalogue de l'XP, avec des dépendances toutes résolues.
            var locations = Addressables.LoadResourceLocationsAsync(e.scene);
            yield return locations;
            var found = locations.Status == AsyncOperationStatus.Succeeded && locations.Result != null && locations.Result.Count > 0;
            var missing = new List<string>();
            if (found)
                foreach (var location in locations.Result)
                    if (location.HasDependencies)
                        foreach (var dependency in location.Dependencies)
                            if (dependency == null || string.IsNullOrEmpty(dependency.InternalId)
                                || dependency.InternalId.StartsWith(Addressables.RuntimePath) || dependency.InternalId.Contains("!/assets/aa/"))
                                missing.Add(dependency?.PrimaryKey ?? "?");
            locations.Release();
            if (!found || missing.Count > 0)
            {
                Debug.LogWarning($"XpLibraryContent: {e.id} : scène {(found ? "trouvée" : "absente")}, dépendances manquantes : {string.Join(", ", missing)}");
                Fail($"{Label(e)} : données incomplètes. Republiez-la depuis le Gestionnaire d'XP.");
                yield break;
            }

            var download = Addressables.DownloadDependenciesAsync(e.scene);
            while (!download.IsDone)
            {
                var status = download.GetDownloadStatus();
                if (status.TotalBytes > 0)
                {
                    m_Panel.SetProgress(status.Percent);
                    m_Panel.SetStatus($"Téléchargement de {Label(e)} : {status.Percent * 100:0} %");
                }
                yield return null;
            }
            var ok = download.Status == AsyncOperationStatus.Succeeded;
            var error = download.OperationException?.Message;
            download.Release();
            m_Panel.SetProgress(-1f);
            if (!ok)
            {
                Debug.LogWarning($"XpLibraryContent: téléchargement de {e.id} raté : {error}");
                Fail($"{Label(e)} : téléchargement interrompu. Vérifiez le réseau et réessayez.");
                yield break;
            }
            m_ToDownload[e.id] = 0;
            m_BusyId = null;
            if (!open)
            {
                m_Panel.SetStatus($"{Label(e)} est sur {Device}.");
                RefreshList();
                yield break;
            }
            m_Panel.SetStatus($"Ouverture de {Label(e)}…");
            XpHub.Launching(SceneManager.GetActiveScene().path);   // l'XP montrera « Retour au Hub »
            var scene = Addressables.LoadSceneAsync(e.scene, LoadSceneMode.Single);
            XpHub.Opened(scene);
            yield return scene;
            // Réussi : la scène de l'XP a remplacé celle-ci, ce composant n'existe plus.
            if (scene.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogWarning($"XpLibraryContent: ouverture de {e.id} ratée : {scene.OperationException}");
                XpHub.Back();
                Fail($"{Label(e)} n'a pas pu s'ouvrir. Republiez-la depuis le Gestionnaire d'XP.");
            }
        }

        IEnumerator Delete(XpDataEntry e)
        {
            m_BusyId = e.id;
            var clear = Addressables.ClearDependencyCacheAsync(e.scene, false);
            yield return clear;
            clear.Release();
            m_BusyId = null;
            m_ToDownload[e.id] = e.size;
            m_Panel.SetStatus($"{Label(e)} supprimée de {Device}.");
            RefreshList();
            if (m_Online) Refresh();
        }

        void RefreshList()
        {
            if (m_Manifest == null) return;
            m_Panel.SetItems(m_Manifest.xps.Select(x => new MRLibraryPanel.Item { Id = x.id, Title = Label(x), Subtitle = State(x).Short }));
            ShowSelected();
        }

        void Fail(string status)
        {
            Debug.LogWarning($"XpLibraryContent: {status}");
            m_BusyId = null;
            m_Panel.SetProgress(-1f);
            m_Panel.SetStatus(status);
            RefreshList();
        }

        // ── Catalogue et fichiers ─────────────────────────────────────────────

        /// <summary>Charge le catalogue propre à <paramref name="e"/> (relu seulement si une nouvelle publication est sortie).</summary>
        IEnumerator EnsureCatalog(XpDataEntry e, bool reportErrors)
        {
            if (m_Catalogs.TryGetValue(e.id, out var loaded) && loaded.Version == e.version) yield break;
            string local;
            if (Cache.LocalFiles)
            {
                local = Cache.PathOf(e.catalog);
                byte[] bytes = null;
                if (XpDataEmbedded.Contains(e)) bytes = XpDataEmbedded.Catalog(e.id);
                else if (m_Online) yield return Fetch(Url(e.catalog), m_TimeoutSeconds * 5, b => bytes = b);
                if (bytes != null) Cache.Write(e.catalog, bytes);
                if (!File.Exists(local)) yield break;
            }
            else
            {
                // Navigateur : pas de copie disque, Addressables lit le catalogue à son adresse (en ligne seulement).
                if (!m_Online) yield break;
                local = Url(e.catalog);
            }
            // Publication précédente de cette XP : son catalogue est retiré, sinon ses anciennes adresses restent prioritaires.
            if (loaded.Locator != null)
            {
                Addressables.RemoveResourceLocator(loaded.Locator);
                m_Catalogs.Remove(e.id);
            }
            // Pas d'autoRelease : le handle doit rester valide le temps d'en lire le statut.
            var load = Addressables.LoadContentCatalogAsync(local, false);
            yield return load;
            if (load.Status == AsyncOperationStatus.Succeeded)
                m_Catalogs[e.id] = (e.version, load.Result);
            else if (reportErrors)
                Debug.LogWarning($"XpLibraryContent: catalogue de {e.id} illisible : {load.OperationException?.Message}");
            load.Release();
        }

        IEnumerator LoadThumbnail(XpDataEntry e)
        {
            byte[] bytes = null;
            if (XpDataEmbedded.Contains(e)) bytes = XpDataEmbedded.Thumbnail(e.id);
            else if (m_Online) yield return Fetch(Url(e.thumbnail), m_TimeoutSeconds, b => bytes = b);
            if (bytes != null) Cache.Write(e.thumbnail, bytes);
            else bytes = Cache.Read(e.thumbnail);
            if (bytes == null) yield break;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (texture.LoadImage(bytes)) m_Thumbnails[e.id] = texture;
            else Destroy(texture);
        }

        bool Compatible(XpDataEntry e) => XpData.IsCompatible(e, m_Stamps, m_Layouts);

        static string Label(XpDataEntry e) => string.IsNullOrEmpty(e.name) ? e.id : e.name;

        static string Mb(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024f * 1024f):0.#} Mo" : $"{Math.Max(1, bytes / 1024)} Ko";

        /// <summary>L'appareil, pour les textes : casque, PC ou navigateur (multi-support).</summary>
        static string Device => Application.platform switch
        {
            RuntimePlatform.Android => Evaveo.MRKit.Phone.PhoneMode.Active ? "ce téléphone" : "le casque",
            RuntimePlatform.WebGLPlayer => "ce navigateur",
            _ => Evaveo.MRKit.Desktop.DesktopMode.Active ? "ce PC" : "le casque",
        };

        static string Url(string file) => $"{XpData.BaseUrl}/{XpData.Platform}/{file}";

        static IEnumerator Fetch(string url, int timeout, Action<byte[]> done)
        {
            using var request = UnityWebRequest.Get(url);
            request.timeout = timeout;
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success) done(request.downloadHandler.data);
            else Debug.Log($"XpLibraryContent: {url} : {request.error}");
        }

        void OnDestroy()
        {
            foreach (var texture in m_Thumbnails.Values)
                if (texture != null) Destroy(texture);
        }
    }
}
