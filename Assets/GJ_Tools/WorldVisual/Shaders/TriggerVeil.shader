Shader "GunDemo/World/TriggerVeil"
{
    Properties
    {
        [HDR] _ColorDeep ("深橙", Color) = (1.65, 0.22, 0.01, 1)
        [HDR] _ColorMain ("金黄", Color) = (2.10, 0.85, 0.02, 1)
        [HDR] _ColorLight ("亮黄", Color) = (2.80, 1.55, 0.10, 1)
        [HDR] _ColorHot ("近白黄", Color) = (3.60, 3.05, 1.20, 1)
        [HDR] _ColorTint ("荧光黄绿（偏光）", Color) = (1.20, 2.50, 0.12, 1)
        _NoiseScale ("噪波缩放", Range(0.05, 12.0)) = 2.4
        _NoiseSpeed ("噪波速度", Range(-5.0, 5.0)) = 0.65
        _EdgePower ("边缘发光强度", Range(0.25, 8.0)) = 2.2
        _AlphaBottom ("底部透明度", Range(0.0, 1.0)) = 0.42
        _AlphaTop ("顶部透明度", Range(0.0, 1.0)) = 0.10
        _DistortAmount ("顶点扰动幅度", Range(0.0, 0.5)) = 0.055
        [PerRendererData] [HideInInspector] _WorldBottomY ("世界底边", Float) = 0
        [PerRendererData] [HideInInspector] _WorldHeight ("世界高度", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "TriggerVeil"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half noise : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ColorDeep;
                half4 _ColorMain;
                half4 _ColorLight;
                half4 _ColorHot;
                half4 _ColorTint;
                float _NoiseScale;
                float _NoiseSpeed;
                float _EdgePower;
                float _AlphaBottom;
                float _AlphaTop;
                float _DistortAmount;
                float _WorldBottomY;
                float _WorldHeight;
            CBUFFER_END

            float Hash31(float3 value)
            {
                value = frac(value * 0.1031);
                value += dot(value, value.yzx + 33.33);
                return frac((value.x + value.y) * value.z);
            }

            float ValueNoise(float3 value)
            {
                float3 cell = floor(value);
                float3 blend = frac(value);
                blend = blend * blend * (3.0 - 2.0 * blend);

                float n000 = Hash31(cell + float3(0.0, 0.0, 0.0));
                float n100 = Hash31(cell + float3(1.0, 0.0, 0.0));
                float n010 = Hash31(cell + float3(0.0, 1.0, 0.0));
                float n110 = Hash31(cell + float3(1.0, 1.0, 0.0));
                float n001 = Hash31(cell + float3(0.0, 0.0, 1.0));
                float n101 = Hash31(cell + float3(1.0, 0.0, 1.0));
                float n011 = Hash31(cell + float3(0.0, 1.0, 1.0));
                float n111 = Hash31(cell + float3(1.0, 1.0, 1.0));

                float x00 = lerp(n000, n100, blend.x);
                float x10 = lerp(n010, n110, blend.x);
                float x01 = lerp(n001, n101, blend.x);
                float x11 = lerp(n011, n111, blend.x);
                float y0 = lerp(x00, x10, blend.y);
                float y1 = lerp(x01, x11, blend.y);
                return lerp(y0, y1, blend.z);
            }

            float LayeredNoise(float3 positionWS)
            {
                float timeOffset = _Time.y * _NoiseSpeed;
                float3 samplePosition = positionWS * _NoiseScale;
                samplePosition += float3(timeOffset * 0.37, timeOffset, -timeOffset * 0.23);
                float broad = ValueNoise(samplePosition);
                float detail = ValueNoise(samplePosition * 2.17 + 9.31);
                return saturate(broad * 0.68 + detail * 0.32);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float noise = LayeredNoise(positionWS);

                positionWS += normalWS * ((noise * 2.0 - 1.0) * _DistortAmount);

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.noise = noise;
                return output;
            }

            half4 Frag(Varyings input, half facing : VFACE) : SV_Target
            {
                float height01 = saturate(
                    (input.positionWS.y - _WorldBottomY) / max(_WorldHeight, 0.001));
                float3 animatedSample = input.positionWS * (_NoiseScale * 0.63);
                animatedSample.y += _Time.y * _NoiseSpeed * 0.78;
                float noise = saturate(input.noise * 0.58 + LayeredNoise(animatedSample) * 0.42);

                half3 color = lerp(
                    _ColorDeep.rgb,
                    _ColorMain.rgb,
                    smoothstep(0.08, 0.36, noise));
                color = lerp(
                    color,
                    _ColorLight.rgb,
                    smoothstep(0.34, 0.70, noise));
                color = lerp(
                    color,
                    _ColorHot.rgb,
                    smoothstep(0.76, 0.96, noise));
                color *= lerp(0.72, 1.12, height01);

                float tintBand = smoothstep(0.46, 0.58, noise) *
                    (1.0 - smoothstep(0.66, 0.82, noise));
                float tintPulse = 0.35 + 0.65 *
                    (0.5 + 0.5 * sin(input.positionWS.y * 3.1 + _Time.y * _NoiseSpeed));
                color = lerp(color, _ColorTint.rgb, saturate(tintBand * tintPulse * 0.52));

                half3 normalWS = normalize(input.normalWS) * (facing >= 0.0 ? 1.0 : -1.0);
                half3 viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float fresnel = pow(
                    1.0 - saturate(abs(dot(normalWS, viewDirectionWS))),
                    max(0.05, _EdgePower));
                color += _ColorHot.rgb * fresnel * 0.65;

                float baseAlpha = lerp(_AlphaBottom, _AlphaTop, height01);
                float brokenAlpha = lerp(0.48, 1.0, noise);
                float alpha = saturate(baseAlpha * brokenAlpha + fresnel * 0.16);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
