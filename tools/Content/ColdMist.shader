Shader "FineDining/ColdMist"
{
    Properties { _MainTex ("Vapour", 2D) = "gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct MistVertex
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };

            MistVertex vert(appdata_full v)
            {
                MistVertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            fixed4 frag(MistVertex i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                // Two slow, crossing currents break up the outline of each billboard.
                float2 drift = _Time.y * float2(.033, -.057) + i.color.rb * 2;
                half bulk = tex2D(_MainTex, i.uv * .68 + drift).r;
                half curls = tex2D(_MainTex, i.uv.yx * 1.35 - drift + bulk * .16).r;
                half density = bulk * .62 + curls * .38;
                half edge = saturate(1 - dot(p,p));
                half haze = smoothstep(.15, .78, density + .31 * edge - .18);
                fixed4 color = fixed4(i.color.rgb * (.88 + density * .22), i.color.a * haze * edge * (edge * .65 + .35));
                UNITY_APPLY_FOG(i.fogCoord, color);
                return color;
            }
            ENDCG
        }
    }
}
