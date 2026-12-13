Shader "Hidden/CampusB/WallMask"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct V { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; };
            V vert(appdata_base v)
            {
                V o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            fixed4 frag(V i):SV_Target
            {
                return abs(normalize(i.normal).y)<0.45 ? fixed4(1,0,1,1) : fixed4(0,0,0,1);
            }
            ENDCG
        }
    }
}
