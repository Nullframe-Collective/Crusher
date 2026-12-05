Shader "Crusher/Glow"
{
    Properties
    {
        _MainTex ("Base", 2D) = "white" {}
        _Noise ("Noise", 2D) = "gray" {}
        _Color ("Tint", Color) = (1, 0.2, 0.1, 1)
        _Edge ("Edge", Color) = (1, 0.8, 0.6, 1)
        _Tint ("Tint Amount", Range(0, 1)) = 0.75
        _Detail ("Detail", Range(0, 1)) = 0.35
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.2
        _RimBoost ("Rim Boost", Range(0, 4)) = 1.2
        _Flow ("Flow", Range(0, 4)) = 0.6
        _FlowAmount ("Flow Amount", Range(0, 1)) = 0.25
        _Pulse ("Pulse", Range(0, 10)) = 3
        _Bright ("Brightness", Range(0, 4)) = 1.2
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _Noise;
            float4 _Color;
            float4 _Edge;
            float _Tint;
            float _Detail;
            float _RimPower;
            float _RimBoost;
            float _Flow;
            float _FlowAmount;
            float _Pulse;
            float _Bright;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 normal : TEXCOORD1; float3 view : TEXCOORD2; float3 world : TEXCOORD3; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.world = world;
                o.view = _WorldSpaceCameraPos - world;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 base = tex2D(_MainTex, i.uv).rgb;
                float luma = dot(base, float3(0.3, 0.59, 0.11));
                float3 n = normalize(i.normal);
                float3 v = normalize(i.view);
                float rim = pow(1 - saturate(abs(dot(n, v))), _RimPower);
                float t = _Time.y;
                float2 flowUv = i.world.xy * 0.9 + i.world.zx * 0.6 + float2(t * _Flow * 0.21, t * _Flow * 0.13);
                float flow = tex2D(_Noise, flowUv).r;
                float pulse = 0.88 + 0.12 * sin(t * _Pulse);
                float3 tinted = _Color.rgb * lerp(1, 0.55 + luma * 1.1, _Detail);
                float3 col = lerp(base, tinted, _Tint);
                col += _Edge.rgb * rim * _RimBoost;
                col += _Edge.rgb * (flow - 0.5) * 2 * _FlowAmount;
                return fixed4(col * _Bright * pulse, 1);
            }
            ENDCG
        }
    }
}
