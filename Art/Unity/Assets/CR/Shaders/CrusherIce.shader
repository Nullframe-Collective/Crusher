Shader "Crusher/Ice"
{
    Properties
    {
        _Color ("Color", Color) = (0.55, 0.8, 1, 0.55)
        _Rim ("Rim", Color) = (0.9, 0.97, 1, 1)
        _Noise ("Noise", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Noise;
            float4 _Color;
            float4 _Rim;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 world : TEXCOORD1; float3 local : TEXCOORD2; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.local = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                float facing = saturate(dot(n, view));
                float fresnel = pow(1 - facing, 2.2);
                float3 sun = normalize(float3(0.35, 0.85, 0.4));
                float3 mid = normalize(sun + view);
                float spec = pow(saturate(dot(n, mid)), 60) * 1.6;
                float cloud = tex2D(_Noise, i.local.xz * 0.9 + i.local.y * 0.35).r;
                float height = saturate(i.local.y);
                float3 deep = _Color.rgb * (0.55 + 0.45 * saturate(dot(n, sun) * 0.5 + 0.5));
                float3 color = lerp(deep, _Rim.rgb, saturate(fresnel * 0.9 + cloud * 0.25 + height * 0.15)) + spec;
                float alpha = saturate(_Color.a * (0.65 + 0.35 * cloud) + fresnel * 0.45 + spec);
                return fixed4(color, alpha * _Rim.a);
            }
            ENDCG
        }
    }
}
