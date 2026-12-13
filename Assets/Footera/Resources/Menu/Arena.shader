Shader "Footera/Menu Arena"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Subject, _Leather, _Stand, _Footprints;
            CBUFFER_END
            struct InData { float3 pos : POSITION; float2 kind : TEXCOORD0; };
            struct OutData { float4 pos : SV_POSITION; float3 ground : TEXCOORD0; float4 screen : TEXCOORD1; };

            OutData Vert(InData v)
            {
                OutData o;
                o.pos=TransformObjectToHClip(v.pos);
                if(v.kind.x>.5)
                    o.pos=float4(v.pos.x,v.pos.y*_ProjectionParams.x,UNITY_RAW_FAR_CLIP_VALUE,1);
                o.screen=ComputeScreenPos(o.pos);
                o.ground=float3(v.pos.xz,v.kind.x);
                return o;
            }

            half Pool(float2 delta,float sharpness)
            {
                half a=saturate(1.0-dot(delta,delta)*sharpness);
                return a*a;
            }

            half4 Frag(OutData i) : SV_Target
            {
                float2 uv=i.screen.xy/i.screen.w;
                half3 rgb;
                // Procedural dark studio backdrop; no static image or texture.
                if(i.ground.z>.5)
                {
                    float2 halo=uv-float2(.76,.52);
                    half glow=Pool(halo*float2(1.25,1),2.5);
                    rgb=lerp(half3(.012h,.018h,.03h),half3(.045h,.062h,.085h),glow);
                }
                else
                {
                    float2 p=i.ground.xy;
                    float2 body=p-_Subject.xy;
                    float2 ball=p-_Leather.xy;
                    // Subtle procedural mowing pattern, without sampling the old photo.
                    half grain=.075h+.025h*cos(p.x*1.57);
                    half spot=Pool(body*float2(.85,1),.045);
                    half shadow=.46h*Pool(body+float2(.18,.26),1.15);
                    shadow+=.58h*Pool(ball,13.0/max(.72,_Leather.z*2)) / max(1.0,_Leather.z*2.5);
                    shadow+=.72h*(Pool(p-_Footprints.xy,14)*_Stand.z+Pool(p-_Footprints.zw,14)*_Stand.w);
                    float2 stripeDelta=p-float2(7.3,-3);
                    half paint=saturate(1.18-abs(dot(stripeDelta,stripeDelta)-87.4)*.83);
                    half3 turf=half3(.063h,.146h,.147h)+grain*half3(.56h,.69h,.69h)+paint*.32h;
                    rgb=turf*(.16h+.84h*spot)*(1.0h-saturate(shadow));
                }
                half reveal=smoothstep(.23h,.69h,uv.x);
                rgb=lerp(half3(.009h,.013h,.022h),rgb,.075h+.925h*reveal);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb*=half3(.58h,.62h,.67h);
                #endif
                return half4(rgb,1);
            }
            ENDHLSL
        }
    }
}
