// Easy Plug Socket (EPS) - 変形に最初から対応した、単純な見た目のシェーダー
// SPDX-License-Identifier: MIT
//
// 動作確認用のプラグや、ほかのシェーダーが書き換えに対応できなかったときの代わりに使う。
Shader "Easy Plug Socket/Simple"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.72, 0.78, 1)
        _MainTex ("Texture", 2D) = "white" {}
        _ShadeStrength ("Shade Strength", Range(0, 1)) = 0.35
        [HideInInspector] _EPS_Enabled ("EPS Enabled", Float) = 0
        [HideInInspector] _EPS_Length ("EPS Length", Float) = 0.1
        [HideInInspector] _EPS_Radius ("EPS Radius", Float) = 0.02
        [HideInInspector] _EPS_LocalScaled ("EPS Local Scaled", Float) = 0
        [HideInInspector] _EPS_O2P0 ("EPS O2P0", Vector) = (1,0,0,0)
        [HideInInspector] _EPS_O2P1 ("EPS O2P1", Vector) = (0,1,0,0)
        [HideInInspector] _EPS_O2P2 ("EPS O2P2", Vector) = (0,0,1,0)
        [HideInInspector] _EPS_P2O0 ("EPS P2O0", Vector) = (1,0,0,0)
        [HideInInspector] _EPS_P2O1 ("EPS P2O1", Vector) = (0,1,0,0)
        [HideInInspector] _EPS_P2O2 ("EPS P2O2", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "EPS_Deform.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _ShadeStrength;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = v.vertex.xyz;
                float3 n = v.normal;
                float3 t = v.tangent.xyz;
                EPS_DeformVertex(p, n, t);
                o.pos = UnityObjectToClipPos(float4(p, 1.0));
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.normalWS = UnityObjectToWorldNormal(n);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv) * _Color;
                float3 n = normalize(i.normalWS);
                float3 l = normalize(_WorldSpaceLightPos0.xyz + float3(0.0, 0.0001, 0.0));
                float ndl = dot(n, l) * 0.5 + 0.5;
                float3 light = max(_LightColor0.rgb, 0.0) * lerp(1.0 - _ShadeStrength, 1.0, ndl) + ShadeSH9(float4(n, 1.0));
                col.rgb *= min(light, 1.2);
                return col;
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            #include "EPS_Deform.cginc"

            struct v2f
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = v.vertex.xyz;
                float3 n = v.normal;
                float3 t = v.tangent.xyz;
                EPS_DeformVertex(p, n, t);
                v.vertex.xyz = p;
                v.normal = n;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    Fallback Off
}
