Shader "FishTank/Istanbul/Sunset"
{
    Properties
    {
        _Tray("Tea tray center and inverse scale", Vector) = (0,0,0,0)
        _Tint("Linear albedo", Vector) = (1,1,1,1)
        _Light("Gloss, wood, glow, fill", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _SKY
            #include "Balcony.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint, _Light, _Tray;
            CBUFFER_END

            half4 Frag(Varyings i) : SV_Target
            {
                #if defined(_SKY)
                float2 uv=i.local.xz*float2(9,12);
                float h=smoothstep(-.9,5.8,uv.y);
                float3 sky=lerp(float3(1,.51,.29),float3(.127,.23,.48),h);
                float2 p=uv*float2(.49,3.9);
                float clouds=.53*noise2(p)+.3*noise2(p*2.3)+.17*noise2(p*5.4);
                sky=lerp(sky,float3(1,.76,.61),smoothstep(.44,.83,clouds)*.54);
                sky+=float3(.28,.25,.15)*exp(-.17*length(uv-float2(-6.7,.2)));
                return half4(sky,1);
                #else
                float3 n=normalize(i.normal);
                float3 v=normalize(_WorldSpaceCameraPos-i.world);
                n=faceforward(n,-v,n);
                float3 l=normalize(float3(.65,.95,-.48));
                float3 color=_Tint.rgb;
                if (_Light.y>0)
                    color*=.84+.31*noise2(i.local.xy*float2(84,5));
                float3 diffuse=float3(.48,.49,.61)+.17*n.y+
                    float3(.65,.41,.21)*saturate(dot(l,n));
                float rim=pow(1-saturate(dot(n,v)),4);
                float spec=pow(saturate(dot(n,normalize(l+v))),48);
                float3 lit=color*(diffuse+_Light.w);
                lit+=_Light.x*(spec*1.6+rim*.44+.38*pow(saturate(reflect(-v,n).y),6))*float3(1,.81,.63);
                lit+=color*.14*rim;
                if (_Tray.w>0)
                {
                    float2 p=(i.world.xz-_Tray.xy)*_Tray.z;
                    lit*=.82+.23*noise2(float2(.028*p.x,.75*p.y+.5*sin(.1*p.x)));
                    if (n.y>.9)
                    {
                        float d=length(p);
                        lit*=.36+.64*smoothstep(35,48,d);
                        lit*=.54+.46*smoothstep(15,31,length((p-float2(-22,-22))*float2(.85,1)));
                        lit*=.72+.28*smoothstep(0,1.1,abs(d-56));
                    }
                }
                else if (_Light.y>0 && abs(i.local.z)<.022)
                {
                    // Soft contact and cast shadow from the saucer and glass.
                    float2 xy=i.local.xy;
                    lit*=.48+.52*smoothstep(.26,.45,length(xy));
                    lit*=.5+.5*smoothstep(.14,.24,length((xy-float2(.19,-.26))*float2(1,.56)));
                }
                if (_Light.w<0)
                    lit *= float3(.76,.52,.47) * (.53+.85*saturate(i.local.z));
                if (i.world.z<230 && _Light.w>0)
                {
                    // Contact at the glass foot fades before the painted rings.
                    float radius=length(i.local.xy);
                    lit*=.44+.56*smoothstep(.12,.33,radius);
                    lit*=.34+.66*smoothstep(.155,.205,radius);
                }
                lit=lerp(lit,float3(.33,.28,.43),smoothstep(1150,3600,i.world.z)*.32);
                if (_Light.z>=3) lit=float3(1,.955,.82);
                else if (_Light.z>=2) lit=float3(1,.71,.37);
                else if (_Light.z>=1) lit=float3(1,.86,.53);
                return half4(lit,1);
                #endif
            }
            ENDHLSL
        }
    }
}
