using System;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Zoom et déplacement d'une maquette dans la fenêtre fixe de la table (Kit, 2026-11-24). Logique pure, testée.
    /// <para>
    /// Repère : celui de la fenêtre (centre du dessus de table, x à droite, z vers le fond, en mètres de table).
    /// <see cref="FocusX"/> / <see cref="FocusZ"/> = le point de la maquette AU REPOS (zoom 1) montré au centre de la
    /// fenêtre. Un point de la maquette au repos q (repère fenêtre) se retrouve en (q − focus) × zoom ; la hauteur est
    /// mise à l'échelle depuis le dessus de table (y = 0).
    /// </para>
    /// <para>
    /// Le point visé est tenu pour que la fenêtre ne sorte jamais de la maquette (pas de vide sur la table) ; au zoom
    /// minimal, si la maquette n'est pas plus grande que la fenêtre, il revient au centre.
    /// </para>
    /// </summary>
    public sealed class BoardZoom
    {
        public double MinZoom { get; }
        public double MaxZoom { get; }
        /// <summary>Facteur appliqué par un cran de zoom (ex. 1,5).</summary>
        public double ZoomStep { get; }
        /// <summary>Un cran de déplacement = cette fraction de la demi-fenêtre visible.</summary>
        public double PanFraction { get; }

        public double Zoom { get; private set; }
        public double FocusX { get; private set; }
        public double FocusZ { get; private set; }

        // demi-fenêtre et emprise de la maquette au repos (repère fenêtre, m)
        readonly double m_HalfX, m_HalfZ;
        double m_MinX, m_MaxX, m_MinZ, m_MaxZ;

        public BoardZoom(double halfX, double halfZ, double minZoom = 1.0, double maxZoom = 6.0,
                         double zoomStep = 1.5, double panFraction = 0.5)
        {
            if (halfX <= 0 || halfZ <= 0) throw new ArgumentException("Fenêtre vide.");
            if (minZoom <= 0 || maxZoom < minZoom) throw new ArgumentException("Bornes de zoom invalides.");
            if (zoomStep <= 1) throw new ArgumentException("Le cran de zoom doit être > 1.");
            m_HalfX = halfX; m_HalfZ = halfZ;
            MinZoom = minZoom; MaxZoom = maxZoom; ZoomStep = zoomStep; PanFraction = panFraction;
            m_MinX = -halfX; m_MaxX = halfX; m_MinZ = -halfZ; m_MaxZ = halfZ;
            Zoom = minZoom;
        }

        /// <summary>Emprise de la maquette au repos, dans le repère de la fenêtre (m).</summary>
        public void SetContentBounds(double minX, double maxX, double minZ, double maxZ)
        {
            m_MinX = Math.Min(minX, maxX); m_MaxX = Math.Max(minX, maxX);
            m_MinZ = Math.Min(minZ, maxZ); m_MaxZ = Math.Max(minZ, maxZ);
            Clamp();
        }

        public bool IsZoomed => Zoom > MinZoom + 1e-6;

        public void ZoomIn() => SetZoom(Zoom * ZoomStep);
        public void ZoomOut() => SetZoom(Zoom / ZoomStep);

        public void SetZoom(double zoom)
        {
            Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, zoom));
            Clamp();
        }

        /// <summary>Déplace la vue d'un cran (dx, dz ∈ {−1, 0, 1} en général) : la fenêtre glisse sur la maquette.</summary>
        public void Pan(double dx, double dz)
        {
            FocusX += dx * PanFraction * m_HalfX / Zoom;
            FocusZ += dz * PanFraction * m_HalfZ / Zoom;
            Clamp();
        }

        /// <summary>
        /// Déplacement continu (pincer-glisser) : la maquette suit la main de (dx, dz) mètres de fenêtre, le point visé
        /// recule d'autant divisé par le zoom.
        /// </summary>
        public void PanBy(double dx, double dz)
        {
            FocusX -= dx / Zoom;
            FocusZ -= dz / Zoom;
            Clamp();
        }

        /// <summary>
        /// Zoom autour d'un point de la fenêtre (wx, wz, m) : le point de la maquette qui s'y trouve y reste (zoom à deux
        /// mains, autour du milieu des mains), aux bornes près.
        /// </summary>
        public void ZoomAt(double zoom, double wx, double wz)
        {
            double qx = FocusX + wx / Zoom, qz = FocusZ + wz / Zoom;
            Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, zoom));
            FocusX = qx - wx / Zoom;
            FocusZ = qz - wz / Zoom;
            Clamp();
        }

        /// <summary>Vise un point de la maquette au repos (repère fenêtre, m).</summary>
        public void SetFocus(double x, double z)
        {
            FocusX = x; FocusZ = z;
            Clamp();
        }

        public void Reset()
        {
            Zoom = MinZoom;
            FocusX = 0; FocusZ = 0;
            Clamp();
        }

        /// <summary>Position dans la fenêtre d'un point de la maquette au repos (x, z), pour le zoom et le point visé courants.</summary>
        public (double x, double z) ToWindow(double x, double z) => ((x - FocusX) * Zoom, (z - FocusZ) * Zoom);

        void Clamp()
        {
            FocusX = ClampAxis(FocusX, m_MinX, m_MaxX, m_HalfX / Zoom);
            FocusZ = ClampAxis(FocusZ, m_MinZ, m_MaxZ, m_HalfZ / Zoom);
        }

        static double ClampAxis(double f, double min, double max, double halfVisible)
        {
            double lo = min + halfVisible, hi = max - halfVisible;
            return lo > hi ? 0.5 * (min + max) : Math.Max(lo, Math.Min(hi, f));
        }
    }
}
