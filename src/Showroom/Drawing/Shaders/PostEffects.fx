// Turns the bright picture of a scene into the one of the screen: soft shade in the corners, beams of the sun, glow, and the curve of a film.
// The result is compiled into PostEffects.mgfxo, see CONTRIBUTING.md.

#define FAR 50000
#define SHADE_STEPS 12
#define BEAM_STEPS 32

float2 Texel;
float2 Zoom;
float ShadeRadius;
float ShadeStrength;
float2 SunPlace;
float3 BeamColor;
float Exposure;
float GlowAmount;
float Saturation;

texture2D Picture; sampler2D PictureSampler = sampler_state { Texture = <Picture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D Depths; sampler2D DepthSampler = sampler_state { Texture = <Depths>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D Shade; sampler2D ShadeSampler = sampler_state { Texture = <Shade>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D Beams; sampler2D BeamSampler = sampler_state { Texture = <Beams>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D Glow; sampler2D GlowSampler = sampler_state { Texture = <Glow>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct Output
{
    float4 Position : POSITION0;
    float2 Uv : TEXCOORD0;
};

Output FullVertex(float4 position : POSITION0, float2 uv : TEXCOORD0)
{
    Output output;
    output.Position = position;
    output.Uv = uv;
    return output;
}

// gives the same number to the same pixel in every frame, because a noise that moves would flicker
float Dither(float2 uv)
{
    float2 pixel = floor(uv / Texel);
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

float3 GetPlace(float2 uv)
{
    float far = tex2Dlod(DepthSampler, float4(uv, 0, 0)).a;
    float3 ray = float3((uv * 2 - 1) * float2(1, -1) * Zoom, 1);
    return ray * far / length(ray);
}

float4 ShadePixel(Output input) : COLOR0
{
    float3 place = GetPlace(input.Uv);
    float light = 1;
    if (place.z < FAR)
    {
        // takes the smaller of the two steps, so that the border of an object does not bend the surface
        float3 right = GetPlace(input.Uv + float2(Texel.x, 0)) - place;
        float3 left = place - GetPlace(input.Uv - float2(Texel.x, 0));
        float3 down = GetPlace(input.Uv + float2(0, Texel.y)) - place;
        float3 up = place - GetPlace(input.Uv - float2(0, Texel.y));
        float3 dx = abs(right.z) < abs(left.z) ? right : left;
        float3 dy = abs(down.z) < abs(up.z) ? down : up;
        float3 normal = normalize(cross(dx, dy));
        normal *= normal.z > 0 ? -1 : 1;
        float turn = Dither(input.Uv) * 6.2831853;
        float2 reach = min(ShadeRadius / (place.z * Zoom) * 0.5, 0.12);
        float dark = 0;
        for (int i = 0; i < SHADE_STEPS; i++)
        {
            float part = (i + 0.5) / SHADE_STEPS;
            float angle = turn + i * 2.3999632;
            float2 uv = input.Uv + float2(cos(angle), sin(angle)) * sqrt(part) * reach;
            float3 to = GetPlace(uv) - place;
            float square = dot(to, to);
            float above = max(dot(to, normal) - 0.02 * ShadeRadius - place.z * 0.003, 0);
            dark += above * ShadeRadius / (square + 0.05 * ShadeRadius * ShadeRadius) * saturate(1 - square / (ShadeRadius * ShadeRadius));
        }

        light = saturate(1 - dark * ShadeStrength / SHADE_STEPS);
    }

    return float4(light, light, light, 1);
}

float4 ShadeBlurPixel(Output input) : COLOR0
{
    float center = tex2D(DepthSampler, input.Uv).a;
    float total = 0;
    float weights = 0;
    for (int y = -2; y <= 1; y++)
    {
        for (int x = -2; x <= 1; x++)
        {
            float2 uv = input.Uv + (float2(x, y) + 0.5) * Texel;
            float far = tex2Dlod(DepthSampler, float4(uv, 0, 0)).a;
            float weight = saturate(1.02 - abs(far - center) / (center * 0.05));
            total += tex2Dlod(ShadeSampler, float4(uv, 0, 0)).r * weight;
            weights += weight;
        }
    }

    float light = weights > 0.01 ? total / weights : 1;
    return float4(light, light, light, 1);
}

float4 BeamPixel(Output input) : COLOR0
{
    float2 move = (SunPlace - input.Uv) / BEAM_STEPS;
    float2 uv = input.Uv + move * Dither(input.Uv);
    float light = 0;
    float fade = 1;
    for (int i = 0; i < BEAM_STEPS; i++)
    {
        light += step(FAR, tex2Dlod(DepthSampler, float4(uv, 0, 0)).a) * fade;
        fade *= 0.965;
        uv += move;
    }

    float2 away = (SunPlace - input.Uv) * float2(Zoom.x / Zoom.y, 1);
    float near = saturate(1 - length(away) * 0.75);
    return float4(BeamColor * light / BEAM_STEPS * near * near, 1);
}

float4 HalvePixel(Output input) : COLOR0
{
    float3 a = tex2D(PictureSampler, input.Uv + Texel * float2(-1, -1)).rgb;
    float3 b = tex2D(PictureSampler, input.Uv + Texel * float2(1, -1)).rgb;
    float3 c = tex2D(PictureSampler, input.Uv + Texel * float2(-1, 1)).rgb;
    float3 d = tex2D(PictureSampler, input.Uv + Texel * float2(1, 1)).rgb;
    // gives less weight to a single bright pixel, which would twinkle when the camera moves
    float4 weight = 1 / (1 + float4(max(a.r, max(a.g, a.b)), max(b.r, max(b.g, b.b)), max(c.r, max(c.g, c.b)), max(d.r, max(d.g, d.b))));
    return float4((a * weight.x + b * weight.y + c * weight.z + d * weight.w) / dot(weight, 1), 1);
}

float4 EnlargePixel(Output input) : COLOR0
{
    float3 color = tex2D(PictureSampler, input.Uv).rgb * 4;
    color += tex2D(PictureSampler, input.Uv + Texel * float2(1, 0)).rgb * 2 + tex2D(PictureSampler, input.Uv - Texel * float2(1, 0)).rgb * 2;
    color += tex2D(PictureSampler, input.Uv + Texel * float2(0, 1)).rgb * 2 + tex2D(PictureSampler, input.Uv - Texel * float2(0, 1)).rgb * 2;
    color += tex2D(PictureSampler, input.Uv + Texel).rgb + tex2D(PictureSampler, input.Uv - Texel).rgb;
    color += tex2D(PictureSampler, input.Uv + Texel * float2(1, -1)).rgb + tex2D(PictureSampler, input.Uv + Texel * float2(-1, 1)).rgb;
    return float4(color / 16, 1);
}

float3 Film(float3 color)
{
    return saturate(color * (2.51 * color + 0.03) / (color * (2.43 * color + 0.59) + 0.14));
}

float4 ComposePixel(Output input) : COLOR0
{
    float3 color = tex2D(PictureSampler, input.Uv).rgb * tex2D(ShadeSampler, input.Uv).r;
    color += tex2D(BeamSampler, input.Uv).rgb;
    color = lerp(color, tex2D(GlowSampler, input.Uv).rgb, GlowAmount);
    float gray = dot(color, float3(0.2126, 0.7152, 0.0722));
    color = max(lerp(gray, color, Saturation), 0) * Exposure;
    float2 corner = input.Uv - 0.5;
    color *= 1 - dot(corner, corner) * 0.35;
    color = pow(Film(color), 1 / 2.2);
    return float4(color + (Dither(input.Uv) - 0.5) / 255, 1);
}

technique ShadeCorners { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 ShadePixel(); } }
technique BlurShade { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 ShadeBlurPixel(); } }
technique DrawBeams { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 BeamPixel(); } }
technique Halve { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 HalvePixel(); } }
technique Enlarge { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 EnlargePixel(); } }
technique Compose { pass P { VertexShader = compile vs_3_0 FullVertex(); PixelShader = compile ps_3_0 ComposePixel(); } }
