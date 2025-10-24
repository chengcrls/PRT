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
            #pragma enable_d3d11_debug_symbols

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
                float4 uv         : TEXCOORD0;
                float4 uv1        : TEXCOORD1;
                float4 uv2        : TEXCOORD2;
                float4 uv3        : TEXCOORD3;
                float4 uv4        : TEXCOORD4;
                float4 uv5        : TEXCOORD5;
                float4 uv6        : TEXCOORD6;
                float4 uv7        : TEXCOORD7;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv        : TEXCOORD0;
                float4 t1        : TEXCOORD1;        
                float4 t2        : TEXCOORD2; 
                float4 t3        : TEXCOORD3; 
                float4 t4        : TEXCOORD4;
                float4 t5        : TEXCOORD5;
                float4 t6        : TEXCOORD6;
                float4 t7        : TEXCOORD7;
                float3 color:TEXCOORD8;
                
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
                OUT.t1 = IN.uv1;
                OUT.t2 = IN.uv2;
                OUT.t3 = IN.uv3;
                OUT.t4 = IN.uv4;
                OUT.t5 = IN.uv5;
                OUT.t6 = IN.uv6;
                OUT.t7 = IN.uv7;
                return OUT;
            }

            float3 frag(Varyings IN) : SV_Target
            {
                // Environment SH coeffs packed as described
                float r = Dot9(IN.t1, IN.t2, IN.t7.x, _EnvSHr[0], _EnvSHr[1], _EnvSHr[2].x);
                float g = Dot9(IN.t3, IN.t4, IN.t7.y, _EnvSHg[0], _EnvSHg[1], _EnvSHg[2].x);
                float b = Dot9(IN.t5, IN.t6, IN.t7.z, _EnvSHb[0], _EnvSHb[1], _EnvSHb[2].x);

                float3 prt = float3(r,g,b);
                float3 col = prt;
                return col;
            }
            ENDHLSL
        }
    }
}

