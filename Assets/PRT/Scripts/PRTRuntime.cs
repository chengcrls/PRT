using UnityEngine;

namespace PRT
{
    // Attach once in scene. Sets shader globals from PRTEnvironmentSH.
    public class PRTRuntime : MonoBehaviour
    {
        public PRTEnvironmentSH environmentSH;

        static readonly int _EnvSHr = Shader.PropertyToID("_EnvSHr");
        static readonly int _EnvSHg = Shader.PropertyToID("_EnvSHg");
        static readonly int _EnvSHb = Shader.PropertyToID("_EnvSHb");

        private void OnEnable() => Apply();
        private void OnValidate() => Apply();

        public void Apply()
        {
            if (environmentSH == null) return;
            Shader.SetGlobalVectorArray(_EnvSHr, environmentSH.r);
            Shader.SetGlobalVectorArray(_EnvSHg, environmentSH.g);
            Shader.SetGlobalVectorArray(_EnvSHb, environmentSH.b);
        }
    }
}

