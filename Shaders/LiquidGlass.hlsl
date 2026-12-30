sampler2D Backdrop : register(s1);
float2 Size : register(c0);
float Radius : register(c1);
float BezelWidth : register(c2);
float Refraction : register(c3);
float Dispersion : register(c4);
float2 Grade : register(c5);
float4 TintColor : register(c6);
float SheenStrength : register(c7);
float HoverAmount : register(c8);
float2 BgSpan : register(c9);
float2 BgOrigin : register(c10);
float2 Bend : register(c11);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 halfSize = Size * 0.5;
    float r = min(Radius, min(halfSize.x, halfSize.y));
    float2 p = (uv - 0.5) * Size;

    float2 q = abs(p) - (halfSize - r);
    float sd = length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
    float edgeDist = -sd;

    float t = saturate(edgeDist * (1.0 / max(BezelWidth, 1.0)));
    float inv = 1.0 - t;
    float scaled = inv * inv * (3.0 - 2.0 * inv);

    float2 baseUV = BgOrigin + uv * BgSpan;
    float2 dBgUV = ((0.5 - uv) * Bend) * (scaled * Refraction);

    float3 rgb = float3(
        tex2D(Backdrop, saturate(baseUV + dBgUV * (1.0 - Dispersion))).r,
        tex2D(Backdrop, saturate(baseUV + dBgUV)).g,
        tex2D(Backdrop, saturate(baseUV + dBgUV * (1.0 + Dispersion))).b);

    rgb = mad(rgb, Grade.x, Grade.y);
    rgb = lerp(rgb, TintColor.rgb, TintColor.a);

    // Two opposing highlights fade towards the middle of the bezel.
    float rim = saturate(1.0 - edgeDist * 0.55);
    float light = abs(dot(uv - 0.5, float2(0.82, 1.18)));
    float spec = (rim * rim * (0.13 + 0.55 * light) + inv * inv * 0.105 * light)
                 * SheenStrength + HoverAmount * (rim * 0.12 + 0.03);

    rgb = lerp(rgb, 1.0, saturate(spec));
    float alpha = saturate(0.5 - sd);
    return float4(rgb * alpha, alpha);
}
