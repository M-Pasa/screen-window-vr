Shader "Hidden/FishTank/WindowComposite"
{
    Properties
    {
        _MainTex ("Camera frame", 2D) = "black" {}
        _TunnelTex ("Tunnel render", 2D) = "black" {}
        _ForegroundTex ("Foreground render", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Paint
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _TunnelTex;
            sampler2D _ForegroundTex;
            float4x4 _CameraToTunnel;
            float _UsePortal;
            float _CornerColors;
            float _UseForeground;
            float _ChromaKey;
            float _GreenMarkerKey;
            int _MarkerMaskCount;
            float4 _MarkerMaskRects[8];

            // Only the camera image participates in the key. Relative dominance
            // keeps dim green usable, while the floor keeps near-black pixels.
            half GreenCoverage(half3 rgb)
            {
                half excess = rgb.g - max(rgb.r, rgb.b);
                return smoothstep(0.18h, 0.52h, excess / max(rgb.g, 0.075h))
                     * smoothstep(0.015h, 0.07h, rgb.g);
            }

            half4 Paint(v2f_img input) : SV_Target
            {
                // The borrowed camera image was uploaded top row first.
                float2 cameraUV = float2(input.uv.x, 1.0 - input.uv.y);
                half3 baseColor = tex2D(_MainTex, cameraUV).rgb;
                if (_UsePortal > 0.5)
                {
                    float3 portal = mul((float3x3)_CameraToTunnel, float3(cameraUV, 1.0));
                    if (portal.z > 0.00001)
                    {
                        float2 uv = portal.xy / portal.z;
                        if (all(uv >= 0.0) && all(uv <= 1.0))
                        {
                            if (_CornerColors > 0.5)
                            {
                                // TL red, TR green, BR blue, BL yellow.
                                if (uv.y < 0.5)
                                    baseColor = uv.x < 0.5 ? half3(1, 0, 0) : half3(0, 1, 0);
                                else
                                    baseColor = uv.x < 0.5 ? half3(1, 1, 0) : half3(0, 0, 1);
                            }
                            else
                            {
                                half3 world = tex2D(_TunnelTex, float2(uv.x, 1.0 - uv.y)).rgb;
                                if (_ChromaKey > 0.5)
                                {
                                    half keyAlpha = GreenCoverage(baseColor);
                                    for (int i = 0; i < _MarkerMaskCount; i++)
                                    {
                                        float4 rect = _MarkerMaskRects[i];
                                        if (uv.x >= rect.x && uv.x <= rect.z && uv.y >= rect.y && uv.y <= rect.w)
                                        {
                                            if (_GreenMarkerKey > 0.5)
                                            {
                                                half excess = baseColor.g - max(baseColor.r, baseColor.b);
                                                half darkGreenKey = smoothstep(0.06h, 0.22h, excess / max(baseColor.g, 0.008h))
                                                                  * smoothstep(0.003h, 0.012h, baseColor.g);
                                                keyAlpha = max(keyAlpha, darkGreenKey);
                                            }
                                            else
                                            {
                                                // Suppress achromatic black/white digital markers while preserving chromatic hands.
                                                half maxC = max(baseColor.r, max(baseColor.g, baseColor.b));
                                                half minC = min(baseColor.r, min(baseColor.g, baseColor.b));
                                                half chroma = maxC - minC;
                                                half sat = chroma / max(maxC, 0.05h);
                                                half warmSkin = smoothstep(0.05h, 0.11h, baseColor.r - min(baseColor.g, baseColor.b))
                                                              * smoothstep(0.14h, 0.24h, sat);
                                                half strongChroma = smoothstep(0.08h, 0.14h, chroma)
                                                                  * smoothstep(0.24h, 0.34h, sat);
                                                half isForegroundObject = max(warmSkin, strongChroma) * (1.0h - keyAlpha);
                                                keyAlpha = max(keyAlpha, 1.0h - isForegroundObject);
                                            }
                                            break;
                                        }
                                    }
                                    baseColor = lerp(baseColor, world, keyAlpha);
                                }
                                else
                                {
                                    baseColor = world;
                                }
                            }
                        }
                    }
                }
                if (_UseForeground > 0.5)
                {
                    half4 fg = tex2D(_ForegroundTex, input.uv);
                    // Blending glass into transparent black already weights its RGB by alpha.
                    baseColor = fg.rgb + baseColor * (1.0h - fg.a);
                }
                return half4(baseColor, 1.0);
            }
            ENDHLSL
        }
    }
}
