using System;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>État d'un ancrage à une époque, tel que l'écrit la carte du kit Plateau 3D (<c>ancrages[].etats</c>).</summary>
    public enum AnchorState { Absent, Chantier, Actif, Transforme, Abandonne, Vestige }

    /// <summary>Les pièces d'un bâtiment, reconnues au suffixe du nom d'objet (<c>Temple_Murs</c>).</summary>
    [Flags]
    public enum Piece { None = 0, Fondations = 1, Murs = 2, Toit = 4, Decor = 8, Extra = 16 }

    /// <summary>Teinte d'usure posée sur les pièces visibles.</summary>
    public enum Wear { None, Dirty, Ruin }

    /// <summary>Ce qu'un état montre : pièces visibles, hauteur des murs (chantier), usure, échafaudages.</summary>
    public readonly struct StateLook
    {
        public readonly Piece Visible;
        /// <summary>Fraction de la hauteur des murs (1 = entière ; chantier : en cours de montée).</summary>
        public readonly float WallHeight;
        public readonly Wear Wear;
        public readonly bool Scaffold;

        public StateLook(Piece visible, float wallHeight, Wear wear, bool scaffold)
        {
            Visible = visible;
            WallHeight = wallHeight;
            Wear = wear;
            Scaffold = scaffold;
        }

        public bool Shows(Piece p) => (Visible & p) != 0;
    }

    /// <summary>
    /// Règles d'état du Kit Plateau3D (doc : <c>docs/kit/plateau3d.md</c>) : un bâtiment = un modèle découpé en pièces,
    /// chaque état se fabrique à partir des mêmes pièces. Logique pure, testée.
    /// </summary>
    public static class AnchorStates
    {
        public static readonly string[] Ids = { "absent", "chantier", "actif", "transforme", "abandonne", "vestige" };

        /// <summary>Lit un état de la carte (accents et casse tolérés : « transformé », « Abandonné »).</summary>
        public static bool TryParse(string s, out AnchorState state)
        {
            state = AnchorState.Absent;
            if (string.IsNullOrWhiteSpace(s)) return false;
            var k = s.Trim().ToLowerInvariant().Replace('é', 'e').Replace('è', 'e');
            var i = Array.IndexOf(Ids, k);
            if (i < 0) return false;
            state = (AnchorState)i;
            return true;
        }

        public static string ToId(AnchorState s) => Ids[(int)s];

        /// <summary>
        /// Murs en chantier : ils sont écrasés en hauteur (fraction <paramref name="wallHeight"/>) depuis leur BASE, pas
        /// depuis le pivot de la pièce. Renvoie le décalage vertical à ajouter à la position de la pièce (dans son repère
        /// local, échelle comprise) : <paramref name="baseY"/> = bas des murs dans le repère de la pièce,
        /// <paramref name="scaleY"/> = son échelle y au repos. Sans ce décalage, des murs qui partent au-dessus du pivot
        /// (théâtre sur son assise, cella sur le podium) s'enfoncent dans les fondations (2026-12-08).
        /// </summary>
        public static float WallBaseOffset(float baseY, float scaleY, float wallHeight) => baseY * scaleY * (1f - wallHeight);

        public static StateLook Look(AnchorState s, float chantierHeight = 0.5f)
        {
            switch (s)
            {
                case AnchorState.Chantier:
                    return new StateLook(Piece.Fondations | Piece.Murs, Clamp01(chantierHeight), Wear.None, true);
                case AnchorState.Actif:
                    return new StateLook(Piece.Fondations | Piece.Murs | Piece.Toit | Piece.Decor, 1, Wear.None, false);
                case AnchorState.Transforme:
                    return new StateLook(Piece.Fondations | Piece.Murs | Piece.Toit | Piece.Extra, 1, Wear.None, false);
                case AnchorState.Abandonne:
                    return new StateLook(Piece.Fondations | Piece.Murs, 1, Wear.Dirty, false);
                case AnchorState.Vestige:
                    return new StateLook(Piece.Fondations, 1, Wear.Ruin, false);
                default:
                    return new StateLook(Piece.None, 1, Wear.None, false);
            }
        }

        /// <summary>Pièce désignée par un nom d'objet (suffixe <c>_Fondations</c>, <c>_Murs</c>…), sinon <see cref="Piece.None"/>.</summary>
        public static Piece PieceOf(string objectName)
        {
            if (string.IsNullOrEmpty(objectName)) return Piece.None;
            // niveau de détail importé du FBX : « Temple_Murs_LOD1 » est une pièce « Murs »
            var lod = objectName.LastIndexOf("_LOD", StringComparison.Ordinal);
            if (lod > 0 && lod + 4 < objectName.Length && IsDigits(objectName, lod + 4)) objectName = objectName.Substring(0, lod);
            foreach (Piece p in new[] { Piece.Fondations, Piece.Murs, Piece.Toit, Piece.Decor, Piece.Extra })
                if (objectName.EndsWith("_" + p, StringComparison.Ordinal)) return p;
            return Piece.None;
        }

        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static bool IsDigits(string s, int from)
        {
            for (var i = from; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }
    }

    /// <summary>Noms dérivés d'un identifiant d'ancrage de la carte (<c>chateau_eau</c>).</summary>
    public static class AnchorNames
    {
        /// <summary><c>chateau_eau</c> → <c>ChateauEau</c>.</summary>
        public static string Pascal(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            var parts = id.Split(new[] { '_', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++)
                parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            return string.Concat(parts);
        }

        /// <summary>Objet de la maquette qui porte l'ancrage (position, facteur) : <c>Anchor_ChateauEau</c>.</summary>
        public static string AnchorObject(string id) => "Anchor_" + Pascal(id);
        /// <summary>Prefab final attendu : <c>PF_ChateauEau_01</c>.</summary>
        public static string Prefab(string id) => "PF_" + Pascal(id) + "_01";
        /// <summary>Prefab de blocking : <c>PF_BLK_ChateauEau</c>.</summary>
        public static string Blocking(string id) => "PF_BLK_" + Pascal(id);
    }
}
