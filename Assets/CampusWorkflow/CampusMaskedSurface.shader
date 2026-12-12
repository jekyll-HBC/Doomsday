Shader "Campus/Workflow Masked Surface"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Lambert addshadow
        sampler2D _MainTex;
        fixed4 _Color;
        float3 _CampusWorkflowMaskCenter;
        float3 _CampusWorkflowMaskExtent;
        struct Input { float2 uv_MainTex; float3 worldPos; };
        void surf(Input IN, inout SurfaceOutput o)
        {
            if (_CampusWorkflowMaskExtent.x > 0)
            {
                float3 distanceToBox = abs(IN.worldPos - _CampusWorkflowMaskCenter) - _CampusWorkflowMaskExtent;
                clip(max(distanceToBox.x, max(distanceToBox.y, distanceToBox.z)));
            }
            o.Albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
