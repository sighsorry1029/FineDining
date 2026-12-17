Shader "FineDining/DropGlint"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vertex
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct SpriteVertex { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            SpriteVertex vertex(appdata_full v)
            {
                SpriteVertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.texcoord.xy * 2 - 1;
                return o;
            }
            fixed4 frag(SpriteVertex i) : SV_Target
            {
                float2 p = abs(i.uv);
                half core = saturate(1 - length(p));
                half ray = saturate(1 - max(p.x,p.y) - 12 * min(p.x,p.y));
                return half4(i.color.rgb, i.color.a * saturate(ray * ray + core * core * core * .35));
            }
            ENDCG
        }
    }
}
