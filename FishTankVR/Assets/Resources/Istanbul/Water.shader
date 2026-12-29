Shader "FishTank/Istanbul/Water"
{
    Properties { _Seconds("World time", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex WaterVert
            #pragma fragment Frag
            #pragma multi_compile_local _ _GLASS
            #include "Balcony.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Seconds;
            CBUFFER_END
            Varyings WaterVert(float3 p:POSITION, float3 n:NORMAL)
            {
                #if !defined(_GLASS)
                // Fold the near edge down behind the railing, hiding the end of
                // the reflection geometry from elevated eyes on small displays.
                float edge=saturate((5-p.y)/2.9);
                p.y+=1.35*edge;
                p.z-=4*edge*edge;
                #endif
                return Vert(p,n);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                #if defined(_GLASS)
                float3 v=normalize(_WorldSpaceCameraPos-i.world);
                float3 n=normalize(i.normal);
                float edge=pow(1-saturate(dot(v,n)),4);
                float glint=pow(saturate(dot(n,normalize(float3(.64,.27,-.71)))),45);
                // The thick foot below the tea refracts the amber liquid and
                // catches a narrow reflection along its rounded lower edge.
                float z=i.local.z;
                float foot=1-smoothstep(.108,.134,z);
                float reflection=1-smoothstep(.002,.009,abs(z-.081));
                float3 crystal=lerp(float3(.78,.87,1),float3(.29,.102,.046),foot);
                crystal+=foot*(reflection*.49+edge*.35)*float3(1,.84,.68);
                return half4(crystal,saturate(.008+edge*.50+glint*.42+foot*.68));
                #else
                float2 p=i.local.xy*float2(72,33);
                float t=_Seconds*.65;
                float w=noise2(p+float2(t,-t))-.5;
                float r=noise2(p*2.35+float2(-t,t*1.7))-.5;
                float wave=w+.58*r;
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                float3 mirror=SampleSceneColor(saturate(uv+float2(wave*.011,r*.014)));
                float3 sea=lerp(float3(.018,.068,.135),float3(.49,.29,.18),saturate(.38+wave*.73));
                float3 color=lerp(sea,mirror*float3(.69,.76,.89),.57);
                float2 sunDelta=float2(-12*i.local.x+.886-.1636*(i.local.y+8.25),i.local.y);
                float glitter=saturate(1-abs(sunDelta.x)/(.23+.045*sunDelta.y));
                color+=float3(1,.81,.36)*glitter*glitter*smoothstep(.24,.48,wave);
                color+=wave*.068;
                color+=float3(.25,.19,.12)*smoothstep(.35,.6,wave);
                return half4(max(0,color),.95);
                #endif
            }
            ENDHLSL
        }
    }
}
