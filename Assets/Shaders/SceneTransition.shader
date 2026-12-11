Shader "UI/CircleWipe"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Fill Color", Color) = (0, 0, 0, 1)
        _Radius ("Circle Radius", Range(-0.1, 1.5)) = 1.4
        _Smoothness ("Edge Smoothness", Range(0.001, 0.1)) = 0.015
        _Center ("Center (UV)", Vector) = (0.5, 0.5, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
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
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            fixed4 _Color;
            float _Radius;
            float _Smoothness;
            float4 _Center;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Коригуємо пропорції екрана, щоб коло не перетворювалося на овал
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 offset = i.uv - _Center.xy;

                if (aspect >= 1.0)
                    offset.x *= aspect;
                else
                    offset.y /= aspect;

                float dist = length(offset);
                float alpha = smoothstep(_Radius - _Smoothness, _Radius + _Smoothness, dist);

                fixed4 col = i.color;
                col.a *= alpha;
                return col;
            }
            ENDCG
        }
    }
}