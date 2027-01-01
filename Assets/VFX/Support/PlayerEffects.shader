Shader "Otok/Player Effects"
{
    Properties { _MainTex ("Mask", 2D) = "white" {} }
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
                half mask = tex2D(_MainTex,i.uv).a;
                return half4(i.color.rgb,i.color.a*mask);
            }
            ENDHLSL
        }
    }
}