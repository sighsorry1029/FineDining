Shader "FineDining/ColdStore"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Surface and inverse glow", 2D) = "white" {}
        [NoScaleOffset] _Flow ("Intensity, travel, fork depth and phase", 2D) = "black" {}
        [HideInInspector] _Hinge ("Hinge", Vector) = (0,0,0,0)
        _Color ("Placement", Color) = (1,1,1,1)
        _EmissionColor ("Highlight", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard addshadow vertex:vert
        #pragma shader_feature_local _ICEBOX
        #pragma target 3.0
        sampler2D _MainTex, _Flow;
        float4 _Hinge;
        half4 _Color, _EmissionColor;
        // Keep UV, clock and fade in one interpolator on the SM3 forward pass.
        struct Input { float4 atlas; float4 panel; };

        void vert(inout appdata_full v, out Input i)
        {
            UNITY_INITIALIZE_OUTPUT(Input, i);
            i.atlas.xy = v.texcoord.xy;
            #if defined(_ICEBOX)
            // The hinge remains fixed in world space on both lid meshes and the body.
            float3 anchor = mul(unity_ObjectToWorld, float4(_Hinge.xyz, 1)).xyz;
            float seed = frac(dot(anchor, float3(.237, .417, .359)));
            i.panel = float4(v.texcoord1.xy, v.texcoord2.xy);
            float2 origin = v.texcoord.xy - i.panel.xy * i.panel.zw;
            // The two short sides share a tile. Offset their clocks as well.
            float phase = dot(origin, float2(5.3, 8.6)) + 2.9 * step(.9, v.normal.x);
            float t = _Time.y + 12.7 * seed + phase;
            i.atlas.z = t + .43 * sin(.66*t + phase);
            i.atlas.w = 1 - smoothstep(6, 20, distance(_WorldSpaceCameraPos, anchor));
            #endif
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half4 paint = tex2D(_MainTex, i.atlas.xy);
            o.Albedo = paint.rgb * _Color.rgb;
            o.Smoothness = .12;
            o.Emission = _EmissionColor.rgb;
            #if defined(_ICEBOX)
            half silver = smoothstep(.1, .47, paint.r);
            half frost = smoothstep(.09, .24, paint.b - paint.r);
            o.Metallic = (.23 + .32 * silver) * (1 - frost);
            o.Smoothness = lerp(.36 + .18 * silver, .21, frost);

            float t = i.atlas.z;
            half closeUp = i.atlas.w;
            // Two sequential shears move the trunk and its junctions together.
            // Each coefficient stays below 1, so p + k*p*(1-p) is monotonic
            // and stays in [0,1]. The span is zero on the frame and lining.
            float2 p = i.panel.xy;
            half motion = saturate((closeUp - .38) * 1.62);
            p.x += p.x * (1-p.x) * motion * .55 * sin(4.6*p.y - .86*t);
            p.y += p.y * (1-p.y) * motion * .77 * sin(7.1*p.x + .98*t);
            float2 uv = i.atlas.xy + (p - i.panel.xy) * i.panel.zw;
            half4 flow = tex2D(_Flow, uv);

            // Daughter branches inherit the parent's growth clock. As reach
            // falls the tips retract first, leaving the trunk continuously lit.
            half cycle = frac(t * .157 - flow.a);
            half reach = smoothstep(.04, .43, cycle) * (1 - smoothstep(.59, .96, cycle));
            half grown = 1 - smoothstep(reach, reach + .085, flow.b);
            half lag = frac(t * .23 - flow.g * 2.16);
            half crest = smoothstep(0, .08, lag) * (1 - smoothstep(.08, .55, lag));
            half thread = smoothstep(.07, .94, flow.r);
            half power = flow.r * (.08 + .23 * thread + 1.15 * crest);
            half3 light = half3(.03, 1.06, 2.55) * power
                        + half3(.88, 1.26, .96) * thread * crest * crest;
            // Restore the original shape before fading to its stable distant mip.
            half3 steady = half3(.07, .95, 1.94) * (1 - paint.a);
            o.Emission += lerp(steady, light * grown, saturate(closeUp * 2.64))
                        * step(.01, i.panel.z) * _Color.rgb;
            #endif
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
