Shader "FishTank/TunnelShadow"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Footprint;
                float4 _Cast;
            CBUFFER_END
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 floorMm : TEXCOORD0;
            };
            Varyings Vert(float3 p : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(p);
                o.clip = TransformWorldToHClip(world);
                o.floorMm = world.xz;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // Soft projection of a box footprint swept along the light direction.
                float2 p = i.floorMm - _Footprint.xy;
                float2 halfSize = _Footprint.zw;
                float2 delta = _Cast.xy;
                float2 normal = normalize(float2(-delta.y, delta.x));
                float2 q = p - 0.5 * delta;
                float2 d = abs(q) - halfSize - 0.5 * abs(delta);
                float edge = max(max(d.x, d.y), abs(dot(q, normal)) - dot(halfSize, abs(normal)));
                float fade = saturate(dot(p, delta) / dot(delta, delta));
                float blur = 2 + 10 * fade;
                float cast = (1 - smoothstep(-blur, blur, edge)) * (0.68 - 0.38 * fade);
                float contact = 1 - smoothstep(0, 13, length(max(abs(p) - halfSize, 0)));
                return half4(0, 0, 0.002, max(contact * 0.92, cast));
            }
            ENDHLSL
        }
    }
}
