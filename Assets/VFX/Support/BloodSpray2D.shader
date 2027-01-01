Shader "Otok/Blood Spray 2D"
{
    Properties { _MainTex ("Spray mask", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vertex { float4 position:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Data { float4 position:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            sampler2D _MainTex;
            Data vert(Vertex v)
            {
                Data o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                half mask = tex2D(_MainTex,i.uv).r;
                half opacity = smoothstep(.015,.14,mask);
                half3 ink = lerp(half3(.09,.002,.006),half3(.62,.016,.018),smoothstep(.085,.42,mask));
                return half4(ink*i.color.rgb,opacity*i.color.a);
            }
            ENDHLSL
        }
    }
}