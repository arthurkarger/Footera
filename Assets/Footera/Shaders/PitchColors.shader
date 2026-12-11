Shader "Footera/Pitch Colors"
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

            struct Attributes { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                half3 normal = TransformObjectToWorldNormal(input.normalOS);
                half light = 0.68h + 0.32h * saturate(dot(normal, half3(-0.33h, 0.85h, -0.40h)));
                output.color = input.color.rgb * light;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(input.color, 1); }
            ENDHLSL
        }
    }
}
