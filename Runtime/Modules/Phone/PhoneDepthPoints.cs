using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Points 3D (monde) lus dans l'image de profondeur ARCore (brute si demandée), autour d'une hauteur de table :
    /// accumulés sur plusieurs frames (tampon tournant) pour <see cref="TableEdgeFit"/>. Téléphone en paysage seul.
    /// </summary>
    sealed class PhoneDepthPoints
    {
        readonly List<Vector3> m_Points = new();
        int m_Next;

        public IReadOnlyList<Vector3> Points => m_Points;
        public int Capacity = 4000;

        public void Clear()
        {
            m_Points.Clear();
            m_Next = 0;
        }

        /// <summary>
        /// Ajoute les points de la frame courante situés à ±<paramref name="band"/> de <paramref name="height"/> et à
        /// moins de <paramref name="radius"/> (horizontalement) de <paramref name="around"/>. Faux si pas d'image.
        /// </summary>
        public bool Sample(AROcclusionManager occlusion, ARCameraManager cameraManager, Transform camera,
            float height, float band, Vector3 around, float radius, int stride)
        {
            if (occlusion == null || cameraManager == null || camera == null)
                return false;
            if (!cameraManager.TryGetIntrinsics(out var intr))
                return false;
            if (!occlusion.TryAcquireEnvironmentDepthCpuImage(out var image))
                return false;
            using (image)
            {
                if (image.planeCount < 1)
                    return false;
                var w = image.width;
                var h = image.height;
                var plane = image.GetPlane(0);
                var data = plane.data;
                var float32 = image.format == XRCpuImage.Format.DepthFloat32;
                if (!float32 && image.format != XRCpuImage.Format.DepthUint16)
                    return false;
                // Intrinsèques de l'image couleur ramenées à la résolution de l'image de profondeur.
                var sx = (float)w / intr.resolution.x;
                var sy = (float)h / intr.resolution.y;
                var fx = intr.focalLength.x * sx;
                var fy = intr.focalLength.y * sy;
                var cx = intr.principalPoint.x * sx;
                var cy = intr.principalPoint.y * sy;
                var flip = Screen.orientation == ScreenOrientation.LandscapeRight;
                var m = camera.localToWorldMatrix;
                stride = Mathf.Max(1, stride);
                for (var v = 0; v < h; v += stride)
                for (var u = 0; u < w; u += stride)
                {
                    var d = Depth(data, plane.rowStride, plane.pixelStride, u, v, float32);
                    if (d <= 0.05f || d > 4f)
                        continue;
                    // Image capteur : x vers la droite, y vers le bas (paysage gauche) ; retournée en paysage droit.
                    var iu = flip ? w - 1 - u : u;
                    var iv = flip ? h - 1 - v : v;
                    var local = new Vector3((iu - cx) * d / fx, -(iv - cy) * d / fy, d);
                    var p = m.MultiplyPoint3x4(local);
                    if (Mathf.Abs(p.y - height) > band)
                        continue;
                    if (new Vector2(p.x - around.x, p.z - around.z).sqrMagnitude > radius * radius)
                        continue;
                    Add(p);
                }
            }
            return true;
        }

        static float Depth(NativeArray<byte> data, int rowStride, int pixelStride, int u, int v, bool float32)
        {
            var i = v * rowStride + u * pixelStride;
            if (float32)
                return data.ReinterpretLoad<float>(i);
            return (data[i] | (data[i + 1] << 8)) * 0.001f;
        }

        void Add(Vector3 p)
        {
            if (m_Points.Count < Capacity)
            {
                m_Points.Add(p);
                return;
            }
            m_Points[m_Next] = p;
            m_Next = (m_Next + 1) % Capacity;
        }
    }
}
