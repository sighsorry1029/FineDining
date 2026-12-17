Shader "FineDining/ColdStore"
{
    Properties
    {
        _MainTex ("Surface and inverse glow", 2D) = "white" {}
        _Steel ("Icebox", Float) = 0
        _Color ("Placement", Color) = (1,1,1,1)
        _EmissionColor ("Highlight", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard addshadow
        #pragma target 3.0
        sampler2D _MainTex;
        half4 _Color, _EmissionColor;
        half _Steel;
        struct Input { float2 uv_MainTex; };

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half4 paint = tex2D(_MainTex, i.uv_MainTex);
            o.Albedo = paint.rgb * _Color.rgb;
            o.Smoothness = .12;
            o.Emission = _EmissionColor.rgb;
            if (_Steel > .5)
            {
                half silver = smoothstep(.1, .47, paint.r);
                o.Metallic = .23 + .32 * silver;
                o.Smoothness = .36 + .18 * silver;
                half energy = (1 - paint.a) * (.92 + .08 * sin(dot(i.uv_MainTex, float2(21,18)) - _Time.y));
                o.Emission += half3(.105, 1.42, 2.85) * energy * _Color.rgb;
            }
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
