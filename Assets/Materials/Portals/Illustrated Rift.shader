Shader "GravityRoguelike/Illustrated Rift"
{
    Properties
    {
        [PerRendererData] _MainTex ("Portal artwork", 2D) = "white" {}
        [HideInInspector] _GateTime ("Local time", Float) = 0
        [HideInInspector] _Motion ("Motion", Float) = 1
        [HideInInspector] _Proximity ("Player proximity", Float) = 0
        [HideInInspector] _ShadowScatter ("Shadowed rim", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
            struct Vertex { float3 pos:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half2 lightUV:TEXCOORD1; half4 color:COLOR; };
            sampler2D _MainTex;
            float _GateTime,_Motion,_Proximity,_ShadowScatter;
            Pixel vert(Vertex v)
            {
                Pixel o;
                o.pos=TransformObjectToHClip(v.pos);
                o.uv=v.uv;
                o.lightUV=ComputeScreenPos(o.pos/o.pos.w).xy;
                o.color=v.color*unity_SpriteColor;
                return o;
            }
            half4 frag(Pixel i):SV_Target
            {
                float2 uv=i.uv;
                float tips=smoothstep(.22,.48,abs(uv.y-.5));
                uv.x+=.006*tips*_Motion*sin(uv.y*13+_GateTime*.75);
                half4 art=tex2D(_MainTex,uv)*i.color;
                SurfaceData2D surface;
                InputData2D lighting;
                InitializeSurfaceData(art.rgb,art.a,surface);
                InitializeInputData(uv,i.lightUV,lighting);
                half3 lit=CombinedShapeLightShared(surface,lighting).rgb;
                float arc=smoothstep(.35,.8,(1-uv.x)*.55+uv.y*.45);
                half3 color=lerp(art.rgb,lit,.38);
                color*=lerp(1,lerp(.83,1.08,arc),_ShadowScatter)+arc*.28*_Proximity;
                return half4(color,art.a);
            }
            ENDHLSL
        }
    }
}
