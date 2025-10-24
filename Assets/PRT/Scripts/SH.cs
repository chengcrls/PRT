using System;
using UnityEngine;
using UnityEngine.Assertions.Must;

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
        
        // 旋转2阶球谐函数系数
        // sh: 输入的9个SH系数 [L0, L1(-1), L1(0), L1(1), L2(-2), L2(-1), L2(0), L2(1), L2(2)]
        // rotation: 旋转矩阵
        // 返回: 旋转后的9个SH系数
        private static float[] RotateSH(float[] sh, Matrix4x4 rotation)
        {
            if (sh.Length != 9)
            {
                Debug.LogError("SH系数数组必须包含9个元素");
                return sh;
            }

            float[] rotatedSH = new float[9];

            // L0 (band 0) - DC分量，旋转不变
            rotatedSH[0] = sh[0];

            // L1 (band 1) - 线性band，使用3x3旋转矩阵
            Vector3 L1 = new Vector3(sh[1], sh[2], sh[3]); // (L1-1, L1_0, L1+1)
            Vector3 rotatedL1 = rotation.MultiplyVector(L1);
            rotatedSH[1] = rotatedL1.x;
            rotatedSH[2] = rotatedL1.y;
            rotatedSH[3] = rotatedL1.z;

            // L2 (band 2) - 需要5x5旋转矩阵
            float[] L2 = new float[] { sh[4], sh[5], sh[6], sh[7], sh[8] };
            float[] rotatedL2 = RotateL2Band(L2, rotation);
            for (int i = 0; i < 5; i++)
            {
                rotatedSH[4 + i] = rotatedL2[i];
            }

            return rotatedSH;
        }

        // 旋转L2 band (5个系数)
        private static float[] RotateL2Band(float[] L2, Matrix4x4 mat)
        {
            // 提取旋转矩阵的元素
            float m00 = mat.m00, m01 = mat.m01, m02 = mat.m02;
            float m10 = mat.m10, m11 = mat.m11, m12 = mat.m12;
            float m20 = mat.m20, m21 = mat.m21, m22 = mat.m22;

            // 计算L2旋转矩阵的元素
            // 这是一个5x5矩阵，通过旋转矩阵的元素计算得出
            float[,] R = new float[5, 5];

            // 常数
            float sqrt3 = Mathf.Sqrt(3f);
            float sqrt3_4 = sqrt3 / 4f;
            float sqrt3_2 = sqrt3 / 2f;

            // 第一行 (m=-2)
            R[0, 0] = 0.5f * (m00 * m00 - m01 * m01 - m10 * m10 + m11 * m11);
            R[0, 1] = -m02 * m00 - m12 * m10;
            R[0, 2] = sqrt3_2 * (m00 * m00 + m10 * m10 - m01 * m01 - m11 * m11);
            R[0, 3] = -m02 * m01 - m12 * m11;
            R[0, 4] = 0.5f * (m00 * m01 + m10 * m11);

            // 第二行 (m=-1)
            R[1, 0] = m20 * m00 + m21 * m10;
            R[1, 1] = m22 * m00 + m20 * m02;
            R[1, 2] = -sqrt3 * m20 * m00;
            R[1, 3] = m22 * m01 + m20 * m02 - m21 * m02;
            R[1, 4] = -(m20 * m01 + m21 * m11);

            // 第三行 (m=0)
            R[2, 0] = sqrt3_4 * (m20 * m20 - m21 * m21);
            R[2, 1] = -sqrt3_2 * m22 * m20;
            R[2, 2] = 0.5f * (3f * m20 * m20 - 1f);
            R[2, 3] = -sqrt3_2 * m22 * m21;
            R[2, 4] = sqrt3_2 * m20 * m21;

            // 第四行 (m=+1)
            R[3, 0] = m20 * m01 + m21 * m11;
            R[3, 1] = m22 * m01 + m21 * m02;
            R[3, 2] = -sqrt3 * m20 * m01;
            R[3, 3] = m22 * m00 + m21 * m02;
            R[3, 4] = -(m20 * m00 + m21 * m10);

            // 第五行 (m=+2)
            R[4, 0] = 0.5f * (m01 * m01 - m00 * m00 + m10 * m10 - m11 * m11);
            R[4, 1] = -m02 * m01 + m12 * m10;
            R[4, 2] = sqrt3_2 * (m01 * m01 - m00 * m00);
            R[4, 3] = m02 * m00 - m12 * m11;
            R[4, 4] = 0.5f * (m00 * m01 - m10 * m11);

            // 应用旋转矩阵
            float[] result = new float[5];
            for (int i = 0; i < 5; i++)
            {
                result[i] = 0f;
                for (int j = 0; j < 5; j++)
                {
                    result[i] += R[i, j] * L2[j];
                }
            }

            return result;
        }

        // 辅助函数：从RGB通道的SH系数旋转
// 辅助函数：Vector4[3] 转 float[9]
        private static float[] Vector4x3ToFloat9(Vector4[] v)
        {
            return new float[9] 
            { 
                v[0].x, v[0].y, v[0].z, v[0].w,
                v[1].x, v[1].y, v[1].z, v[1].w,
                v[2].x 
            };
        }

// 辅助函数：float[9] 转 Vector4[3]
        private static Vector4[] Float9ToVector4x3(float[] f)
        {
            return new Vector4[3]
            {
                new Vector4(f[0], f[1], f[2], f[3]),
                new Vector4(f[4], f[5], f[6], f[7]),
                new Vector4(f[8], 0, 0, 0)
            };
        }

// 简化后的主函数
        public static void RotateSHColor(Vector4[] shRv, Vector4[] shGv, Vector4[] shBv, 
            Matrix4x4 rotation,
            out Vector4[] rotatedRv, out Vector4[] rotatedGv, out Vector4[] rotatedBv)
        {
            float[] shR = Vector4x3ToFloat9(shRv);
            float[] shG = Vector4x3ToFloat9(shGv);
            float[] shB = Vector4x3ToFloat9(shBv);
    
            float[] rotatedR = RotateSH(shR, rotation);
            float[] rotatedG = RotateSH(shG, rotation);
            float[] rotatedB = RotateSH(shB, rotation);
    
            rotatedRv = Float9ToVector4x3(rotatedR);
            rotatedGv = Float9ToVector4x3(rotatedG);
            rotatedBv = Float9ToVector4x3(rotatedB);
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

