Shader "Sputnik/Miller deer in headlights"
{
    Properties
    {
        _BaseMap ("Coat", 2D) = "white" {}
        _Tint ("Pigment", Color) = (1,1,1,1)
        _LampOrigin ("Headlamp centre", Vector) = (0,0,0,0)
        _LampForward ("Headlamp direction", Vector) = (0,0,1,0)
        _Verge ("Verge rim", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _Tint, _LampOrigin, _LampForward;
                float _Verge;
            CBUFFER_END
            struct V {float4 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0;};
            struct O {float4 position:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; float2 uv:TEXCOORD2;};
            O vert(V i) {O o; o.world=TransformObjectToWorld(i.position.xyz); o.position=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normal); o.uv=TRANSFORM_TEX(i.uv,_BaseMap); return o;}
            half4 frag(O i):SV_Target
            {
                float3 ray=i.world-_LampOrigin.xyz;
                float d=max(length(ray),0.01); ray/=d;
                half3 n=normalize(i.normal);
                half cone=smoothstep(.86,.985,dot(ray,normalize(_LampForward.xyz)));
                half beam=cone*(1-smoothstep(26,53,d));
                half wrap=saturate(dot(n,-ray)*.63+.37);
                half edge=pow(1-saturate(dot(n,normalize(_WorldSpaceCameraPos-i.world))),2.3);
                half3 pigment=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_Tint.rgb;
                // Bound the near-field response while preserving the photographed coat and horn detail.
                half3 lit=pigment*(half3(.033,.039,.056)+beam*(.28+1.15*wrap)*half3(1,.86,.65));
                lit += _Verge*half3(.046,.060,.077)*(.21+.79*edge);
                return half4(lit/(1+.95*lit),1);
            }
            ENDHLSL
        }
    }
}
