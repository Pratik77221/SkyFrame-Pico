// Photogrammetry map tiles (Cesium / Google Photorealistic 3D Tiles) on the table disc.
// Cuts the map to the round disc and lets the sun of the app cast real-time shadows on it.
// Property names follow Cesium for Unity tileset materials.
Shader "CosmicFrame/MapTile"
{
    Properties
    {
        _baseColorTexture ("Base Color", 2D) = "white" {}
        _baseColorFactor ("Base Color Factor", Color) = (1,1,1,1)
        _ShadowStrength ("Shadow strength", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_baseColorTexture); SAMPLER(sampler_baseColorTexture);
        CBUFFER_START(UnityPerMaterial)
            float4 _baseColorTexture_ST;
            half4 _baseColorFactor;
            half _ShadowStrength;
        CBUFFER_END

        // Set every frame by MapTiles.cs
        float4x4 _CF_WorldToStage;
        float _CF_DiscRadius;
        half4 _CF_MapTint;
        float _CF_BaseClip;   // stage height below which the map is cut away
        float _CF_MapReveal;  // 0 = hidden (a new place whose level is not known yet), 1 = fully shown

        void DiscClip(float3 positionWS)
        {
            float3 p = mul(_CF_WorldToStage, float4(positionWS, 1.0)).xyz;
            clip(min(min(_CF_DiscRadius - length(p.xz), p.y - _CF_BaseClip), _CF_MapReveal - 0.01));
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                DiscClip(IN.positionWS);
                half4 c = SAMPLE_TEXTURE2D(_baseColorTexture, sampler_baseColorTexture, IN.uv) * _baseColorFactor;

                // The tiles carry no normals; take the face normal from screen-space derivatives.
                float3 n = normalize(cross(ddy(IN.positionWS), ddx(IN.positionWS)));
                // The sign of the derivatives depends on how the render target is oriented (it differs between
                // the editor and the headset); a visible face always looks at the viewer, so use that.
                if (dot(n, GetWorldSpaceNormalizeViewDir(IN.positionWS)) < 0.0) n = -n;
                Light light = GetMainLight(TransformWorldToShadowCoord(IN.positionWS + n * 0.0015));
                half facing = smoothstep(0.0, 0.25, dot(n, light.direction));
                half lit = min(light.shadowAttenuation, facing);
                c.rgb *= lerp(1.0 - _ShadowStrength, 1.0, lit) * _CF_MapTint.rgb;
                c.rgb = lerp(half3(0.09, 0.12, 0.18), c.rgb, saturate(_CF_MapReveal));   // rises out of the base colour
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            // The tiles sit under a mirrored (negative-scale) georeference; with back-face culling the shadow
            // pass drew nothing for them, so it draws both sides (photogrammetry is one surface, no cost).
            Cull Off
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                #if UNITY_REVERSED_Z
                OUT.positionCS.z = min(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                OUT.positionCS.z = max(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                DiscClip(IN.positionWS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                DiscClip(IN.positionWS);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }
}
