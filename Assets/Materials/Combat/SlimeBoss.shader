Shader "Gravity Roguelike/Slime Boss"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Void ("Void", Color) = (.075,.035,.15,1)
        _Rim ("Violet rim", Color) = (.42,.24,.8,1)
        _Ember ("Ember", Color) = (.98,.38,.16,1)
        _Telegraph ("Windup", Range(0,1)) = 0
        _Enrage ("Enrage", Range(0,1)) = 0
        _Exhausted ("Exhausted", Range(0,1)) = 0
        _Dissolve ("Dissolve", Range(0,1)) = 0
        _Still ("Static light", Float) = 0
        _Cue ("Warning shape", Float) = 0
        _Cold ("Inhale tint", Float) = 0
        _Aura ("Shadow mote", Float) = 0
        _FlashAmount ("Hit flash", Range(0,1)) = 0
        _FlashColor ("Hit color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; fixed4 color : COLOR; };
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Void, _Rim, _Ember, _FlashColor;
            float _Telegraph, _Enrage, _Exhausted, _Dissolve, _Still, _FlashAmount, _Aura, _Cue, _Cold;
            Output vert(Input v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xy;
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                if (_Cue > .5)
                {
                    float clock = _Time.y*(1-_Still);
                    float2 p = i.uv*2-1;
                    if (_Cue < 1.5)
                    {
                        float edge = smoothstep(.78,.93,abs(p.y));
                        float cap = smoothstep(.94,.98,i.uv.x);
                        float flow = .5+.5*cos(i.uv.x*18-clock*3);
                        return fixed4(1,.22+.38*max(edge,cap),.10,.14+.12*flow+.50*max(edge,cap));
                    }
                    if (_Cue < 2.5)
                    {
                        float radius = length(p);
                        float ring = 1-smoothstep(.004,.023,abs(radius-.97));
                        float spokes = pow(abs(cos(atan2(p.y,p.x)*6)),40);
                        float streak = spokes*smoothstep(.15,.55,radius)*(1-smoothstep(.83,.96,radius))
                            *(.5+.5*cos(radius*20+clock*4));
                        return fixed4(.78,.64,1,.47*ring+.32*streak);
                    }
                    float diamond = abs(p.x)+abs(p.y);
                    float split = abs(p.x-.20*sign(p.y));
                    return fixed4(1,.83,.44,(1-smoothstep(.85,.97,diamond))*smoothstep(.06,.16,split));
                }
                if (_Aura > .5)
                    return fixed4(_Rim.rgb, saturate(1 - length(i.uv-.5)*2) * i.color.a * .27);
                fixed4 src = tex2D(_MainTex,i.uv);
                float2 d = _MainTex_TexelSize.xy;
                float ring = max(max(tex2D(_MainTex,i.uv+float2(d.x,0)).a,tex2D(_MainTex,i.uv-float2(d.x,0)).a),
                                 max(tex2D(_MainTex,i.uv+float2(0,d.y)).a,tex2D(_MainTex,i.uv-float2(0,d.y)).a));
                float2 pixel = floor(i.local*16);
                float grain = frac(sin(dot(pixel,float2(12.99,43.72))) * 43758.5);
                float phase = _Time.y * lerp(2,4.2,_Enrage) * (1-_Still);
                float swirl = .5+.5*sin(length(i.local)*7 + i.local.x*3 + phase);
                float seam = abs(sin(pixel.x*.45 + pixel.y*.62 + 1.8*sin(pixel.y*.41)));
                float cracks = (1-smoothstep(.04,.19,seam)) * (.32+.4*swirl+.28*_Telegraph);
                fixed3 light = lerp(_Rim.rgb,_Ember.rgb,saturate(_Enrage+_Telegraph));
                light = lerp(light,fixed3(.76,.67,1),_Cold);
                fixed3 body = src.rgb + _Void.rgb*(.6+swirl*.5);
                body = body*(1-.38*_Telegraph) + light*cracks;
                fixed3 weak = dot(body,fixed3(.21,.72,.07))*.7 + _Rim.rgb*cracks*.20;
                body = lerp(body,weak,_Exhausted);
                fixed3 rgb = lerp(light*.55,body,src.a);
                float alpha = max(src.a,ring*.64) * step(_Dissolve,grain) * (1-step(.999,_Dissolve));
                return fixed4(lerp(rgb,_FlashColor.rgb,_FlashAmount*.75),alpha) * i.color;
            }
            ENDCG
        }
    }
}

