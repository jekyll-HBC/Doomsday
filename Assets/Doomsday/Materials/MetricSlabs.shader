Shader "Doomsday MUST/B Metric slabs"
{
    Properties
    {
        _MainTex ("Seamless sRGB surface", 2D) = "white" {}
        _Metres ("Tile span in metres", Float) = 8
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert
        sampler2D _MainTex;
        float _Metres;
        fixed4 _Color;
        struct Input { float3 worldPos; float3 worldNormal; };
        void surf(Input i, inout SurfaceOutput o)
        {
            float3 p = i.worldPos / _Metres;
            float3 w = pow(abs(i.worldNormal), 12.0);
            w /= max(dot(w, float3(1,1,1)), 0.00001);
            fixed3 a = tex2D(_MainTex, p.zy).rgb;
            fixed3 b = tex2D(_MainTex, p.xz).rgb;
            fixed3 c = tex2D(_MainTex, p.xy).rgb;
            o.Albedo = (a*w.x + b*w.y + c*w.z) * _Color.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
