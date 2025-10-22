using System;
using UnityEngine;

namespace PRT
{
    // Real SH up to 2nd order (9 coeffs). Coordinate system: Unity (left-handed in view, but we operate in world space unit vectors).
    public static class SH
    {
        // Evaluate the 9 real SH basis at a direction (unit vector).
        // Indexing matches common order: [0] L00; [1..3] L1-1,L10,L11; [4..8] L2-2,L2-1,L20,L21,L22
        public static void EvalBasis9(Vector3 dir, float[] out9)
        {
            // Ensure normalized
            var d = dir.normalized;
            float x = d.x, y = d.y, z = d.z;

            // Constants per "Stupid Spherical Harmonics (SH) Tricks" (P. Green)
            const float c0 = 0.28209479177387814f;    // 1/2 * sqrt(1/pi)
            const float c1 = 0.4886025119029199f;     // 1/2 * sqrt(3/pi)
            const float c2_0 = 1.0925484305920792f;   // 1/2 * sqrt(15/pi)
            const float c2_1 = 0.31539156525252005f;  // 1/4 * sqrt(5/pi)
            const float c2_2 = 0.5462742152960396f;   // 1/4 * sqrt(15/pi)

            // l = 0
            out9[0] = c0;
            // l = 1
            out9[1] = -c1 * y;          // Y1-1
            out9[2] =  c1 * z;          // Y10
            out9[3] = -c1 * x;          // Y11
            // l = 2
            out9[4] =  c2_0 * x * y;                    // Y2-2
            out9[5] = -c2_0 * y * z;                    // Y2-1
            out9[6] =  c2_1 * (3f * z * z - 1f);        // Y20
            out9[7] = -c2_0 * x * z;                    // Y21
            out9[8] =  c2_2 * (x * x - y * y);          // Y22
        }

        public static Vector3 ToVector(double phi, double theta) {
            float r = (float)Math.Sin(theta);
            return new Vector3(r * (float)Math.Cos(phi), r * (float)Math.Sin(phi), (float)Math.Cos(theta));
        }

        // Cosine-weighted hemisphere sampling (around +Z). Returns direction and pdf.
        // To orient around an arbitrary normal, build an ONB.
        public static Vector3 CosineSampleHemisphere(float u1, float u2)
        {
            float r = Mathf.Sqrt(u1);
            float theta = 2f * Mathf.PI * u2;
            float x = r * Mathf.Cos(theta);
            float y = r * Mathf.Sin(theta);
            float z = Mathf.Sqrt(Mathf.Max(0f, 1f - u1));
            return new Vector3(x, y, z);
        }

        // Build an orthonormal basis from a normal
        public static void BuildONB(Vector3 n, out Vector3 t, out Vector3 b)
        {
            // Frisvad's method, robust and branchless-ish
            if (n.z < -0.9999999f)
            {
                t = new Vector3(0f, -1f, 0f);
                b = new Vector3(-1f, 0f, 0f);
                return;
            }
            float a = 1f / (1f + n.z);
            float bx = -n.x * n.y * a;
            float by = 1f - n.y * n.y * a;
            float bz = -n.y;
            t = new Vector3(1f - n.x * n.x * a, bx, -n.x);
            b = new Vector3(bx, by, bz);
            t.Normalize();
            b.Normalize();
        }

        // Transform local sampled (around +Z) to world with ONB
        public static Vector3 ToWorld(Vector3 local, Vector3 n)
        {
            BuildONB(n, out var t, out var b);
            return local.x * t + local.y * b + local.z * n;
        }

        // Exact solid angle of a cubemap texel (Rory Driscoll's method)
        // x, y: integer texel center coordinates in [0..size-1] on the face
        public static double TexelSolidAngle(int x, int y, int size)
        {
            // Map texel center to [-1,1]
            double u = (2.0 * (x + 0.5) / size) - 1.0;
            double v = (2.0 * (y + 0.5) / size) - 1.0;
            return SolidAngleCorner(u - 1.0/size, v - 1.0/size)
                 - SolidAngleCorner(u - 1.0/size, v + 1.0/size)
                 - SolidAngleCorner(u + 1.0/size, v - 1.0/size)
                 + SolidAngleCorner(u + 1.0/size, v + 1.0/size);
        }

        private static double SolidAngleCorner(double x, double y)
        {
            double denom = Math.Sqrt(x * x + y * y + 1.0);
            return Math.Atan2(x * y, denom);
        }

        // Cubemap face + uv in [-1,1] to world dir
        public static Vector3 FaceUVToDir(CubemapFace face, float u, float v)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, v, -u).normalized;
                case CubemapFace.NegativeX: return new Vector3(-1f, v, u).normalized;
                case CubemapFace.PositiveY: return new Vector3(u, 1f, -v).normalized;
                case CubemapFace.NegativeY: return new Vector3(u, -1f, v).normalized;
                case CubemapFace.PositiveZ: return new Vector3(u, v, 1f).normalized;
                case CubemapFace.NegativeZ: return new Vector3(-u, v, -1f).normalized;
                default: return Vector3.zero;
            }
        }
    }
}

