Shader "GravityRoguelike/Fractured Gate"
{
    Properties
    {
        [PerRendererData] _MainTex ("Opening mask", 2D) = "white" {}
        _Noise ("Nebula", 2D) = "gray" {}
        _Flow ("Current", 2D) = "gray" {}
        _Fault ("Fault distortion", 2D) = "gray" {}
        _Primary ("Primary", Color) = (.18,.78,.9,1)
        _Secondary ("Secondary", Color) = (.37,.23,.7,1)
        _EdgeColor ("Rim and seams", Color) = (.62,.85,1,1)
        _OrbAxes ("Orb radii (XY), tilt in degrees (Z)", Vector) = (1,1,0,0)
        _Occulter ("Eclipse centre (XY) and radius (Z)", Vector) = (0,0,0,0)
        [Toggle] _ShadowScatter ("Shadowed rim scattering", Float) = 0
        _SwirlSpeed ("Swirl speed", Range(0,1)) = .18
        _SwirlStrength ("Swirl strength", Range(0,8)) = 4
        _NoiseScale ("Noise scale", Range(.25,5)) = 1.8
        _Glow ("Edge glow", Range(0,1)) = .42
        _PulseSpeed ("Rim pulse (Hz)", Range(0,1)) = .22
        _PulseAmount ("Rim pulse amount", Range(0,.15)) = .045
        _Darkness ("Center darkness", Range(0,1)) = .85
        _Fracture ("Fracture", Range(0,1)) = .5
        _CrackWidth ("Seam width", Range(.002,.08)) = .022
        _CrackGlow ("Seam glow", Range(0,1)) = .4
        _SectorOffset ("Rotation offsets (radians)", Vector) = (-.7,.5,1.3,-1.7)
        _SectorSpeed ("Sector speed multipliers", Vector) = (.7,1.15,.85,1.3)
        [Toggle] _Pixelate ("Pixelation", Float) = 1
        _PixelGrid ("Pixel grid (XY)", Vector) = (64,64,0,0)
        [HideInInspector] _Proximity ("Player proximity", Float) = 0
        [HideInInspector] _GateTime ("Local time", Float) = 0
        [HideInInspector] _Bias ("Gravity bias", Vector) = (0,0,0,0)
        [HideInInspector] _Motion ("Motion", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float2 lightingUV:TEXCOORD1; float4 color:COLOR; };
            Output vert(Input v)
            {
                Output o;
                o.vertex=TransformObjectToHClip(v.vertex.xyz);
                o.lightingUV=ComputeScreenPos(o.vertex/o.vertex.w).xy;
                o.uv=v.uv;
                o.color=v.color*unity_SpriteColor;
                return o;
            }
            sampler2D _MainTex,_Noise,_Flow,_Fault;
            float4 _Primary,_Secondary,_EdgeColor,_SectorOffset,_SectorSpeed,_PixelGrid,_Bias;
            float4 _OrbAxes,_Occulter;
            float _ShadowScatter;
            float _GateTime,_Motion,_Pixelate,_NoiseScale,_SwirlSpeed,_SwirlStrength,_Darkness;
            float _Fracture,_CrackWidth,_CrackGlow,_Glow,_PulseSpeed,_PulseAmount,_Proximity;

            // Partial spiral ribbons peel away from the surface, then thin into mist.
            float veilOpacity(float2 p, float radius, float cloud, float t)
            {
                float band=smoothstep(.86,1.02,radius)*(1-smoothstep(1.13,1.46,radius));
                float stretch=max(radius-.91,0);
                float twist=stretch*3.1+(cloud-.5)*.43+.09*sin(t*.48);
                float s,c;
                sincos(twist,s,c);
                float2 ray=mul(float2x2(c,-s,s,c),p)/max(radius,.001);
                float first=dot(ray,float2(-.8,.6));
                float second=dot(ray,float2(.67,-.742));
                float ribbons=smoothstep(.959,.996,first)+.67*smoothstep(.974,.999,second);
                float mist=.16*smoothstep(.48,.97,max(first,second));
                return band*(.72*ribbons+mist)*lerp(.42,1,smoothstep(.2,.8,cloud));
            }

            float4 frag(Output i):SV_Target
            {
                // The opening renderer has extra canvas around the original 64-pixel mask.
                float2 maskUV=(i.uv-.5)*1.375+.5;
                float alpha=tex2D(_MainTex,maskUV).a;
                float2 grid=max(_PixelGrid.xy,1);
                float2 uv=lerp(maskUV,(floor(maskUV*grid)+.5)/grid,_Pixelate);
                // The orb occupies 56 pixels of a square 64-pixel sprite.
                float tiltSin,tiltCos;
                sincos(radians(_OrbAxes.z),tiltSin,tiltCos);
                float2x2 tilt=float2x2(tiltCos,-tiltSin,tiltSin,tiltCos);
                float2 axes=clamp(_OrbAxes.xy,.1,1);
                float2 p=mul(transpose(tilt),(uv-.5)*(64.0/28.0))/axes;
                float radius=length(p);
                clip(1.47-radius);
                float2 fault=p+float2(.19*p.y,-.11*p.x)+(tex2D(_Fault,uv*2).rg-.5)*.24;
                // Offset fault lines and a short fork cut into the lip of the shell.
                fault+=float2(.24,-.31);
                float fork=abs(fault.x+.56*fault.y)+max(0,abs(fault.y-.36)-.36);
                float faultDistance=min(fork,min(abs(fault.x),abs(fault.y)));
                float fissure=1-smoothstep(_CrackWidth,_CrackWidth+.034,faultDistance);
                float crackStrength=lerp(.28,.92,_Fracture);
                float outerDistance=radius-1+fissure*.085*crackStrength;
                float innerDistance=_Occulter.z>0 ? _Occulter.z-distance(p,_Occulter.xy) : -2;
                float boundary=max(outerDistance,innerDistance);
                alpha*=1-smoothstep(-.024,.012,boundary);
                int sector=(fault.x>0?1:0)+(fault.y>0?2:0);
                float t=_GateTime*_SwirlSpeed;
                float angle=(1-radius)*_SwirlStrength+t*lerp(1,_SectorSpeed[sector],_Fracture)+_SectorOffset[sector]*_Fracture;
                float s,c; sincos(angle,s,c);
                float2 q=float2(c*p.x-s*p.y,s*p.x+c*p.y)*.5+_Bias.xy*(1-saturate(radius));
                float cloud=tex2D(_Noise,q*_NoiseScale+float2(.35,t*.035)).r;
                float bands=tex2D(_Flow,q*1.35+cloud*.16).r;
                float veil=veilOpacity(p,radius,cloud,t)*(1-smoothstep(-.04,.02,innerDistance));
                float coverage=alpha+(1-alpha)*veil;
                float3 col=lerp(_Secondary.rgb*.23,_Primary.rgb,smoothstep(.22,.96,cloud*.55+bands*.45));
                col*=lerp(1-_Darkness,1,smoothstep(.06,.68,radius));
                float rim=smoothstep(-.16,-.02,boundary)*lerp(.32,.89,bands);
                float3 normal=normalize(float3(mul(tilt,p/axes),sqrt(saturate(1-dot(p,p)))+.001));
                float3 key=normalize(float3(-.55,.62,.56));
                float diffuse=saturate(dot(normal,key));
                float glint=pow(saturate(dot(normal,normalize(key+float3(0,0,1)))),22);
                float fresnel=pow(1-saturate(normal.z),2);
                col*=lerp(.43,1.12,diffuse)*(1-.68*fissure*crackStrength);
                SurfaceData2D surface;
                InputData2D lighting;
                InitializeSurfaceData(col,coverage,surface);
                InitializeInputData(i.uv,i.lightingUV,lighting);
                col=lerp(col,CombinedShapeLightShared(surface,lighting).rgb,.67);
                float breath=1+_Motion*_PulseAmount*sin(_GateTime*6.28318*min(1,_PulseSpeed));
                float crackLip=1-smoothstep(.008,.035,abs(faultDistance-(_CrackWidth+.026)));
                col+=_EdgeColor.rgb*(crackLip*crackStrength*_CrackGlow + rim*_Glow*breath*(1+.55*_Proximity))*(.65+.35*cloud);
                col+=lerp(_EdgeColor.rgb,1,.32)*(.14*glint+.08*fresnel)*(1-fissure);
                if (_ShadowScatter > .5)
                {
                    // A grazing backlight catches a short arc. Three soft rays fan
                    // inward from that arc and pick up the existing cloudy surface.
                    const float2 arcDir=float2(-.8,.6);
                    float2 fromRim=p-.97*arcDir;
                    float depth=dot(fromRim,-arcDir);
                    float across=dot(fromRim,float2(.6,.8));
                    float width=.033+.13*saturate(depth);
                    float3 offsets=across-depth*float3(-.45,.02,.56);
                    float3 rays=exp2(-2*offsets*offsets/(width*width));
                    float fan=dot(rays,float3(.40,.64,.34))*smoothstep(-.08,.04,depth)
                              *(1-smoothstep(.04,.77,depth))*(.32+.68*cloud);
                    float arc=smoothstep(.48,.95,dot(p,arcDir));
                    float daylight=smoothstep(.01,.77,dot(normal,float3(mul(tilt,arcDir)*.96,-.28)));
                    col*=lerp(.24,.91,daylight);
                    col+=lerp(_Primary.rgb,_EdgeColor.rgb,.60)*
                         (fan+.68*arc*rim+.26*arc*crackLip)*(1+.25*_Proximity);
                }
                float3 veilColor=lerp(_Secondary.rgb,_Primary.rgb,.52+.40*bands);
                veilColor+=_EdgeColor.rgb*.24*bands;
                float3 composite=(col*alpha+veilColor*(1-alpha)*veil)/max(coverage,.0001);
                return float4(composite*i.color.rgb,coverage*i.color.a);
            }
            ENDHLSL
        }
    }
}
