using UnityEngine;

namespace PRT
{
    // Stores 2nd-order (9-coeff) SH of environment for RGB, packed as 3 float4s per channel.
    // [0] = c0..c3 (xyzw), [1] = c4..c7 (xyzw), [2].x = c8
    [CreateAssetMenu(fileName = "PRT_EnvironmentSH", menuName = "PRT/Environment SH (Order2)")]
    public class PRTEnvironmentSH : ScriptableObject
    {
        public Vector4[] r = new Vector4[3];
        public Vector4[] g = new Vector4[3];
        public Vector4[] b = new Vector4[3];
    }
}

