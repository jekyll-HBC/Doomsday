Shader "Campus/Outdoor SketchUp Cutout"
{
    Properties
    {
        _MainTex ("Original texture", 2D) = "white" {}
        _Color ("SketchUp color", Color) = (1,1,1,1)
        _Cutoff ("Alpha threshold", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Lambert alphatest:_Cutoff addshadow
        sampler2D _MainTex;
        fixed4 _Color;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 paint = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = paint.rgb * _Color.rgb;
            o.Alpha = paint.a;
        }
        ENDCG
    }
    Fallback "Transparent/Cutout/Diffuse"
}
