Shader "PRT/UnlitPRT"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _BaseMap ("Base Map", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalRenderPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Name "Forward"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            // Global arrays set by PRTRuntime
            float4 _EnvSHr[3];
            float4 _EnvSHg[3];
            float4 _EnvSHb[3];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 uv2        : TEXCOORD1; // c0..c3
                float4 uv3        : TEXCOORD2; // c4..c7
                float4 uv4        : TEXCOORD3; // c8 in x
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float4 t0         : TEXCOORD1; // c0..c3
                float4 t1         : TEXCOORD2; // c4..c7
                float  t2         : TEXCOORD3; // c8
            };

            float Dot9(float4 a0, float4 a1, float a2, float4 b0, float4 b1, float b2)
            {
                float d = dot(a0, b0) + dot(a1, b1) + a2 * b2;
                return d;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.t0 = IN.uv2;
                OUT.t1 = IN.uv3;
                OUT.t2 = IN.uv4.x;
                return OUT;
            }

            float3 frag(Varyings IN) : SV_Target
            {
                // Environment SH coeffs packed as described
                float r = Dot9(IN.t0, IN.t1, IN.t2, _EnvSHr[0], _EnvSHr[1], _EnvSHr[2].x);
                float g = Dot9(IN.t0, IN.t1, IN.t2, _EnvSHg[0], _EnvSHg[1], _EnvSHg[2].x);
                float b = Dot9(IN.t0, IN.t1, IN.t2, _EnvSHb[0], _EnvSHb[1], _EnvSHb[2].x);

                float3 prt = float3(r,g,b) * (1.0/3.14159265358979323846);
                float4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                float3 col = albedo.rgb * prt;
                return col;
            }
            ENDHLSL
        }
    }
}

