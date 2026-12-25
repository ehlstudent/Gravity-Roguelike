Shader "GravityRoguelike/Horizon Disc"
{
    Properties
    {
        [PerRendererData] _MainTex ("Disc artwork", 2D) = "white" {}
        _DiscTint ("Disc tint", Color) = (.52,.68,1,1)
        _Depth ("Proximity", Range(0,1)) = 0
        _Phase ("Orbital phase", Float) = 0
        _Lensing ("Lens distortion", Range(0,.05)) = .025
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            struct Vertex { float3 pos:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Pixel vert(Vertex v)
            {
                Pixel o; o.pos=TransformObjectToHClip(v.pos); o.uv=v.uv; o.color=v.color*unity_SpriteColor;
                return o;
            }
            sampler2D _MainTex;
            half4 _DiscTint;
            float _Depth,_Phase,_Lensing;
            half4 frag(Pixel i):SV_Target
            {
                float2 p=i.uv-float2(.49,.49);
                float r=length(p);
                float ring=1-smoothstep(.002,.032,abs(r-.214));
                float2 axis=p/max(.001,r);
                half4 art=tex2D(_MainTex,i.uv+axis*(_Lensing*_Depth*ring));
                float orbit=.82+.18*cos(3*atan2(p.y,p.x+.00001)-_Phase);
                float light=max(art.r,max(art.g,art.b))*orbit;
                float core=1-smoothstep(.133,lerp(.167,.144,_Depth),r);
                half3 rgb=lerp(_DiscTint.rgb*saturate(light+.09*ring*_Depth),half3(.035,.024,.05)*(1-_Depth),core);
                return half4(saturate(rgb)*i.color.rgb,max(core,max(art.a,ring*.13*_Depth))*i.color.a);
            }
            ENDHLSL
        }
    }
}
