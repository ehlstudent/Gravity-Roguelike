// Draws a sprite as a solid silhouette in _SolidColor (set per renderer with a MaterialPropertyBlock).
// Used by EmissiveOutline for outlines and sleeping-bat silhouettes. Unlit, so it shows in dark caves.
// Not driven by SpriteRenderer.color: in Unity 6 that colour no longer reaches custom shaders as vertex colour.
// Lives in a Resources folder so it is always included in builds.
Shader "Hidden/GravityRoguelike/SpriteSolid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _SolidColor ("Solid Color", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _SolidColor;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed alpha = tex2D(_MainTex, i.uv).a * _SolidColor.a;
                return fixed4(_SolidColor.rgb, alpha);
            }
            ENDCG
        }
    }
}
