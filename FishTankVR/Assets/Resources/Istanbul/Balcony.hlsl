#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 world : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;
};
Varyings Vert(float3 p:POSITION, float3 n:NORMAL)
{
    Varyings o;
    o.world = TransformObjectToWorld(p);
    o.positionCS = TransformWorldToHClip(o.world);
    o.normal = TransformObjectToWorldNormal(n);
    o.local = p;
    return o;
}
float hash21(float2 p)
{
    float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
}
float noise2(float2 p)
{
    float2 i=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),
                lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);
}
