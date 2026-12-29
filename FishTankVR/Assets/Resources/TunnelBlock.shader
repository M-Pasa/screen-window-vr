Shader "FishTank/TunnelBlock"
{
    Properties
    {
        _BaseColor ("Block color", Color) = (1,1,1,1)
        _Size ("Dimensions in mm", Vector) = (1,1,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Size, _BaseColor;
            CBUFFER_END
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Varyings Vert(float3 p : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(p);
                o.local = p;
                o.normal = normal;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Unit cube, fixed in tunnel coordinates. Round only the shading
                // normals at the edges so the measured silhouette stays exact.
                float3 gap = max(0, 0.5 - abs(i.local)) * _Size.xyz;
                float radius = min(3.2, 0.045 * min(_Size.x, _Size.z) + 0.7);
                float3 rim = saturate(1 - gap / radius) * (1 - abs(i.normal));
                float3 n = normalize(i.normal + sign(i.local) * rim);
                float3 key = normalize(float3(-0.36, 0.86, -0.75));
                half light = 0.24h + 1.02h * saturate(dot(n, key));
                // A little blue fill on the shadow side and a brighter top.
                half3 tint = half3(0.97, 0.99, 1.10);
                half3 color = _BaseColor.rgb * light * tint;
                color *= 0.82 + 0.22 * (i.local.y + 0.5);
                color += 0.14 * saturate(n.y) + 0.16 * saturate(dot(rim, rim)) * saturate(dot(n, key));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
