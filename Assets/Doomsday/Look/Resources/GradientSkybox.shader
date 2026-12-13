// Overcast daylight. Keep headroom for clouds without changing the scene's Trilight.
Shader "Doomsday MUST/Sky/Gradient Skybox"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (0.725490, 0.784314, 0.835294, 1)
        _Zenith ("Zenith", Color) = (0.376471, 0.482353, 0.596078, 1)
        _Cloud ("Cloud", Color) = (0.886275, 0.905882, 0.929412, 1)
        _CloudAmount ("Cloud Amount", Range(0, 1)) = 0.76
        _SkyIntensity ("Sky Intensity", Range(0, 1)) = 0.88
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half4 _Horizon, _Zenith, _Cloud;
            half _CloudAmount, _SkyIntensity;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }

            float hashCell(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float noise2D(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(hashCell(cell), hashCell(cell + float2(1, 0)), f.x);
                float b = lerp(hashCell(cell + float2(0, 1)), hashCell(cell + 1.0), f.x);
                return lerp(a, b, f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                float elevation = saturate(ray.y);
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(elevation));

                // Keep broad cloud banks at low elevation. Fade only below the horizon.
                float2 p = ray.xz * (2.0 / (elevation + 0.30));
                float field = 0.0;
                float weight = 0.533333;
                [unroll] for (int octave = 0; octave < 4; octave++)
                {
                    field += weight * noise2D(p);
                    p = mul(float2x2(1.6, -1.2, 1.2, 1.6), p) + 7.3;
                    weight *= 0.5;
                }
                half cover = smoothstep(0.31, 0.71, field) * smoothstep(-0.055, 0.035, ray.y);
                return half4(lerp(sky, _Cloud.rgb, cover * _CloudAmount) * _SkyIntensity, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
