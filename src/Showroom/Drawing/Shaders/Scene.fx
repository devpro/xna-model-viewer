// Draws the scenes of the showroom: the shadows of the sun, the surfaces with their lamps, the sky, and the halos.
// The result is compiled into Scene.mgfxo, see CONTRIBUTING.md.
//
// The colors go above one here. PostEffects.fx turns them into the ones of a screen.
// The alpha of the picture holds the distance from the eye, which the later effects read.

#define PI 3.14159265
#define FAR 60000
#define LAMPS_PER_CELL 24
#define ROOM_SIZE float2(1024, 512)
#define ROOM_LEVELS 8

float4x4 ViewProjection;
float3 EyePosition;
float3 EyeRight;
float3 EyeUp;
float Time;

float3 SunDirection;
float3 SunColor;
float3 Zenith;
float3 Horizon;
float3 Ground;
float Ambient;
float3 FogColor;
// is how much the air hides at each meter, then the height at which it thins out
float FogDensity;
float FogHeight;
float Stars;
float Clouds;

float4x4 ShadowMatrix0;
float4x4 ShadowMatrix1;
float4x4 ShadowMatrix2;
float3 ShadowEnds;
float3 ShadowTexels;
float ShadowSize;
float ShadowStrength;

// places the grid of the lamps: its corner, then the size of a cell
float2 GridCorner;
float GridCell;
float GridSize;
float LampCount;

float4 BaseColor;
float3 Emissive;
float Metallic;
float Roughness;
float NormalScale;
float OcclusionStrength;
float OcclusionSecond;
float AlphaCutoff;
float Unlit;
float Water;
float Wind;
float Rim;
float2 UvMove;
float4 UvTurn;
// is the color that shows where the alpha of the image is clear, for the people of 0 A.D.
float4 TeamColor;

// tells that the corners hold the light of the scene, then gives what is seen around its middle, and where its walls are
float Lit;
float3 RoomCenter;
float3 RoomMin;
float3 RoomMax;
float RoomLight;

texture2D RoomMap; sampler2D RoomSampler = sampler_state { Texture = <RoomMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D BaseMap; sampler2D BaseSampler = sampler_state { Texture = <BaseMap>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture2D NormalMap; sampler2D NormalSampler = sampler_state { Texture = <NormalMap>; MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8; AddressU = Wrap; AddressV = Wrap; };
texture2D MetalMap; sampler2D MetalSampler = sampler_state { Texture = <MetalMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture2D RoughMap; sampler2D RoughSampler = sampler_state { Texture = <RoughMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture2D OcclusionMap; sampler2D OcclusionSampler = sampler_state { Texture = <OcclusionMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture2D EmissiveMap; sampler2D EmissiveSampler = sampler_state { Texture = <EmissiveMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
texture2D ShadowMap; sampler2D ShadowSampler = sampler_state { Texture = <ShadowMap>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D GridMap; sampler2D GridSampler = sampler_state { Texture = <GridMap>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D LampMap; sampler2D LampSampler = sampler_state { Texture = <LampMap>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture2D ChanceMap; sampler2D ChanceSampler = sampler_state { Texture = <ChanceMap>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Wrap; AddressV = Wrap; };

struct VertexInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
    float2 Uv2 : TEXCOORD1;
    float4 World0 : TEXCOORD2;
    float4 World1 : TEXCOORD3;
    float4 World2 : TEXCOORD4;
    float4 World3 : TEXCOORD5;
};

struct SceneOutput
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float4 Uv : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 World : TEXCOORD2;
};

struct ShadowOutput
{
    float4 Position : POSITION0;
    float2 Uv : TEXCOORD0;
    float Depth : TEXCOORD1;
};

float3 Sway(float3 position, float height)
{
    // moves with slow waves of different lengths, so that no two plants move together
    float wave = sin(Time * 1.1 + position.x * 0.35 + position.z * 0.27) + 0.5 * sin(Time * 2.3 + position.x * 0.9 - position.z * 0.6);
    return position + float3(0.055, 0, 0.035) * wave * Wind * saturate(height);
}

SceneOutput SceneVertex(VertexInput input)
{
    SceneOutput output;
    float4x4 world = float4x4(input.World0, input.World1, input.World2, input.World3);
    float3 position = mul(input.Position, world).xyz;
    position = Sway(position, position.y - input.World3.y);
    output.Position = mul(float4(position, 1), ViewProjection);
    output.World = position;
    output.Normal = mul(input.Normal, (float3x3)world);
    output.Color = input.Color;
    float2 uv = float2(dot(input.Uv, UvTurn.xy), dot(input.Uv, UvTurn.zw)) + UvMove;
    output.Uv = float4(uv, input.Uv2);
    return output;
}

ShadowOutput ShadowVertex(VertexInput input)
{
    ShadowOutput output;
    float4x4 world = float4x4(input.World0, input.World1, input.World2, input.World3);
    float3 position = mul(input.Position, world).xyz;
    position = Sway(position, position.y - input.World3.y);
    output.Position = mul(float4(position, 1), ViewProjection);
    output.Uv = float2(dot(input.Uv, UvTurn.xy), dot(input.Uv, UvTurn.zw)) + UvMove;
    output.Depth = output.Position.z;
    return output;
}

float4 ShadowPixel(ShadowOutput input) : COLOR0
{
    clip(tex2D(BaseSampler, input.Uv).a * BaseColor.a - AlphaCutoff);
    return float4(input.Depth, 0, 0, 1);
}

// reads the chance from a table, because a formula rounds in another way from one pixel to the next, which draws lines in the sky
float Hash(float2 p)
{
    return tex2Dlod(ChanceSampler, float4((floor(p) + 0.5) / 256, 0, 0)).r;
}

float Noise(float2 p)
{
    float2 cell = floor(p);
    float2 f = p - cell;
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x), lerp(Hash(cell + float2(0, 1)), Hash(cell + float2(1, 1)), f.x), f.y);
}

float3 GetAir(float3 direction)
{
    float up = direction.y;
    float3 color = up > 0 ? lerp(Horizon, Zenith, pow(abs(up), 0.55)) : lerp(Horizon, Ground, saturate(pow(abs(up), 0.4) * 1.2));
    // warms the air around the sun
    float near = saturate(dot(direction, SunDirection));
    return color + SunColor * (0.05 * pow(near, 8) + 0.02 * pow(near, 2));
}

// reads one of the copies of the room, which are under each other, because the choice of a mipmap is lost on the way to OpenGL.
// Each copy is half as large as the one before, with one more column on each side for the blur of the card
float3 ReadRoom(float2 uv, float level)
{
    float2 size = ROOM_SIZE / exp2(level);
    float top = 2 * (ROOM_SIZE.y - size.y);
    float2 texel = float2(1 + uv.x * size.x, top + clamp(uv.y * size.y, 0.5, size.y - 0.5));
    return tex2Dlod(RoomSampler, float4(texel / float2(ROOM_SIZE.x + 2, ROOM_SIZE.y * 2), 0, 0)).rgb;
}

// shows the room again on a shiny surface. The walls are taken for a box, so that a window stays in its place
float3 GetRoom(float3 position, float3 direction, float rough)
{
    float3 way = abs(direction) < 0.0001 ? 0.0001 : direction;
    float3 one = (RoomMin - position) / way;
    float3 two = (RoomMax - position) / way;
    float3 far = max(one, two);
    float3 seen = normalize(position + way * max(min(far.x, min(far.y, far.z)), 0) - RoomCenter);
    float2 uv = float2(atan2(seen.x, seen.z) / (2 * PI) + 0.5, acos(clamp(seen.y, -1, 1)) / PI);
    // follows how wide a rough surface spreads a reflection
    float level = clamp(log2(212 * rough * rough), 0, ROOM_LEVELS - 1.001);
    return lerp(ReadRoom(uv, floor(level)), ReadRoom(uv, floor(level) + 1), frac(level));
}

float ReadShadow(float4x4 place, float3 position, float index, float bias)
{
    float4 p = mul(float4(position, 1), place);
    float2 uv = float2(p.x * 0.5 + 0.5, 0.5 - p.y * 0.5);
    float depth = p.z - bias;
    float2 texel = uv * ShadowSize - 0.5;
    float2 cell = floor(texel);
    float2 part = texel - cell;
    float light = 0;
    // reads 4 by 4 pixels, with the weights that make a smooth border
    for (int y = -1; y <= 2; y++)
    {
        for (int x = -1; x <= 2; x++)
        {
            float2 at = (cell + float2(x, y) + 0.5) / ShadowSize;
            float2 weight = saturate(2 - abs(float2(x, y) - part)) * 0.5;
            float stored = tex2Dlod(ShadowSampler, float4((clamp(at.x, 0.0005, 0.9995) + index) / 3, at.y, 0, 0)).r;
            light += step(depth, stored) * weight.x * weight.y;
        }
    }

    return saturate(light);
}

float GetShadow(float3 position, float3 normal, float distance)
{
    float slope = 1 - saturate(dot(normal, SunDirection));
    float light = 1;
    if (distance < ShadowEnds.x)
    {
        light = ReadShadow(ShadowMatrix0, position + normal * ShadowTexels.x * (1 + 2 * slope), 0, 0.0004);
    }
    else if (distance < ShadowEnds.y)
    {
        light = ReadShadow(ShadowMatrix1, position + normal * ShadowTexels.y * (1 + 2 * slope), 1, 0.0004);
    }
    else if (distance < ShadowEnds.z)
    {
        light = ReadShadow(ShadowMatrix2, position + normal * ShadowTexels.z * (1 + 2 * slope), 2, 0.0005);
        light = lerp(light, 1, smoothstep(ShadowEnds.z * 0.85, ShadowEnds.z, distance));
    }

    return lerp(1, light, ShadowStrength);
}

// gives the light that a surface sends to the eye from one lamp, with the model of glTF
float3 Shine(float3 n, float3 v, float3 l, float3 diffuse, float3 f0, float alpha)
{
    float3 h = normalize(v + l);
    float nl = saturate(dot(n, l));
    float nv = max(dot(n, v), 0.02);
    float nh = saturate(dot(n, h));
    float a2 = alpha * alpha;
    float d = nh * nh * (a2 - 1) + 1;
    float spread = a2 / (PI * d * d);
    float k = alpha * 0.5;
    float hide = 1 / ((nl * (1 - k) + k) * (nv * (1 - k) + k) * 4);
    float3 fresnel = f0 + (1 - f0) * pow(1 - saturate(dot(v, h)), 5);
    // limits the highlights, so that a wet floor never dazzles
    return (diffuse * (1 - fresnel) / PI + min(spread * hide, 12) * fresnel) * nl * PI;
}

float3 AddFog(float3 color, float3 position, float distance)
{
    float3 direction = (position - EyePosition) / distance;
    float height = exp(-max(position.y, 0) * FogHeight);
    float fog = 1 - exp(-distance * FogDensity * (0.35 + 0.65 * height));
    float near = saturate(dot(direction, SunDirection));
    return lerp(color, FogColor + SunColor * 0.12 * pow(near, 6), fog);
}

float3 TurnNormal(float3 normal, float3 position, float2 uv, float3 map)
{
    // finds the axes of the image from the change between two pixels, because the files have no tangents
    float3 dx = ddx(position);
    float3 dy = ddy(position);
    float2 ux = ddx(uv);
    float2 uy = ddy(uv);
    float3 a = cross(dy, normal);
    float3 b = cross(normal, dx);
    float3 tangent = a * ux.x + b * uy.x;
    float3 along = a * ux.y + b * uy.y;
    float size = max(dot(tangent, tangent), dot(along, along));
    if (size <= 1e-20)
    {
        return normal;
    }

    float scale = rsqrt(size);
    return normalize(tangent * scale * map.x + along * scale * map.y + normal * map.z);
}

float4 ScenePixel(SceneOutput input) : COLOR0
{
    float4 image = tex2D(BaseSampler, input.Uv.xy);
    float3 color = pow(max(image.rgb, 0), 2.2);
    color = lerp(color, TeamColor.rgb * color * 1.6, TeamColor.a * (1 - image.a));
    float alpha = lerp(image.a, 1, TeamColor.a) * BaseColor.a * lerp(input.Color.a, 1, Lit);
    clip(alpha - AlphaCutoff);
    color *= BaseColor.rgb * lerp(pow(max(input.Color.rgb, 0), 2.2), 1, Lit);

    float3 toEye = EyePosition - input.World;
    float distance = max(length(toEye), 0.001);
    float3 v = toEye / distance;
    float3 glow = Emissive * pow(max(tex2D(EmissiveSampler, input.Uv.xy).rgb, 0), 2.2);
    if (Unlit > 0.5)
    {
        return float4(AddFog(color + glow, input.World, distance), alpha);
    }

    float3 n = normalize(input.Normal + float3(0, 1e-5, 0));
    // turns the normal to the side that is seen, because leaves and capes have two
    float3 flat = cross(ddx(input.World), ddy(input.World));
    flat *= sign(dot(flat, v));
    float isBack = dot(n, flat) < 0 ? 1 : 0;
    n *= 1 - 2 * isBack;

    float3 map = tex2D(NormalSampler, input.Uv.xy).xyz * 2 - 1;
    // finds the third number itself, because some games only keep two
    map.xy *= NormalScale;
    map.z = sqrt(saturate(1 - dot(map.xy, map.xy)));
    float metal = Metallic * tex2D(MetalSampler, input.Uv.xy).b;
    float rough = clamp(Roughness * tex2D(RoughSampler, input.Uv.xy).g, 0.06, 1);
    float2 shadeUv = lerp(input.Uv.xy, input.Uv.zw, OcclusionSecond);
    float shade = lerp(1, tex2D(OcclusionSampler, shadeUv).r, OcclusionStrength);
    if (Water > 0.5)
    {
        float2 p = input.World.xz;
        float2 slope = float2(cos(p.x * 1.3 + Time * 0.9) + cos(p.x * 0.6 + p.y * 1.1 - Time * 0.7), cos(p.y * 1.5 - Time * 0.8) + cos(p.y * 0.7 - p.x * 0.9 + Time * 0.6));
        slope += (float2(Noise(p * 2.1 + Time * 0.35), Noise(p * 2.3 - Time * 0.3 + 17)) - 0.5) * 2;
        // calms the waves far away, where they are smaller than a pixel
        n = normalize(float3(slope.x * 0.035, 1, slope.y * 0.035) * float3(1 / (1 + distance * 0.02), 1, 1 / (1 + distance * 0.02)));
        rough = 0.08;
    }
    else
    {
        n = TurnNormal(n, input.World, input.Uv.xy, map);
    }

    float3 diffuse = color * (1 - metal);
    float3 f0 = lerp(0.04, color, metal);
    float spread = rough * rough;
    float3 result = Shine(n, v, SunDirection, diffuse, f0, spread) * SunColor * GetShadow(input.World, n, distance) * lerp(1, input.Color.a, Lit);
    // lets the sun through the leaves
    result += diffuse * SunColor * 0.25 * saturate(-dot(n, SunDirection)) * saturate(Wind);

    // takes the light of the sky from above, and the one of the ground from below
    float3 around = lerp(lerp(Ground, Horizon, saturate(n.y + 1)), lerp(Horizon, Zenith, 0.6), saturate(n.y));
    float3 light = input.Color.rgb * lerp(input.Uv.z, input.Uv.w, isBack);
    around = lerp(around, light, Lit);
    result += diffuse * around * lerp(Ambient * shade, 1, Lit);
    float3 mirror = reflect(-v, n);
    float facing = saturate(dot(n, v));
    float3 fresnel = f0 + (max(1 - rough, f0) - f0) * pow(1 - facing, 5);
    float3 seen = lerp(GetAir(mirror), around, rough);
    if (Lit > 0.5)
    {
        // hides the reflections in the corners that get no light
        seen = GetRoom(input.World, mirror, rough);
        shade *= saturate(dot(light, float3(0.3, 0.6, 0.1)) / RoomLight + 0.1);
        // takes the shine from what is fully dull, as in the files of these scenes
        shade *= 1 - (1 - metal) * smoothstep(0.93, 1, rough);
    }

    float3 reflection = seen * fresnel * shade * lerp(lerp(Ambient, 1, Water), 1, Lit) * (1 - 0.5 * rough);

    if (LampCount > 0.5)
    {
        float2 cell = floor((input.World.xz - GridCorner) / GridCell);
        float inside = step(0, cell.x) * step(0, cell.y) * step(cell.x, GridSize - 1) * step(cell.y, GridSize - 1);
        for (int i = 0; i < LAMPS_PER_CELL; i++)
        {
            float index = tex2Dlod(GridSampler, float4((cell.x * LAMPS_PER_CELL + i + 0.5) / (GridSize * LAMPS_PER_CELL), (cell.y + 0.5) / GridSize, 0, 0)).r;
            if (index * inside > 0.5)
            {
                float row = (index - 0.5) / LampCount;
                float4 place = tex2Dlod(LampSampler, float4(0.5 / 3, row, 0, 0));
                float3 light = tex2Dlod(LampSampler, float4(1.5 / 3, row, 0, 0)).rgb;
                float4 beam = tex2Dlod(LampSampler, float4(2.5 / 3, row, 0, 0));
                float3 to = place.xyz - input.World;
                float far = length(to);
                float3 l = to / max(far, 0.01);
                float edge = saturate(1 - pow(far / place.w, 4));
                float fade = edge * edge / (1 + far * far * 12 / (place.w * place.w));
                fade *= smoothstep(beam.w, lerp(beam.w, 1, 0.35), dot(-l, beam.xyz));
                result += Shine(n, v, l, diffuse, f0, max(spread, 0.05)) * light * fade;
            }
        }
    }

    result += glow;
    float edgeLight = pow(1 - facing, 3) * Rim;
    result += lerp(Horizon, SunColor, 0.4) * edgeLight * saturate(dot(n, SunDirection) * 0.8 + 0.3);
    alpha = lerp(alpha, saturate(alpha + fresnel.g), Water);
    if (Lit > 0.5)
    {
        // keeps the reflections of a glass as strong as they are, however clear it is
        float seenAlpha = saturate(alpha + fresnel.g);
        result = result * alpha / seenAlpha + reflection / seenAlpha;
        alpha = seenAlpha;
    }
    else
    {
        result += reflection;
    }

    return float4(AddFog(result, input.World, distance), alpha);
}

// writes the distance instead of the alpha, for the surfaces that hide what is behind
float4 SolidPixel(SceneOutput input) : COLOR0
{
    float4 color = ScenePixel(input);
    return float4(min(color.rgb, 200), distance(EyePosition, input.World));
}

float4 ClearPixel(SceneOutput input) : COLOR0
{
    float4 color = ScenePixel(input);
    return float4(min(color.rgb, 200), color.a);
}

struct SkyOutput
{
    float4 Position : POSITION0;
    float3 Direction : TEXCOORD0;
};

float4x4 SkyMatrix;

SkyOutput SkyVertex(float4 position : POSITION0)
{
    SkyOutput output;
    output.Position = float4(position.xy, 0.99999, 1);
    output.Direction = mul(float4(position.xy, 1, 1), SkyMatrix).xyz;
    return output;
}

float4 SkyPixel(SkyOutput input) : COLOR0
{
    float3 direction = normalize(input.Direction);
    float3 color = GetAir(direction);
    if (Stars > 0)
    {
        // cuts the sky in small cells with one soft star in some of them, which stays still
        float3 a = abs(direction);
        float2 face = a.y > a.x && a.y > a.z ? direction.xz / a.y : a.x > a.z ? direction.yz / a.x + 7 : direction.xy / a.z + 13;
        float2 p = face * 95;
        float2 cell = floor(p);
        float chance = Hash(cell);
        float2 center = 0.3 + 0.4 * float2(Hash(cell + 3.1), Hash(cell + 9.7));
        float2 away = p - cell - center;
        float light = step(0.86, chance) * exp(-dot(away, away) * 130) * (0.3 + 2.5 * pow(Hash(cell + 21), 5));
        float band = pow(saturate(1 - abs(dot(direction, float3(0.35, 0.8, 0.48)))), 6);
        // follows the direction and not the cells, which have borders
        float dust = Noise(direction.xz * 5 + direction.y * 4) * Noise(direction.zy * 11 + direction.x * 7 + 40);
        color += Stars * (light * float3(0.9, 0.95, 1) + band * dust * float3(0.1, 0.12, 0.2));
    }

    if (Clouds > 0 && direction.y > 0.01)
    {
        float2 p = direction.xz / (direction.y + 0.12) * 1.3 + Time * 0.004;
        float shape = Noise(p) * 0.5 + Noise(p * 2.1 + 3) * 0.27 + Noise(p * 4.3 + 8) * 0.15 + Noise(p * 9.1) * 0.08;
        float cover = smoothstep(1 - Clouds, 1.25 - Clouds, shape) * smoothstep(0.01, 0.2, direction.y);
        float near = saturate(dot(direction, SunDirection));
        color = lerp(color, Horizon * 0.75 + SunColor * (0.13 + 0.25 * pow(near, 6)), cover * 0.85);
    }

    float disc = smoothstep(0.9994, 0.9998, dot(direction, SunDirection));
    return float4(min(color + SunColor * disc * 6, 60), FAR);
}

// draws one side of the sky of SuperTuxKart
float SkyLight;
float3 SideCenter;
float3 SideRight;
float3 SideDown;

// shows one side of a sky made of images, where the eye looks through it
float4 BoxPixel(SkyOutput input) : COLOR0
{
    float3 direction = normalize(input.Direction);
    float ahead = dot(direction, SideCenter);
    clip(ahead - 0.01);
    float2 place = float2(dot(direction, SideRight), dot(direction, SideDown)) / max(ahead, 0.01);
    clip(1 - abs(place));
    float2 uv = clamp(place * 0.5 + 0.5, 0.002, 0.998);
    return float4(pow(abs(tex2Dlod(BaseSampler, float4(uv, 0, 0)).rgb), 2.2) * SkyLight, FAR);
}

// draws a soft ball of light around a lamp, as a camera sees it in moist air
struct HaloInput
{
    float2 Corner : POSITION0;
    float4 Place : TEXCOORD2;
    float4 Color : TEXCOORD3;
};

struct HaloOutput
{
    float4 Position : POSITION0;
    float2 Corner : TEXCOORD0;
    float3 Color : TEXCOORD1;
};

HaloOutput HaloVertex(HaloInput input)
{
    HaloOutput output;
    float3 to = EyePosition - input.Place.xyz;
    float far = length(to);
    // comes a little closer to the eye, so that its own lamp does not cut it
    float3 center = input.Place.xyz + to / far * min(input.Place.w * 0.5, far * 0.5);
    float3 position = center + (EyeRight * input.Corner.x + EyeUp * input.Corner.y) * input.Place.w;
    output.Position = mul(float4(position, 1), ViewProjection);
    output.Corner = input.Corner;
    // fades when the eye goes through it, and far away in the fog
    output.Color = input.Color.rgb * saturate(far / (input.Place.w * 2) - 0.3) * exp(-far * FogDensity);
    return output;
}

float4 HaloPixel(HaloOutput input) : COLOR0
{
    float light = saturate(1 - dot(input.Corner, input.Corner));
    return float4(input.Color * (light * light * light * 0.35 + pow(light, 24) * 1.2), 0);
}

technique Scene { pass P { VertexShader = compile vs_3_0 SceneVertex(); PixelShader = compile ps_3_0 SolidPixel(); } }
technique Clear { pass P { VertexShader = compile vs_3_0 SceneVertex(); PixelShader = compile ps_3_0 ClearPixel(); } }
technique Shadow { pass P { VertexShader = compile vs_3_0 ShadowVertex(); PixelShader = compile ps_3_0 ShadowPixel(); } }
technique Sky { pass P { VertexShader = compile vs_3_0 SkyVertex(); PixelShader = compile ps_3_0 SkyPixel(); } }
technique Box { pass P { VertexShader = compile vs_3_0 SkyVertex(); PixelShader = compile ps_3_0 BoxPixel(); } }
technique Halo { pass P { VertexShader = compile vs_3_0 HaloVertex(); PixelShader = compile ps_3_0 HaloPixel(); } }
