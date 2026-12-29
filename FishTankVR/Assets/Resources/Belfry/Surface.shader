Shader "FishTank/Belfry"
{
    Properties
    {
        _Tint("Linear albedo", Vector) = (1,1,1,1)
        _Surface("Metal, gloss, grain, emission", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint, _Surface;
                float4x4 _ToGallery;
                float _CutDepth;
            CBUFFER_END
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
                o.world=TransformObjectToWorld(p);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(n);
                o.local=p;
                return o;
            }
            float hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                            lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float falloff(float3 v) {return rcp(1+dot(v,v));}
            half4 Frag(Varyings i):SV_Target
            {
                // Y up, relative to the centre of the four dials in metres.
                if (_CutDepth > 0) clip(i.world.z - _CutDepth);
                float3 p=mul(_ToGallery,float4(i.world,1)).xyz;
                float3 n=normalize(i.normal);
                float3 eye=normalize(GetWorldSpaceViewDir(i.world));
                float3 r=reflect(-eye,n);
                float2 uv=i.local.xy+float2(.61,.37)*i.local.z;
                float grain=noise(uv*26)+.5*noise(uv*83)-.75;
                if (_Surface.z>0)
                {
                    float2 wood=float2(p.x+.42*p.y,p.z+.25*p.y);
                    grain=noise(wood*float2(93,3)+noise(wood*6)*1.6)-.5;
                }
                float3 base=_Tint.rgb*(1+grain*.31);
                if (_Surface.w>0)
                {
                    float dialR=length(float2(p.y,min(abs(p.x),abs(p.z))));
                    float shade=(.80+.12*noise(uv*2)+.08*grain)*(1-.28*smoothstep(1,2.4,dialR));
                    return half4(base*shade*_Surface.w,1);
                }
                float3 key=normalize(float3(-.77,.53,-.37));
                float3 rim=normalize(float3(.48,.57,.73));
                float3 warm=float3(1,.69,.37);
                float3 cool=float3(.42,.64,1);
                float3 diff=.075+warm*max(0,dot(n,key))*.57+cool*max(0,dot(n,rim))*.29;
                float3 wall=abs(p);
                float3 lantern=float3(max(wall.x,wall.z)-3.95,p.y,min(wall.x,wall.z)-3.46);
                diff+=warm*2.9*falloff(lantern*2.35);
                diff+=float3(.09,.14,.28)*saturate((p.y-3)*.7);
                float3 spec=warm*pow(saturate(dot(r,key)),24)*3.5+
                            cool*pow(saturate(dot(r,rim)),32)*2.2;
                // Broad reflected windows and narrow highlights from the gallery lamps.
                float strip=smoothstep(.78,.98,max(abs(r.x),abs(r.z)));
                float fresnel=pow(1-saturate(dot(n,eye)),4);
                float3 env=lerp(float3(.064,.034,.017),float3(.18,.23,.34),saturate(r.y*2+.4));
                env+=strip*float3(.84,.61,.29)+warm*pow(saturate(dot(r,normalize(float3(.44,.66,-.6)))),12)*2.1;
                float3 c=base*diff;
                float keyBand=smoothstep(.26,.58,r.y)*(1-smoothstep(.69,.83,r.y));
                env+=keyBand*warm*.91;
                c=lerp(c,base*(diff*.49+env+spec),_Surface.x);
                c+=_Surface.y*(spec*.17+fresnel*env*.34);
                float floorMask=1-smoothstep(-2.58,-2.23,p.y);
                float2 footprint=(p.xz-float2(-1.2,1.7))*float2(.76,.53);
                c*=1-.78*floorMask*saturate(1.45-dot(footprint,footprint));
                c*=1-.46*saturate((min(wall.x,wall.z)-3.32)*.86);
                float3 v=i.world-float3(156,-98,111);
                float edge=1-smoothstep(2.87,4.72,max(wall.x,wall.z));
                c*=.61+.39*edge;
                c*=1-.38*smoothstep(220,420,i.world.z)*(1-saturate(2*abs(p.y)));
                c+=warm*pow(saturate(dot(r,normalize(float3(.36,.21,-.91)))),21)*_Surface.x*base*1.35;
                c*=1-.51*exp(-.00014*dot(v.xy,v.xy))*smoothstep(120,215,i.world.z);
                c*=1-.46*saturate((p.y-1.8)*.72)*(1-saturate(_Surface.x));
                return half4(c/(.87+.61*c),1);
            }
            ENDHLSL
        }
    }
}
