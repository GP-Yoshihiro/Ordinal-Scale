// 視界に固定する HUD（プレイヤー HP。F4）専用。奥行きに関係なく最前面に描き、ライトの向きで暗くならないよう光を受けない。
// - ZTest Always：近づいた敵の体より手前に必ず出す（2026-12-05 実機確認で、左下の HUD が敵と重なって隠れた）。
// - HUD 内の重なり順は C# 側で renderQueue（Overlay = 4000 から）を部品ごとに変えて決める。
// - _TextMode = 1：TextMesh 用。フォントの画像は形（アルファ）だけを使い、色は頂点色（TextMesh.color）× _Color。
// Resources に置いてビルドへ確実に含める（BattleView が Resources.Load で読む）。
Shader "OrdinalScale/HudOverlay"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _TextMode ("Text Mode", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _TextMode;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                // 組み込みの形（立方体・円柱）は頂点色を持たないので、文字以外では頂点色を使わない
                if (_TextMode > 0.5)
                    return fixed4(i.color.rgb * _Color.rgb, i.color.a * _Color.a * tex.a);
                return tex * _Color;
            }
            ENDCG
        }
    }
}
