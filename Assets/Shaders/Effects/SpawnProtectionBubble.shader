Shader "GunDemo/Effects/Spawn Protection Bubble"
{
    Properties
    {
        [HDR] _BaseColor("泡泡底色", Color) = (1.1, 0.62, 0.08, 0.055)
        [HDR] _EdgeColor("边缘亮色", Color) = (2.4, 1.55, 0.35, 0.72)
        [HDR] _ScanColor("扫描带颜色", Color) = (1.8, 1.15, 0.25, 0.28)
        _Opacity("整体透明度", Range(0, 1)) = 0.72
        _EdgePower("边缘收束", Range(0.5, 8)) = 3.2
        _EdgeIntensity("边缘强度", Range(0, 3)) = 1.15
        _NoiseScale("流动纹理大小", Range(0.2, 12)) = 3.6
        _NoiseSpeed("流动速度", Range(0, 3)) = 0.32
        _NoiseStrength("纹理透明度", Range(0, 1)) = 0.13
        _ScanScale("扫描带间距", Range(0.05, 2)) = 0.36
        _ScanSpeed("扫描速度", Range(-3, 3)) = 0.42
        _ScanWidth("扫描带宽度", Range(0.01, 0.5)) = 0.09
        _PulseSpeed("呼吸速度", Range(0, 8)) = 1.8
        _PulseAmount("呼吸幅度", Range(0, 0.5)) = 0.08
        [HDR] _RippleColor("命中波纹颜色", Color) = (3.2, 2.2, 0.65, 0.9)
        _RippleRadius("波纹扩散范围", Range(0.05, 1.2)) = 0.52
        _RippleWidth("波纹宽度", Range(0.002, 0.15)) = 0.026
        _RippleIntensity("波纹亮度", Range(0, 5)) = 1.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "SpawnProtectionBubble"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 viewDirectionWS : TEXCOORD2;
                half3 directionOS : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeColor;
                half4 _ScanColor;
                half _Opacity;
                half _EdgePower;
                half _EdgeIntensity;
                half _NoiseScale;
                half _NoiseSpeed;
                half _NoiseStrength;
                half _ScanScale;
                half _ScanSpeed;
                half _ScanWidth;
                half _PulseSpeed;
                half _PulseAmount;
                half4 _RippleColor;
                half _RippleRadius;
                half _RippleWidth;
                half _RippleIntensity;
            CBUFFER_END

            #define MAX_RIPPLE_HITS 32
            float4 _RippleHits[MAX_RIPPLE_HITS];
            float _RippleHitCount;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionInputs.positionWS);
                output.directionOS = normalize(input.positionOS.xyz);
                return output;
            }

            half Hash31(float3 samplePosition)
            {
                samplePosition = frac(samplePosition * 0.1031);
                samplePosition += dot(samplePosition, samplePosition.yzx + 33.33);
                return frac((samplePosition.x + samplePosition.y) * samplePosition.z);
            }

            half ValueNoise(float3 samplePosition)
            {
                float3 cell = floor(samplePosition);
                float3 blend = frac(samplePosition);
                blend = blend * blend * (3.0 - 2.0 * blend);

                half x00 = lerp(Hash31(cell), Hash31(cell + float3(1, 0, 0)), blend.x);
                half x10 = lerp(Hash31(cell + float3(0, 1, 0)), Hash31(cell + float3(1, 1, 0)), blend.x);
                half x01 = lerp(Hash31(cell + float3(0, 0, 1)), Hash31(cell + float3(1, 0, 1)), blend.x);
                half x11 = lerp(Hash31(cell + float3(0, 1, 1)), Hash31(cell + float3(1, 1, 1)), blend.x);
                return lerp(lerp(x00, x10, blend.y), lerp(x01, x11, blend.y), blend.z);
            }

            half Hash11(half value)
            {
                return frac(sin(value * 127.1h) * 43758.5453h);
            }

            half CalculateRipple(
                half3 surfaceDirection,
                half3 hitDirection,
                half hitProgress)
            {
                hitDirection = normalize(hitDirection);
                half surfaceDistance = length(surfaceDirection - hitDirection);
                half expansion = smoothstep(0.0h, 0.78h, hitProgress);
                half leadingRadius = lerp(0.015h, _RippleRadius, expansion);
                half leadingDistance = abs(surfaceDistance - leadingRadius);
                half leadingRing = 1.0h - smoothstep(
                    _RippleWidth,
                    _RippleWidth * 2.1h,
                    leadingDistance);

                half trailingRadius = max(0.0h, leadingRadius - _RippleRadius * 0.18h);
                half trailingDistance = abs(surfaceDistance - trailingRadius);
                half trailingRing = (1.0h - smoothstep(
                    _RippleWidth * 0.65h,
                    _RippleWidth * 1.8h,
                    trailingDistance)) * 0.32h;
                trailingRing *= smoothstep(0.13h, 0.32h, hitProgress);

                half impactFlash = (1.0h - smoothstep(0.0h, 0.09h, surfaceDistance)) *
                    (1.0h - smoothstep(0.0h, 0.16h, hitProgress));
                return saturate(max(leadingRing, trailingRing) + impactFlash);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = normalize(input.viewDirectionWS);
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewWS)), _EdgePower);

                float time = _Time.y;
                float3 noisePosition = input.positionWS * _NoiseScale;
                noisePosition += float3(time * _NoiseSpeed, -time * _NoiseSpeed * 0.65, time * _NoiseSpeed * 0.37);
                half noise = ValueNoise(noisePosition);

                half scanPhase = frac(input.positionWS.y * _ScanScale - time * _ScanSpeed);
                half scanDistance = abs(scanPhase - 0.5h);
                half scan = 1.0h - smoothstep(_ScanWidth, _ScanWidth * 2.2h, scanDistance);
                half pulse = 1.0h + sin(time * _PulseSpeed) * _PulseAmount;

                half edge = fresnel * _EdgeIntensity * pulse;
                half ripple = 0.0h;
                half3 surfaceDirection = normalize(input.directionOS);
                [unroll]
                for (int rippleIndex = 0; rippleIndex < MAX_RIPPLE_HITS; rippleIndex++)
                {
                    if (rippleIndex >= (int)_RippleHitCount)
                    {
                        break;
                    }

                    float4 hit = _RippleHits[rippleIndex];
                    half rippleFade = 1.0h - smoothstep(0.72h, 1.0h, hit.w);
                    half hitRipple = CalculateRipple(
                        surfaceDirection,
                        hit.xyz,
                        hit.w) * rippleFade;
                    ripple = max(ripple, hitRipple);
                }
                half3 color = _BaseColor.rgb;
                color += _EdgeColor.rgb * edge;
                color += _ScanColor.rgb * scan * (0.25h + fresnel * 0.75h);
                color += _EdgeColor.rgb * noise * _NoiseStrength * fresnel;
                color += _RippleColor.rgb * ripple * _RippleIntensity;

                half alpha = _BaseColor.a;
                alpha += _EdgeColor.a * edge;
                alpha += _ScanColor.a * scan;
                alpha += noise * _NoiseStrength * (0.2h + fresnel * 0.8h);
                alpha += _RippleColor.a * ripple;
                alpha = saturate(alpha * _Opacity);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
