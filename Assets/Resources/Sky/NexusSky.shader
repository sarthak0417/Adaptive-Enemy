// Dusk sky for the Nexus Arena: indigo zenith, warm horizon, sun glow, stars and slow clouds.
// Used by SkyAtmosphere.cs (applied automatically at runtime). Lives in Resources so it is
// always included in builds.
Shader "NexusArena/Sky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.035, 0.05, 0.14, 1)
        _SkyColor ("Upper Sky", Color) = (0.20, 0.17, 0.40, 1)
        _HorizonColor ("Horizon", Color) = (1.0, 0.50, 0.26, 1)
        _GroundColor ("Below Horizon", Color) = (0.07, 0.05, 0.07, 1)
        _HorizonSharpness ("Horizon Sharpness", Range(1, 20)) = 5
        _SunDir ("Direction To Sun", Vector) = (0.3, 0.3, 0.9, 0)
        _SunColor ("Sun Colour", Color) = (1.0, 0.72, 0.42, 1)
        _SunSize ("Sun Size", Range(0.0002, 0.02)) = 0.0018
        _SunGlow ("Sun Glow", Range(0, 4)) = 1.0
        _StarDensity ("Star Density", Range(0, 1)) = 0.5
        _StarBrightness ("Star Brightness", Range(0, 4)) = 1.6
        _CloudColor ("Cloud Colour", Color) = (0.30, 0.22, 0.32, 1)
        _CloudCover ("Cloud Cover", Range(0, 1)) = 0.45
        _CloudSpeed ("Cloud Speed", Float) = 0.01
        _Exposure ("Exposure", Range(0, 4)) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            half4 _ZenithColor, _SkyColor, _HorizonColor, _GroundColor, _SunColor, _CloudColor;
            float4 _SunDir;
            float _HorizonSharpness, _SunSize, _SunGlow, _StarDensity, _StarBrightness;
            float _CloudCover, _CloudSpeed, _Exposure;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz);
                return o;
            }

            float hash13 (float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float noise3 (float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash13(i);
                float b = hash13(i + float3(1, 0, 0));
                float c = hash13(i + float3(0, 1, 0));
                float d = hash13(i + float3(1, 1, 0));
                float e = hash13(i + float3(0, 0, 1));
                float g = hash13(i + float3(1, 0, 1));
                float h = hash13(i + float3(0, 1, 1));
                float k = hash13(i + float3(1, 1, 1));
                return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y),
                            lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
            }

            float fbm (float3 p)
            {
                float s = 0.0, amp = 0.5;
                for (int o = 0; o < 4; o++)
                {
                    s += amp * noise3(p);
                    p = p * 2.03 + 17.1;
                    amp *= 0.5;
                }
                return s;
            }

            half4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sunDir = normalize(_SunDir.xyz + float3(0, 1e-4, 0));
                float up = saturate(d.y);
                float cosSun = dot(d, sunDir);

                // Horizon glow is strongest on the sun's side.
                float2 flatD = d.xz / max(length(d.xz), 1e-4);
                float2 flatS = sunDir.xz / max(length(sunDir.xz), 1e-4);
                float sunSide = dot(flatD, flatS) * 0.5 + 0.5;
                float horizon = pow(1.0 - up, _HorizonSharpness) * lerp(0.55, 1.15, sunSide);

                float3 sky = lerp(_ZenithColor.rgb, _SkyColor.rgb, smoothstep(0.0, 1.0, 1.0 - up));
                sky = lerp(sky, _HorizonColor.rgb, saturate(horizon));

                float3 ground = lerp(_HorizonColor.rgb * 0.45, _GroundColor.rgb, saturate(-d.y * 6.0));
                float3 col = lerp(ground, sky, smoothstep(-0.02, 0.02, d.y));

                // Clouds: noise projected onto a plane above the arena.
                float cloud = 0.0;
                if (d.y > 0.0)
                {
                    float2 uv = d.xz / (d.y + 0.12) * 0.55;
                    float t = _Time.y * _CloudSpeed;
                    float n = fbm(float3(uv * 1.6 + float2(t, t * 0.4), t * 0.5));
                    cloud = smoothstep(1.0 - _CloudCover, 1.0 - _CloudCover + 0.35, n) * smoothstep(0.0, 0.2, d.y);
                    float3 lit = _CloudColor.rgb
                               + _SunColor.rgb * 0.45 * pow(saturate(cosSun), 4.0)
                               + _HorizonColor.rgb * 0.35 * horizon;
                    col = lerp(col, lit, cloud * 0.85);
                }

                // Stars: sparse points on a 3D grid, fading out near the horizon and behind clouds.
                float3 p = d * 260.0;
                float3 cell = floor(p);
                float r = hash13(cell);
                float3 off = float3(hash13(cell + 7.1), hash13(cell + 3.7), hash13(cell + 1.3)) * 0.5 + 0.25;
                float dist = length(frac(p) - off);
                float star = step(1.0 - _StarDensity * 0.03, r) * smoothstep(0.22, 0.0, dist);
                star *= 0.6 + 0.4 * sin(_Time.y * (2.0 + r * 6.0) + r * 40.0);   // twinkle
                star *= smoothstep(0.08, 0.45, d.y) * (1.0 - cloud) * (1.0 - saturate(horizon * 1.5));
                col += star * _StarBrightness;

                // Sun disk + glow.
                float disk = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.5, cosSun);
                float glow = pow(saturate(cosSun), 10.0) * 0.35 + pow(saturate(cosSun), 120.0) * 0.8;
                col += _SunColor.rgb * (disk * 6.0 * (1.0 - cloud * 0.8) + glow * _SunGlow);

                return half4(col * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
