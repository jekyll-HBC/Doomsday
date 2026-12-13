// Unity 2022.3 Built-in Forward，单主方向光。暂不支持法线贴图 / AO / 高光。
// B 工位用 _Color 指定类别中间调。原贴图只提供轻微明暗和裁切轮廓。
Shader "Doomsday MUST/Toon Surface"
{
    Properties
    {
        _MainTex ("Original Texture", 2D) = "white" {}
        _Color ("Category Midtone", Color) = (0.290196, 0.305882, 0.333333, 1)
        _ShadowColor ("Shadow", Color) = (0.101961, 0.113725, 0.141176, 1)
        _LightColor ("Highlight", Color) = (0.721569, 0.705882, 0.650980, 1)
        _ShadeThreshold ("Shadow to Midtone", Range(0.01, 0.99)) = 0.25
        _LightThreshold ("Midtone to Highlight", Range(0.02, 1)) = 0.65
        [ToggleUI] _Cutout ("Alpha Cutout", Float) = 0
        _Cutoff ("Alpha Threshold", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        ZWrite On

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        float4 _MainTex_ST;
        half4 _Color, _ShadowColor, _LightColor;
        half _ShadeThreshold, _LightThreshold, _Cutout, _Cutoff;

        half3 SampleSurface(float2 uv)
        {
            half4 paint = tex2D(_MainTex, uv);
            if (_Cutout >= 0.5)
                clip(paint.a - _Cutoff);
            return paint.rgb;
        }

        float3 FaceNormal(float3 normal, float facing)
        {
            return normalize(normal) * (facing >= 0 ? 1.0 : -1.0);
        }
        ENDCG

        Pass
        {
            Name "ForwardBase"
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "AutoLight.cginc"

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                SHADOW_COORDS(2)
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o)
                return o;
            }

            half4 frag(Varyings i, float facing : VFACE) : SV_Target
            {
                half3 paint = SampleSurface(i.uv);
                float3 n = FaceNormal(i.worldNormal, facing);
                half ndotl = saturate(dot(n, _WorldSpaceLightPos0.xyz));
                half direct = ndotl * SHADOW_ATTENUATION(i);

                // 固定暗档由色板决定，不受 Flat 环境光强度影响。
                half upper = max(_LightThreshold, _ShadeThreshold + 0.01);
                half3 band = lerp(_ShadowColor.rgb, _Color.rgb,
                                  step(_ShadeThreshold, direct));
                band = lerp(band, _LightColor.rgb, step(upper, direct));
                half detail = lerp(1.0, saturate(Luminance(paint)), 0.15);
                return half4(band * detail, 1.0);
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster

            struct Varyings
            {
                V2F_SHADOW_CASTER;
                float2 uv : TEXCOORD1;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                SampleSurface(i.uv);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }

        // 占位，当前未被调用。Built-in 相机不自动调度此 Pass，首版描边仅读深度。
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 viewNormal : TEXCOORD1;
                float3 viewPos : TEXCOORD2;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.viewNormal = COMPUTE_VIEW_NORMAL;
                o.viewPos = UnityObjectToViewPos(v.vertex);
                return o;
            }

            float4 frag(Varyings i, float facing : VFACE) : SV_Target
            {
                SampleSurface(i.uv);
                float depth = -i.viewPos.z * _ProjectionParams.w;
                return EncodeDepthNormal(min(depth, 0.99999), FaceNormal(i.viewNormal, facing));
            }
            ENDCG
        }
    }
    Fallback Off
}
