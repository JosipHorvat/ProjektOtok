Shader "Otok/Blood Stain 2D"
{
    Properties
    {
        _ErosionTexture ("Stain", 2D) = "black" {}
        _Ink ("Blood", Color) = (.82,.055,.035,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            // The first custom particle channel contains the original dissolve curve.
            struct Vertex { float4 position:POSITION; float4 uv:TEXCOORD0; half4 color:COLOR; };
            struct Data { float4 position:SV_POSITION; float3 uv:TEXCOORD0; half4 color:COLOR; };
            sampler2D _ErosionTexture;
            half4 _Ink;
            Data vert(Vertex v)
            {
                Data o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv.xyz;
                o.color = v.color;
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                half mask = tex2D(_ErosionTexture,i.uv.xy).r;
                half dissolve = saturate(i.uv.z);
                half edge = .008 + dissolve * dissolve * .75;
                half alpha = smoothstep(edge,edge + .048,mask) * (1 - smoothstep(.78,1,dissolve));
                half3 ink = lerp(half3(.048,.001,.004),_Ink.rgb,smoothstep(edge,edge+.28,mask));
                return half4(ink,alpha*i.color.a*_Ink.a);
            }
            ENDHLSL
        }
    }
}