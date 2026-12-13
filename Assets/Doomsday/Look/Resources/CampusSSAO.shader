Shader "Hidden/Doomsday MUST/Campus SSAO"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        sampler2D _MainTex, _Occlusion;
        float4 _MainTex_TexelSize, _Focal, _Pixel;
        float _Radius, _Strength, _Bias;

        float Eye(float2 uv)
        {
            return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
        }

        // Camera-relative coordinates, positive z forward. Projection and reconstruction
        // use the same depth texture UV convention, independent of the color buffer.
        float3 Position(float2 uv)
        {
            return float3((uv * 2.0 - 1.0) * _Focal.zw, 1.0) * Eye(uv);
        }

        float3 SurfaceNormal(float2 uv, float3 p)
        {
            float2 x = float2(_Pixel.x, 0);
            float2 y = float2(0, _Pixel.y);
            float3 left = p - Position(uv - x);
            float3 right = Position(uv + x) - p;
            float3 down = p - Position(uv - y);
            float3 up = Position(uv + y) - p;
            // Choose the smaller depth jump on each axis to avoid spanning silhouettes.
            float3 dx = abs(left.z) < abs(right.z) ? left : right;
            float3 dy = abs(down.z) < abs(up.z) ? down : up;
            float3 n = cross(dy, dx);
            return n * rsqrt(max(dot(n, n), 1e-20));
        }

        // Golden-angle hemisphere, stratified elevation, denser near the contact point.
        static const float3 kernel[11] = {
                float3(0.076620, 0.000000, 0.027701),
                float3(-0.031867, 0.029193, 0.103917),
                float3(0.011295, -0.128705, 0.094411),
                float3(0.129757, 0.169245, 0.056634),
                float3(-0.156413, -0.027667, 0.245908),
                float3(0.272926, -0.173613, 0.190095),
                float3(-0.119444, 0.444324, 0.080976),
                float3(-0.171184, -0.329604, 0.429842),
                float3(0.576466, 0.210524, 0.286765),
                float3(-0.731626, 0.302005, 0.071526),
                float3(0.288211, -0.615890, 0.619282)
        };

        float2 Occlusion(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            float3 p = Position(uv);
            if (p.z >= min(45.0, _ProjectionParams.z * 0.999)) return float2(0, p.z);
            float3 n = SurfaceNormal(uv, p);
            if (dot(n, n) < 0.5) return float2(0, p.z);
            float3 axis = abs(n.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0);
            float3 t = normalize(cross(axis, n));
            float3 b = cross(n, t);
            float noise = frac(52.982 * frac(dot(floor(uv * _Pixel.zw), float2(0.06711056, 0.00583715))));
            float sn, cs;
            sincos(6.2831853 * noise, sn, cs);
            float3 tx = t * cs + b * sn;
            float3 ty = b * cs - t * sn;
            float sum = 0;
            [unroll] for (int k = 0; k < 11; ++k)
            {
                float3 h = kernel[k];
                float3 q = p + (tx * h.x + ty * h.y + n * h.z) * _Radius;
                float2 projected = 0.5 + 0.5 * q.xy * _Focal.xy / max(q.z, 0.001);
                float2 tap = (floor(projected * _Pixel.zw) + 0.5) * _Pixel.xy;
                float3 hit = Position(tap);
                float3 delta = hit - p;
                float inView = all(abs(tap - 0.5) < 0.5) && q.z > _ProjectionParams.y ? 1.0 : 0.0;
                float blocked = step(hit.z + _Bias, q.z) * step(_Bias, dot(n, delta));
                float falloff = saturate(1.0 - dot(delta, delta) / (_Radius * _Radius));
                sum += blocked * falloff * inView;
            }
            return float2(sum * (1.0 - smoothstep(25.0, 45.0, p.z)) / 11.0, p.z);
        }

        // Only this packed AO/depth texture is filtered. No more camera depth reads.
        float2 FilterAO(sampler2D packedAO, float2 uv, float2 strideUV)
        {
            float2 center = tex2D(packedAO, uv).rg;
            float total = center.x;
            float weight = 1.0;
            [unroll] for (int k = -3; k <= 3; ++k)
            {
                if (k == 0) continue;
                float2 v = tex2D(packedAO, uv + strideUV * k).rg;
                float dz = (v.y - center.y) / max(0.035, center.y * 0.012);
                float w = exp2(-0.20 * k * k - dz * dz);
                total += w * v.x;
                weight += w;
            }
            return float2(total / weight, center.y);
        }

        float2 Horizontal(v2f_img i) : SV_Target
        {
            return FilterAO(_MainTex, i.uv, float2(_Pixel.x, 0));
        }

        half4 Composite(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            #if UNITY_UV_STARTS_AT_TOP
            if (_MainTex_TexelSize.y < 0) uv.y = 1.0 - uv.y;
            #endif
            float amount = FilterAO(_Occlusion, uv, float2(0, _Pixel.y)).x;
            half4 color = tex2D(_MainTex, i.uv);
            color.rgb *= 1.0 - min(0.78, amount * _Strength);
            return color;
        }
        ENDCG

        Pass
        {
            Name "Occlusion"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Occlusion
            ENDCG
        }
        Pass
        {
            Name "Horizontal"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Horizontal
            ENDCG
        }
        Pass
        {
            Name "Composite"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Composite
            ENDCG
        }
    }
    Fallback Off
}
