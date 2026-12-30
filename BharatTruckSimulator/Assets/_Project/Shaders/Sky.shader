// Sky of the open world: gradient, sun or moon, stars and slow clouds. The figures come from SkyDirector; colours are linear.
Shader "BharatTruck/Sky"
{
    Properties
    {
        _Top ("Top", Vector) = (0.02, 0.18, 0.46, 1)
        _Edge ("Horizon", Vector) = (0.56, 0.73, 0.76, 1)
        _Glow ("Sun glow", Vector) = (1, 0.87, 0.67, 1)
        _Ground ("Ground", Vector) = (0.25, 0.19, 0.08, 1)
        _Direction ("To the sun or moon", Vector) = (0.4, 0.8, -0.4, 0)
        // x clouds, y light, z stars, w 1 at night
        _Air ("Air", Vector) = (0.12, 1, 0, 0)
        _Drift ("Cloud drift", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            float4 _Top, _Edge, _Glow, _Ground, _Direction, _Air;
            float _Drift;

            struct Point { float4 position : SV_POSITION; float3 way : TEXCOORD0; };

            Point Vertex(float4 position : POSITION)
            {
                Point o;
                o.position = UnityObjectToClipPos(position);
                o.way = position.xyz;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float4 Fragment(Point input) : SV_Target
            {
                float3 v = normalize(input.way), to = normalize(_Direction.xyz);
                float h = v.y, s = max(0.0, dot(v, to)), clouds = _Air.x, light = _Air.y, stars = _Air.z;
                float3 c = lerp(_Edge.rgb, _Top.rgb, pow(max(0.0001, smoothstep(-0.01, 0.75, h)), 0.62));
                c += _Glow.rgb * (pow(s, 9.0) * 0.18 + pow(s, 90.0) * 0.35) * (1.0 - clouds * 0.75);

                float disc = smoothstep(0.99935, 0.9996, s) * (1.0 - smoothstep(0.45, 0.95, clouds));
                if (_Air.w > 0.5)
                {
                    // A second disc beside it cuts the moon into a crescent.
                    disc *= 1.0 - smoothstep(0.99935, 0.9996, dot(v, normalize(to + float3(-0.012, 0.006, 0.01)))) * 0.85;
                    c += disc * float3(0.85, 0.9, 1.0);
                }
                else c += disc * _Glow.rgb * 4.0;

                if (stars > 0.01 && h > 0.02)
                {
                    float2 q = v.xz / (1.0 + h) * 70.0, i = floor(q);
                    float r = Hash(i);
                    float2 o = frac(q) - 0.2 - float2(Hash(i + 3.0), Hash(i + 9.0)) * 0.6;
                    c += stars * step(0.93, r) * smoothstep(0.09, 0.0, length(o)) * (0.4 + 0.6 * frac(r * 77.0)) * smoothstep(0.02, 0.2, h);
                }

                if (h > 0.015)
                {
                    float2 q = v.xz / (h + 0.12) * 1.1 + _Drift;
                    float n = Noise(q) * 0.55 + Noise(q * 2.1 + 5.0) * 0.28 + Noise(q * 4.3 + 11.0) * 0.17;
                    float k = smoothstep(0.86 - clouds * 0.72, 1.1 - clouds * 0.55, n) * smoothstep(0.015, 0.16, h);
                    float3 lit = (lerp(float3(0.95, 0.95, 0.95), float3(0.52, 0.56, 0.6), smoothstep(0.4, 1.0, clouds)) + _Glow.rgb * pow(s, 5.0) * 0.35) * light;
                    c = lerp(c, lit * (0.72 + 0.38 * n), k * 0.85);
                }

                // Only reflections see this far down.
                c = lerp(c, _Ground.rgb, smoothstep(-0.25, -0.5, h));
                return float4(c, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
