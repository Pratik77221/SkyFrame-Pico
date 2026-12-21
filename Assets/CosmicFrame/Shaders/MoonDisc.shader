// A camera-facing moon disc shaded like a sphere, so the phase can be set from script.
// _LightDirBB is the light direction in the disc's own space: x right, y up, z towards the viewer.
Shader "CosmicFrame/MoonDisc"
{
    Properties
    {
        _MainTex ("Moon albedo (alpha = disc)", 2D) = "white" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Earthshine ("Dark side brightness", Range(0, 0.3)) = 0.05
        _LightDirBB ("Light direction (disc space)", Vector) = (0, 0, 1, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Tint;
            float _Earthshine;
            float4 _LightDirBB;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                float2 p = (i.uv - 0.5) * 2.0;
                float r2 = dot(p, p);
                float edge = 1.0 - smoothstep(0.94, 1.0, r2);
                float3 n = float3(p.x, p.y, sqrt(saturate(1.0 - r2)));
                float lit = saturate(dot(n, normalize(_LightDirBB.xyz)));
                // A slightly sharpened terminator reads better at small sizes.
                lit = smoothstep(0.0, 0.25, lit) * (0.55 + 0.45 * lit);
                fixed3 col = tex.rgb * _Tint.rgb * (_Earthshine + lit);
                return fixed4(col, tex.a * edge * _Tint.a);
            }
            ENDCG
        }
    }
}
