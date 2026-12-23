Shader "GunDemo/Characters/Character Toon"
{
    Properties
    {
        [MainTexture] _BaseMap("主贴图", 2D) = "white" {}
        [MainColor] _BaseColor("基础颜色", Color) = (1, 1, 1, 1)

        [Header(Material Profile)]
        [Enum(Face,0,Skin,1,Hair,2,Fabric,3,Metal,4,Eye,5,Detail,6)]
        _MaterialType("材质类型", Float) = 3

        [Header(Three Band Toon Lighting)]
        _ShadowColor("浅阴影颜色", Color) = (0.62, 0.66, 0.76, 1)
        _DeepShadowColor("深阴影颜色", Color) = (0.24, 0.28, 0.38, 1)
        _ShadowThreshold("亮部边界", Range(-0.4, 0.8)) = 0.08
        _DeepShadowThreshold("深阴影边界", Range(-1, 0.4)) = -0.35
        _ShadowSoftness("明暗过渡", Range(0.001, 0.35)) = 0.07
        _AmbientStrength("环境补光", Range(0, 1)) = 0.035
        _AdditionalLightStrength("场景附加光强度", Range(0, 1)) = 0.22
        _LightingFlatten("贴图直出比例", Range(0, 1)) = 0.06
        _LightStrength("亮部强度", Range(0, 1.5)) = 0.84

        [Header(Face And Skin)]
        _FaceShadowStrength("脸部阴影强度", Range(0, 1)) = 0.72
        _FaceShadowWrap("脸部包裹光", Range(0, 1)) = 0.58
        _FaceShadowOffset("脸部阴影偏移", Range(-0.5, 0.5)) = 0.04
        _SkinWarmColor("皮肤透光颜色", Color) = (1, 0.46, 0.36, 1)
        _SkinWarmStrength("皮肤透光强度", Range(0, 0.35)) = 0.055

        [Header(Stylized Specular)]
        _SpecColor("高光颜色", Color) = (1, 1, 1, 1)
        _SpecStrength("高光强度", Range(0, 2)) = 0.08
        _SpecPower("高光锐度", Range(2, 256)) = 56
        _SpecSoftness("高光边缘", Range(0.001, 0.5)) = 0.06

        [Header(Hair Highlight)]
        _HairHighlightColor("头发高光颜色", Color) = (0.58, 0.72, 1, 1)
        _HairHighlightStrength("头发高光强度", Range(0, 1)) = 0.14
        _HairHighlightPower("头发高光锐度", Range(2, 128)) = 24
        _HairHighlightShift("头发高光偏移", Range(-1, 1)) = 0.18

        [Header(Metal Highlight)]
        _MetalHighlightColor("金属反射颜色", Color) = (0.68, 0.78, 1, 1)
        _MetalHighlightStrength("金属反射强度", Range(0, 1)) = 0.24
        _MetalHighlightPower("金属反射锐度", Range(1, 32)) = 6

        [Header(Depth Styled Rim)]
        _RimColor("边缘光颜色", Color) = (0.5, 0.65, 0.95, 1)
        _RimStrength("边缘光强度", Range(0, 0.5)) = 0.035
        _RimPower("边缘光范围", Range(1, 12)) = 5
        _RimShadowOnly("暗侧边缘比例", Range(0, 1)) = 0.65

        [Header(Surface)]
        [Toggle] _AlphaClip("透明裁剪", Float) = 0
        _Cutoff("透明裁剪阈值", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("剔除模式", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("源混合", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("目标混合", Float) = 0
        [Toggle] _ZWrite("写入深度", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "CharacterToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _MaterialType;
                half4 _ShadowColor;
                half4 _DeepShadowColor;
                half _ShadowThreshold;
                half _DeepShadowThreshold;
                half _ShadowSoftness;
                half _AmbientStrength;
                half _AdditionalLightStrength;
                half _LightingFlatten;
                half _LightStrength;
                half _FaceShadowStrength;
                half _FaceShadowWrap;
                half _FaceShadowOffset;
                half4 _SkinWarmColor;
                half _SkinWarmStrength;
                half4 _SpecColor;
                half _SpecStrength;
                half _SpecPower;
                half _SpecSoftness;
                half4 _HairHighlightColor;
                half _HairHighlightStrength;
                half _HairHighlightPower;
                half _HairHighlightShift;
                half4 _MetalHighlightColor;
                half _MetalHighlightStrength;
                half _MetalHighlightPower;
                half4 _RimColor;
                half _RimStrength;
                half _RimPower;
                half _RimShadowOnly;
                half _AlphaClip;
                half _Cutoff;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalInputs.normalWS);
                output.tangentWS = half4(normalInputs.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                return output;
            }

            half ThreeBandMask(half value, half edge, half softness)
            {
                return smoothstep(edge - softness, edge + softness, value);
            }

            half3 EvaluateToonLighting(half nDotL, half shadowAttenuation, half3 lightColor)
            {
                half shapedNdotL = lerp(-1.0h, nDotL, shadowAttenuation);
                half deepToShallow = ThreeBandMask(shapedNdotL, _DeepShadowThreshold, _ShadowSoftness);
                half shallowToLight = ThreeBandMask(shapedNdotL, _ShadowThreshold, _ShadowSoftness);
                half3 shadowBand = lerp(_DeepShadowColor.rgb, _ShadowColor.rgb, deepToShallow);
                half3 litBand = min(lightColor * _LightStrength, 1.0h.xxx);
                return lerp(shadowBand * _LightStrength, litBand, shallowToLight);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                if (_AlphaClip > 0.5h)
                {
                    clip(baseSample.a - _Cutoff);
                }

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half tangentValid = step(0.1h, dot(input.tangentWS.xyz, input.tangentWS.xyz));
                half3 tangentWS = SafeNormalize(input.tangentWS.xyz);
                half3 viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half nDotL = dot(normalWS, mainLight.direction);
                half faceProfile = 1.0h - step(0.5h, _MaterialType);
                half skinProfile = step(0.5h, _MaterialType) * (1.0h - step(1.5h, _MaterialType));
                half hairProfile = step(1.5h, _MaterialType) * (1.0h - step(2.5h, _MaterialType));
                half metalProfile = step(3.5h, _MaterialType) * (1.0h - step(4.5h, _MaterialType));
                half eyeProfile = step(4.5h, _MaterialType) * (1.0h - step(5.5h, _MaterialType));
                half fabricProfile = step(2.5h, _MaterialType) * (1.0h - step(3.5h, _MaterialType));

                half wrappedFaceNdotL = lerp(nDotL, nDotL * 0.35h + 0.32h, _FaceShadowWrap) + _FaceShadowOffset;
                half profileNdotL = lerp(nDotL, wrappedFaceNdotL, faceProfile);
                half3 toonLighting = EvaluateToonLighting(profileNdotL, mainLight.shadowAttenuation, mainLight.color);
                half3 faceLighting = lerp(min(mainLight.color * _LightStrength, 1.0h.xxx), toonLighting, _FaceShadowStrength);
                toonLighting = lerp(toonLighting, faceLighting, faceProfile);

                half3 ambientFloor = max(SampleSH(normalWS) * _AmbientStrength, 0.0h.xxx);
                toonLighting = max(toonLighting, ambientFloor);
                toonLighting = lerp(toonLighting, 1.0h.xxx, _LightingFlatten);

                half3 halfDirection = SafeNormalize(mainLight.direction + viewDirectionWS);
                half rawSpecular = pow(saturate(dot(normalWS, halfDirection)), max(2.0h, _SpecPower));
                half specular = smoothstep(0.5h - _SpecSoftness, 0.5h + _SpecSoftness, rawSpecular);
                specular *= _SpecStrength * ThreeBandMask(profileNdotL, _ShadowThreshold, _ShadowSoftness);
                specular *= lerp(1.0h, 0.2h, faceProfile + skinProfile * 0.65h);
                specular *= 1.0h - fabricProfile * 0.8h - hairProfile * 0.7h;

                half3 shiftedTangent = SafeNormalize(tangentWS + normalWS * _HairHighlightShift);
                half tangentDotHalf = dot(shiftedTangent, halfDirection);
                half hairSin = sqrt(saturate(1.0h - tangentDotHalf * tangentDotHalf));
                half hairHighlight = pow(hairSin, max(2.0h, _HairHighlightPower));
                hairHighlight = smoothstep(0.58h, 0.88h, hairHighlight);
                hairHighlight *= _HairHighlightStrength * 0.35h * hairProfile * tangentValid * saturate(profileNdotL * 0.5h + 0.5h);

                half3 normalVS = TransformWorldToViewDir(normalWS, true);
                half metalBand = pow(saturate(normalVS.y * 0.5h + 0.5h), max(1.0h, _MetalHighlightPower));
                metalBand *= _MetalHighlightStrength * metalProfile;

                half rimBase = pow(1.0h - saturate(dot(normalWS, viewDirectionWS)), _RimPower);
                half shadowSide = 1.0h - saturate(profileNdotL * 0.5h + 0.5h);
                half rimMask = lerp(1.0h, shadowSide, _RimShadowOnly);
                half rim = rimBase * _RimStrength * rimMask;

                half skinWarmMask = (faceProfile + skinProfile) * shadowSide * _SkinWarmStrength;

                half3 color = baseSample.rgb * toonLighting;

                half3 additionalLighting = 0.0h.xxx;
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalWS = normalWS;
                    inputData.viewDirectionWS = viewDirectionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                    uint pixelLightCount = GetAdditionalLightsCount();

                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light sceneLight = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                        half wrappedNdotL = saturate(dot(normalWS, sceneLight.direction) * 0.5h + 0.5h);
                        additionalLighting += sceneLight.color * wrappedNdotL * sceneLight.distanceAttenuation * sceneLight.shadowAttenuation;
                    }
                    #endif

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light sceneLight = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                        half wrappedNdotL = saturate(dot(normalWS, sceneLight.direction) * 0.5h + 0.5h);
                        additionalLighting += sceneLight.color * wrappedNdotL * sceneLight.distanceAttenuation * sceneLight.shadowAttenuation;
                    LIGHT_LOOP_END
                #endif
                color += baseSample.rgb * additionalLighting * _AdditionalLightStrength;

                color += _SkinWarmColor.rgb * skinWarmMask;
                color += _SpecColor.rgb * specular;
                color += _HairHighlightColor.rgb * hairHighlight;
                color += _MetalHighlightColor.rgb * metalBand;
                color += _RimColor.rgb * rim;

                color = lerp(color, baseSample.rgb * lerp(0.92h.xxx, 1.0h.xxx, _LightingFlatten), eyeProfile * 0.35h);
                color = MixFog(color, input.fogFactor);
                return half4(color, baseSample.a);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
