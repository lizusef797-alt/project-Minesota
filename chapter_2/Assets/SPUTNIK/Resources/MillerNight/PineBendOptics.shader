Shader "Sputnik/Pine Bend night optics"
{
    Properties { _MainTex ("Optic", 2D) = "white" {} _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            CBUFFER_END
            struct V { float4 position:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct O { float4 position:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            O vert(V v) { O o; o.position=TransformObjectToHClip(v.position.xyz); o.uv=v.uv; o.color=v.color*_Color; return o; }
            half4 frag(O i):SV_Target { return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv)*i.color; }
            ENDHLSL
        }
    }
}
