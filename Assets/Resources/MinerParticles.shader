Shader "Otok/Miner particles"
{
    Properties
    {
        _Style ("Shape", Float) = 0
        _Seed ("Variation", Float) = 0
        _Born ("Impact time", Float) = 0
        _Edge ("Wall normal", Float) = 0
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
            float _Style, _Seed, _Edge, _Born;
            struct Input { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Output vert(Input v)
            {
                Output o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv * 2 - 1;
                o.color = v.color;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float2 p = i.uv;
                float r = length(p);
                half4 c = i.color;
                if (_Style > 8.5)
                {
                    float d = length(p + .13*sin(5*p.yx+_Seed)) + .07*cos(9*p.x+_Seed);
                    half3 meat = d > .68 ? half3(.055,.001,.005) : half3(.44,.008,.02);
                    if (d < .57 && p.y > .05) meat = half3(.62,.055,.063);
                    meat *= .82 + .23*sin(_Seed);
                    if (length(p-float2(.16,.29)) < .13) meat = half3(.96,.44,.28);
                    return half4(meat,1-smoothstep(.78,.93,d));
                }
                if (_Style > 7.5)
                {
                    float edge = abs(p.y);
                    c.a *= 1 - smoothstep(.5, 1, edge);
                    c.rgb *= .55 + .9 * smoothstep(.55, .9, edge);
                    return c;
                }
                if (_Style > 4.5)
                {
                    // A dense centre, satellite drops and vertical runs in tile space.
                    float a = atan2(p.y, p.x + .00001);
                    float uneven = .055*sin(7*a+_Seed) + .064*sin(13*a-_Seed) + .033*cos(31*a);
                    float d = r - .40 - uneven;
                    if (_Style > 6.5)
                    {
                        float rim = length(p*float2(1.09,.92)) - uneven;
                        float tear = length(p*float2(.7,2.4)) - uneven;
                        half3 color = rim < .34 || tear < .36 ? half3(.008,.001,.002) :
                            rim < .52 ? half3(.15,.002,.003) : half3(.43,.004,.009);
                        if (p.y < -.24 && rim < .48 && rim > .34) color.r = .72;
                        return half4(color, 1-smoothstep(.57,.84,rim));
                    }
                    float2 warp = float2(sin(9*p.y+_Seed), cos(p.x*11+_Seed))*.055;
                    warp += .025 * sin(24*p.yx + _Seed);
                    float2 q = p + warp;
                    d = length(q*float2(.98+.23*sin(_Seed),1.31+.25*cos(_Seed))) - .34 - uneven*.32;
                    d = min(d, length(q + float2(.23,-.085)) - .17);
                    d = min(d, length(q - float2(.26,.13)) - .125);
                    float2 cell = p * 7;
                    float2 id = floor(cell);
                    float hash = frac(sin(dot(id,float2(41.7,89.3)) + _Seed) * 1311.9);
                    float2 jitter = frac(hash * float2(7.5, 18.3)) * .65 + .16;
                    float dots = length(frac(cell) - jitter) - hash*hash*hash*.37;
                    d = min(d, dots*.165);
                    if (_Style < 5.5)
                    {
                        float x = p.x * 9 + .056*sin(18*p.y+_Seed);
                        float drip = frac(sin(floor(x)*25.13 + _Seed)*227.5);
                        float strand = abs(frac(x)-.5) - .049 - .052*drip;
                        float age = max(0, _Time.y - _Born);
                        float flow = smoothstep(.08,.92+drip*2.7,age);
                        float bottom = .15 + (.13 + .58*drip)*flow;
                        if (abs(p.x)<.26 && p.y<0)
                        {
                            if (p.y>-bottom) d = min(d, strand*.1);
                            d = min(d, length(float2((frac(x)-.5)*.11,p.y+bottom))-.017);
                        }
                    }
                    else d = min(d, length(q * float2(.62,1.28)) - .30 - .19*smoothstep(0,1.7,_Time.y-_Born) - uneven*.24);
                    float alpha = (1-smoothstep(-.008,.006,d))*(1-smoothstep(.85,1,r));
                    if (_Style > 5.5) alpha *= 1-smoothstep(.33,.4,p.y);
                    else alpha *= 1-smoothstep(.34,.37,p.x * _Edge);
                    half3 red = lerp(half3(.106,.002,.007), half3(.47,.005,.012), smoothstep(-.22,0,d));
                    if (d > -.018) red *= .54;
                    if (_Style > 5.5 && p.y>.16 && d<-.045) red.r += .18;
                    return half4(red,alpha*.94);
                }
                if (_Style < .5) // inked droplet
                {
                    p.x *= 1.45 + .58 * p.y;
                    r = length(p);
                    c.rgb *= r > .72 ? .32 : (p.y > .18 ? 1.25 : .85);
                }
                else if (_Style < 1.5) // angular metal fragment
                {
                    r = max(abs(p.y), abs(p.x + .26 * p.y) * 1.6 + .34 * abs(p.y));
                    c.rgb *= r > .77 ? .22 : (p.x > 0 ? 1.4 : .61);
                }
                else if (_Style < 2.5) // dust
                {
                    r *= 1 + .11 * sin(9*p.x) * cos(7*p.y);
                    c.a *= (1 - smoothstep(.16, 1, r)) * .7;
                }
                else if (_Style < 3.5) // amber spores with a luminous core
                {
                    c.a *= 1 - smoothstep(.28, 1, r);
                    c.rgb *= r < .32 ? 1.65 : .86;
                }
                else
                {
                    r = abs(p.x)*4 + abs(p.y);
                    c.rgb *= 1.6;
                }
                c.a *= 1 - smoothstep(.86, 1, r);
                return c;
            }
            ENDHLSL
        }
    }
}
