// Bath water: the caustic texture sampled twice, scrolling in different directions and scales,
// averaged, with a soft sparkle where both bright caustic lines cross. Unlit and animated on the GPU
// (no per-frame CPU work), 2 texture reads per pixel: cheap enough for phones.
Shader "DuckSmash/Water"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Caustics", 2D) = "white" {}
        _Speed ("Speed", Float) = 1
        _Sparkle ("Sparkle", Float) = 0.55
        _Contrast ("Caustic contrast (1 = full)", Float) = 1
        _Avg ("Average water colour", Color) = (0.45,0.7,0.95,1)
        _Shift ("Hue shift (rgb = target tint, a = amount)", Color) = (1,1,1,0)
        _Vig ("Edge shade (depth vignette)", Float) = 0.3
        _VigCol ("Edge shade colour", Color) = (0.05,0.16,0.42,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color; half4 _Shift; half4 _Avg; float _Speed, _Sparkle, _Contrast, _Vig; half4 _VigCol;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 uv0 : TEXCOORD1; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.texcoord, _MainTex); o.uv0 = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y * _Speed;
                fixed4 a = tex2D(_MainTex, i.uv + float2(0.012, 0.022) * t);
                fixed4 b = tex2D(_MainTex, i.uv * 1.31 + float2(-0.019, 0.011) * t + 0.37);
                fixed3 c = (a.rgb + b.rgb) * 0.5;
                c = lerp(_Avg.rgb, c, _Contrast);                    // softer caustic lines: easier on the eyes
                fixed s = saturate((a.g + b.g) - 1.52) * 4.0;       // both caustic lines bright -> glint
                c += s * s * _Sparkle;
                half3 o = c * _Color.rgb;
                half l = dot(o, half3(0.3, 0.59, 0.11));
                o = lerp(o, l * _Shift.rgb * 2.2, _Shift.a);    // re-tint by brightness: keeps the caustics, changes the water colour
                // depth: the water gets deeper (darker, bluer) toward the tub walls, so the middle reads as lit and the board has volume
                float2 q = abs(i.uv0 - 0.5) * 2.0; q = q * q; q = q * q;
                half e = saturate(pow(q.x + q.y, 0.25));                  // rounded-rectangle distance, 0 centre .. 1 wall
                half vg = smoothstep(0.45, 1.0, e) * _Vig;
                o = lerp(o, o * _VigCol.rgb * 2.2, vg);
                o *= 1.0 + (1.0 - e) * 0.05;                               // a touch brighter in the middle
                return fixed4(o, 1);
            }
            ENDCG
        }
    }
}
