Shader "Footera/Menu Light"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct InData { float3 pos : POSITION; half3 normal : NORMAL; half4 color : COLOR; };
            struct OutData { float4 pos : SV_POSITION; half3 tint : TEXCOORD0; };

            OutData Vert(InData v)
            {
                OutData o;
                float3 p=TransformObjectToWorld(v.pos);
                o.pos=TransformWorldToHClip(p);
                half3 normal=TransformObjectToWorldNormal(v.normal);
                half3 eye=GetWorldSpaceNormalizeViewDir(p);
                half key=saturate(dot(normal,half3(.46h,.72h,.52h)));
                half back=saturate(dot(normal,half3(-.54h,.48h,-.69h)));
                half edge=1.0h-saturate(dot(normal,eye));
                half3 diffuse=half3(.38h,.41h,.48h)+key*half3(.82h,.79h,.75h)+.21h*saturate(dot(normal,eye));
                half3 rim=(.05h+edge*edge*.62h)*back*half3(.51h,.74h,1.0h);
                o.tint=(v.color.rgb*diffuse+rim)*(.72h+.28h*saturate(p.y*2.8));
                return o;
            }
            half4 Frag(OutData i) : SV_Target
            {
                // A shot towards the lens must not obscure the controls.
                half fade=smoothstep(.34h,.56h,i.pos.x/_ScaledScreenParams.x);
                return half4(lerp(half3(.009h,.013h,.022h),i.tint,fade),1);
            }
            ENDHLSL
        }
    }
}
