// Physically based material, with the metal and roughness model of glTF.
// The result is compiled into Material.mgfxo, see CONTRIBUTING.md.
//
// A shader has two parts. The vertex shader runs once per vertex and places it on the screen.
// The pixel shader runs once per pixel and gives its color, from a few questions:
//   1. What is the surface here?     The maps: color, metal, roughness, normal.
//   2. What light does it get?       A few lamps, and a room all around.
//   3. How much reaches the eye?     A part is scattered (diffuse), a part is reflected (specular).
//   4. How to show it on a screen?   Tone mapping, then gamma.

#define PI 3.14159265

float4x4 World;
float4x4 WorldViewProjection;
float4x4 NormalMatrix;
float3 EyePosition;

// is the light of the room around the model, from 0 to 1
float Room;
// are the lamps: how many there are, then for each one its place, its color, where it points at, and how it fades with the distance
// a place ends with 1 for a point, or with 0 for the direction of a lamp as far as the sun
// a target ends with the cosine of the border of the beam, and a fade ends with how sharp this border is
#define LAMP_COUNT 8
float LampCount;
float4 LampPlace[LAMP_COUNT];
float3 LampColor[LAMP_COUNT];
float4 LampTarget[LAMP_COUNT];
float4 LampFade[LAMP_COUNT];
// is 1 when the first lamp casts shadows
float ShadowStrength;
// is 1 when the lamps light the ground too
float GroundLamps;
// places a point of the world on the shadow map
float4x4 ShadowMatrix;
// is the size of a pixel of the shadow map, in the world
float ShadowTexel;
// is the color of the lit ground, then its height, its center and its radius
float3 GroundColor;
float3 GroundCenter;
float GroundRadius;

float4 BaseColor;
float3 Emissive;
float Metallic;
float Roughness;
float NormalScale;
float OcclusionStrength;
// is how much varnish covers the surface, then how rough it is
float Coat;
float CoatRoughness;
float CoatNormalScale;
// is the color of the short fibers of a fabric, black for all the other surfaces, then how much they are ruffled
float3 Sheen;
float SheenRoughness;
// is how much light comes out on the other side of a thin surface, as a leaf does, then its color
float Leaf;
float3 LeafColor;
// is how much of the light that goes in is scattered inside, as in skin or wax, then its color
float Scatter;
float3 ScatterColor;
// is where the scattered light goes: 1 goes on to the other side, -1 comes back, and 0 does both
float ScatterDirection;
// is how much of the surface has a thin film, how much it bends the light, then how thick it is, in millionths of a millimeter
float Film;
float FilmIor;
float ThinnestFilm;
float ThickestFilm;
// is how much the surface bends the light, which also tells how much it reflects
float Ior;
// is how strong the reflections are on what is not metal, then their color
float Specular;
float3 SpecularColor;
// is how much light goes through the surface, how far it goes inside, then what each unit of the way takes from it
float Transmission;
float Thickness;
float3 Absorption;
// is how much more the glass bends the blue than the red, as a prism does
float Dispersion;
// is how much the surface is brushed, then the direction of the lines
float Anisotropy;
float2 AnisotropyDirection;
// place a point of the world on the window: to the right, to the top, then how far it is
// are three columns of a matrix, because a whole one with an unused column would shift all the settings that follow it in OpenGL
float4 PictureRight;
float4 PictureTop;
float4 PictureDepth;
// is the view of the model in the window: its corner and its size
float4 PictureArea;
// is how many times the picture is divided by two for the roughest glass
float PictureLevels;
// hides a pixel under this alpha, or no pixel at all when it is negative
float AlphaCutoff;
// is 1 to show the color without any light
float Unlit;
// is the strength and the color of the light of the room, so that the eyes choose how bright it is
float3 Light;
// is 1 for the part that the mouse points at in the list
float Highlight;
// selects one ingredient to show, or 0 for the whole
float Channel;

// place each map: how it is repeated and turned, then how it moves, and 1 at the end when it follows the second coordinates
// have a name each, because the compiler cuts the end of an array that one of the techniques does not use
float4 BaseTurn;
float3 BaseMove;
float4 MetalTurn;
float3 MetalMove;
float4 RoughTurn;
float3 RoughMove;
float4 NormalTurn;
float3 NormalMove;
float4 OcclusionTurn;
float3 OcclusionMove;
float4 EmissiveTurn;
float3 EmissiveMove;
float4 OpacityTurn;
float3 OpacityMove;
float4 CoatTurn;
float3 CoatMove;
float4 CoatRoughTurn;
float3 CoatRoughMove;
float4 CoatNormalTurn;
float3 CoatNormalMove;
float4 SheenColorTurn;
float3 SheenColorMove;
float4 SheenRoughTurn;
float3 SheenRoughMove;
float4 FilmTurn;
float3 FilmMove;
float4 FilmThicknessTurn;
float3 FilmThicknessMove;
float4 TransmissionTurn;
float3 TransmissionMove;
float4 ThicknessTurn;
float3 ThicknessMove;
float4 LeafTurn;
float3 LeafMove;
float4 LeafColorTurn;
float3 LeafColorMove;
float4 ScatterTurn;
float3 ScatterMove;
float4 ScatterColorTurn;
float3 ScatterColorMove;
float4 AnisotropyTurn;
float3 AnisotropyMove;

Texture2D BaseMap;
Texture2D MetalMap;
Texture2D RoughMap;
Texture2D NormalMap;
Texture2D OcclusionMap;
Texture2D EmissiveMap;
Texture2D OpacityMap;
Texture2D CoatMap;
Texture2D CoatRoughMap;
Texture2D CoatNormalMap;
Texture2D SheenColorMap;
Texture2D SheenRoughMap;
Texture2D FilmMap;
Texture2D FilmThicknessMap;
Texture2D TransmissionMap;
Texture2D ThicknessMap;
Texture2D LeafMap;
Texture2D LeafColorMap;
Texture2D ScatterMap;
Texture2D ScatterColorMap;
// is the model without its glass, which the glass shows through
Texture2D Picture;
Texture2D ShadowMap;
Texture2D ReflectionPhoto;
// is the light that comes from each side, made from the photo
float3 Ambient[9];

sampler2D BaseSampler = sampler_state { Texture = <BaseMap>; };
sampler2D MetalSampler = sampler_state { Texture = <MetalMap>; };
sampler2D RoughSampler = sampler_state { Texture = <RoughMap>; };
sampler2D NormalSampler = sampler_state { Texture = <NormalMap>; };
sampler2D OcclusionSampler = sampler_state { Texture = <OcclusionMap>; };
sampler2D EmissiveSampler = sampler_state { Texture = <EmissiveMap>; };
sampler2D OpacitySampler = sampler_state { Texture = <OpacityMap>; };
sampler2D CoatSampler = sampler_state { Texture = <CoatMap>; };
sampler2D CoatRoughSampler = sampler_state { Texture = <CoatRoughMap>; };
sampler2D CoatNormalSampler = sampler_state { Texture = <CoatNormalMap>; };
sampler2D SheenColorSampler = sampler_state { Texture = <SheenColorMap>; };
sampler2D SheenRoughSampler = sampler_state { Texture = <SheenRoughMap>; };
// takes the last places: a pixel shader has 16 of them
// hence glass and leaves have no fibers, what scatters inside has no varnish either, and the direction of a brushed metal takes the place of the opacity
sampler2D FilmSampler = sampler_state { Texture = <FilmMap>; };
sampler2D FilmThicknessSampler = sampler_state { Texture = <FilmThicknessMap>; };
sampler2D TransmissionSampler = sampler_state { Texture = <TransmissionMap>; };
sampler2D ThicknessSampler = sampler_state { Texture = <ThicknessMap>; };
sampler2D LeafSampler = sampler_state { Texture = <LeafMap>; };
sampler2D LeafColorSampler = sampler_state { Texture = <LeafColorMap>; };
sampler2D ScatterSampler = sampler_state { Texture = <ScatterMap>; };
sampler2D ScatterColorSampler = sampler_state { Texture = <ScatterColorMap>; };
sampler2D PictureSampler = sampler_state
{
    Texture = <Picture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU = Clamp;
    AddressV = Clamp;
};

sampler2D ShadowSampler = sampler_state
{
    Texture = <ShadowMap>;
    // reads the distances as they are, because an average of two distances is a place where nothing is
    // is written here and not in the game, because each technique gives its own number to this sampler
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

sampler2D ReflectionSampler = sampler_state
{
    Texture = <ReflectionPhoto>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU = Wrap;
    AddressV = Clamp;
};

struct VertexInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
    float2 SecondUv : TEXCOORD1;
};

struct PixelInput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float4 Uv : TEXCOORD0;
    float3 WorldPosition : TEXCOORD1;
    float3 Normal : TEXCOORD2;
};

PixelInput PlaceVertex(VertexInput input)
{
    PixelInput output;
    output.Position = mul(input.Position, WorldViewProjection);
    output.WorldPosition = mul(input.Position, World).xyz;
    output.Normal = mul(input.Normal, (float3x3)NormalMatrix);
    output.Color = input.Color;
    output.Uv = float4(input.Uv, input.SecondUv);
    return output;
}

// Images store more detail in the dark tones, where the eye sees better. Light only adds up on linear values.
float3 ToLinear(float3 color)
{
    return pow(abs(color), 2.2);
}

float3 ToScreen(float3 color)
{
    return pow(saturate(color), 1 / 2.2);
}

// Finds the axes of an image on a surface: to its right, then to its top.
// They come from how the position and the coordinates change between two pixels, so that a model needs no tangents in its file.
void GetAxes(float3 normal, float3 position, float2 uv, out float3 right, out float3 top)
{
    float3 positionX = ddx(position);
    float3 positionY = ddy(position);
    float2 uvX = ddx(uv);
    float2 uvY = ddy(uv);
    float3 acrossY = cross(positionY, normal);
    float3 acrossX = cross(normal, positionX);
    // follows the side that is seen, because the screen axes are mirrored on the back of a face
    float side = dot(positionX, acrossY) < 0 ? -1 : 1;
    float3 tangent = (acrossY * uvX.x + acrossX * uvY.x) * side;
    // goes up in the image, where the coordinates go down
    float3 bitangent = -(acrossY * uvX.y + acrossX * uvY.y) * side;
    float size = max(dot(tangent, tangent), dot(bitangent, bitangent));
    float scale = size > 0 ? 1 / sqrt(size) : 0;
    right = tangent * scale;
    top = bitangent * scale;
}

// Bends the normal with the normal map, which fakes small relief without any triangle.
float3 BendNormal(float3 normal, float3 position, float2 uv, float3 image, float strength)
{
    float3 detail = image * 2 - 1;
    detail.xy *= strength;

    float3 right;
    float3 top;
    GetAxes(normal, position, uv, right, top);
    return normalize(right * detail.x + top * detail.y + normal * detail.z);
}

// Turns a normal to the eye, because old models have faces in both directions and thin parts are seen from behind.
float3 FaceEye(float3 normal, float3 position, float3 eye)
{
    float3 face = cross(ddx(position), ddy(position));
    face *= dot(face, eye) < 0 ? -1 : 1;
    return dot(normal, face) < 0 ? -normal : normal;
}

// Reads the photo of the room in one direction.
// The photo has a blurred copy for each roughness, because a rough surface mixes what comes from many directions.
// The copies are under each other in one image: tex2Dlod would choose a mipmap, but it is lost on the way to OpenGL.
// Metal has no color of its own, so it looks black without something around to reflect.
#define REFLECTION_COUNT 5
#define REFLECTION_HEIGHT 256

float3 ReadCopy(float2 place, float copy)
{
    // stays half a pixel away from the copies above and under
    float y = clamp(place.y, 0.5 / REFLECTION_HEIGHT, 1 - 0.5 / REFLECTION_HEIGHT);
    return tex2D(ReflectionSampler, float2(place.x, (copy + y) / REFLECTION_COUNT)).rgb * Room;
}

// Gives the angle of a direction seen from above, from -PI to PI.
// Does the work of atan2 without a division by zero.
float GetTurn(float x, float y)
{
    float2 size = abs(float2(x, y));
    float ratio = min(size.x, size.y) / max(max(size.x, size.y), 0.00001);
    float square = ratio * ratio;
    float angle = ((-0.0464964749 * square + 0.15931422) * square - 0.327622764) * square * ratio + ratio;
    angle = size.x > size.y ? PI / 2 - angle : angle;
    angle = y < 0 ? PI - angle : angle;
    return x < 0 ? -angle : angle;
}

float3 GetReflection(float3 direction, float roughness)
{
    // blurs more where the direction changes fast between two pixels, so that a small shiny part does not sparkle
    float3 change = fwidth(direction);
    float copy = max(roughness, sqrt(saturate(length(change) * 0.5))) * (REFLECTION_COUNT - 1);
    float first = min(floor(copy), REFLECTION_COUNT - 2);
    float2 place = float2(GetTurn(direction.x, -direction.z) / (2 * PI) + 0.5, acos(clamp(direction.y, -1, 1)) / PI);
    return lerp(ReadCopy(place, first), ReadCopy(place, first + 1), copy - first);
}

// Gives the light of the room on a dull surface, which mixes half of the photo at once.
// Such a wide blur has no detail left, so nine numbers hold it (spherical harmonics).
float3 GetAmbient(float3 n)
{
    float3 light = Ambient[0] + Ambient[1] * n.y + Ambient[2] * n.z + Ambient[3] * n.x;
    light += Ambient[4] * n.x * n.y + Ambient[5] * n.y * n.z + Ambient[6] * (3 * n.z * n.z - 1);
    light += Ambient[7] * n.x * n.z + Ambient[8] * (n.x * n.x - n.y * n.y);
    return max(light, 0) * Room;
}

// Lets a light grow without a limit up to a start, then slowly by a last part, and keeps its color.
float3 LimitLight(float3 light, float start, float last)
{
    float peak = max(light.r, max(light.g, light.b));
    float over = max(peak - start, 0);
    return light * (min(peak, start) + last * over / (over + 4)) / max(peak, 0.00001);
}

// Gives the direction of a lamp from a point, and the light that this point gets from it.
float3 GetLamp(float index, float3 position, out float3 direction)
{
    // adds all the lamps with a weight, which is zero for the others: this kind of shader cannot read an array with a number that changes
    float4 place = 0;
    float3 color = 0;
    float4 target = 0;
    float4 fade = 0;
    [unroll]
    for (int i = 0; i < LAMP_COUNT; i++)
    {
        float weight = abs(index - i) < 0.5 ? 1 : 0;
        place += LampPlace[i] * weight;
        color += LampColor[i] * weight;
        target += LampTarget[i] * weight;
        fade += LampFade[i] * weight;
    }

    float3 way = place.xyz - position * place.w;
    float distance = max(length(way), 0.00001);
    direction = way / distance;
    float beam = saturate((dot(-direction, target.xyz) - target.w) * fade.w);
    color *= beam * beam / max(fade.x + (fade.y + fade.z * distance) * distance, 0.000001);
    // starts above the lamps of the viewer, because only a lamp of a file can be close enough to a surface to dazzle
    return LimitLight(color, 4, 2);
}

// Adds one lamp, with the usual formula of games (Cook-Torrance with GGX).
float3 AddLamp(float3 lamp, float3 lampColor, float3 normal, float3 eye, float3 diffuse, float3 mirror, float edge, float roughness)
{
    float3 halfway = normalize(lamp + eye);
    float normalLamp = saturate(dot(normal, lamp));
    float normalEye = max(dot(normal, eye), 0.001);
    float normalHalf = saturate(dot(normal, halfway));
    float alpha = roughness * roughness;
    float alphaSquare = alpha * alpha;

    // how many tiny mirrors of the surface face the right way: few when it is rough, so the highlight is wide and faint
    float spread = normalHalf * normalHalf * (alphaSquare - 1) + 1;
    float distribution = alphaSquare / (PI * spread * spread);
    // how many of them are not hidden by the others
    float shadow = 0.5 / max(lerp(2 * normalLamp * normalEye, normalLamp + normalEye, alpha), 0.001);
    // everything reflects more at a low angle, like a lake far away
    float3 fresnel = mirror + (edge - mirror) * pow(1 - saturate(dot(eye, halfway)), 5);

    return (diffuse * (1 - fresnel) / PI + fresnel * distribution * shadow) * lampColor * normalLamp;
}

// Adds one lamp on a brushed surface, whose tiny lines stretch the highlight across them.
// Does the same as AddLamp, with a roughness along the lines and another one across them.
float3 AddBrushedLamp(float3 lamp, float3 lampColor, float3 normal, float3 eye, float3 diffuse, float3 mirror, float edge, float3 along, float3 across, float2 alpha)
{
    float3 halfway = normalize(lamp + eye);
    float normalLamp = saturate(dot(normal, lamp));
    float normalEye = max(dot(normal, eye), 0.001);

    float both = alpha.x * alpha.y;
    float3 facing = float3(alpha.y * dot(along, halfway), alpha.x * dot(across, halfway), both * saturate(dot(normal, halfway)));
    float spread = both / max(dot(facing, facing), 0.0000001);
    float distribution = both * spread * spread / PI;
    float lampSide = normalEye * length(float3(alpha.x * dot(along, lamp), alpha.y * dot(across, lamp), normalLamp));
    float eyeSide = normalLamp * length(float3(alpha.x * dot(along, eye), alpha.y * dot(across, eye), normalEye));
    float shadow = 0.5 / max(lampSide + eyeSide, 0.001);
    float3 fresnel = mirror + (edge - mirror) * pow(1 - saturate(dot(eye, halfway)), 5);

    return (diffuse * (1 - fresnel) / PI + fresnel * distribution * shadow) * lampColor * normalLamp;
}

// Reflects the environment, with the approximation of Brian Karis instead of a precomputed table.
float3 ReflectEnvironment(float3 mirror, float edge, float roughness, float normalEye)
{
    float4 r = roughness * float4(-1, -0.0275, -0.572, 0.022) + float4(1, 0.0425, 1.04, -0.04);
    float a = min(r.x * r.x, exp2(-9.28 * normalEye)) * r.x + r.y;
    float2 scale = float2(-1.04, 1.04) * a + r.zw;
    return mirror * scale.x + edge * scale.y;
}

// Brings bright light back to what a screen can show, and leaves the other colors as they are.
// Follows the "PBR Neutral" curve of Khronos, made to show the true colors of a product.
float3 MapTone(float3 color)
{
    float darkest = min(color.r, min(color.g, color.b));
    float offset = darkest < 0.08 ? darkest - 6.25 * darkest * darkest : 0.04;
    color -= offset;
    float peak = max(color.r, max(color.g, color.b));
    float start = 0.76;
    float range = 1 - start;
    float newPeak = 1 - range * range / (max(peak, start) + range - start);
    float3 bright = color * newPeak / max(peak, 0.001);
    float white = 1 - 1 / (0.15 * (peak - newPeak) + 1);
    return peak < start ? color : lerp(bright, newPeak.xxx, white);
}

// Tells how much of the main lamp reaches a point, from 0 in the shadow to 1 in the light.
// The shadow map is a picture taken from the lamp, which holds distances instead of colors.
// A point that is farther than what the lamp saw in the same direction is behind something.
#define SHADOW_MAP_SIZE 1024

float GetLight(float3 position, float3 normal)
{
    // starts a little above the surface, because a surface would else cover itself where the map is not precise enough
    float4 place = mul(float4(position + normal * ShadowTexel * 2, 1), ShadowMatrix);
    float2 pixel = float2(place.x * 0.5 + 0.5, 0.5 - place.y * 0.5) * SHADOW_MAP_SIZE - 0.5;
    float2 corner = floor(pixel);
    float2 part = pixel - corner;

    // averages 25 answers, which turns the squares of the map into a soft border
    // gives less weight to the outer ones, so that the border slides smoothly from one pixel to the next
    // stays in the range of the map, so that the far ground is not behind an empty place
    float depth = min(place.z, 1) - 0.001;
    float light = 0;
    [unroll]
    for (int y = -2; y <= 2; y++)
    {
        [unroll]
        for (int x = -2; x <= 2; x++)
        {
            float2 weight = float2(x == -2 ? 1 - part.x : x == 2 ? part.x : 1, y == -2 ? 1 - part.y : y == 2 ? part.y : 1);
            float nearest = tex2D(ShadowSampler, (corner + float2(x, y) + 0.5) / SHADOW_MAP_SIZE).r;
            light += (depth > nearest ? 0 : 1) * weight.x * weight.y;
        }
    }

    return lerp(1, light / 16, ShadowStrength);
}

float2 PlaceMap(float4 uv, float4 turn, float3 move)
{
    float2 place = move.z > 0.5 ? uv.zw : uv.xy;
    return float2(dot(place, turn.xy), dot(place, turn.zw)) + move.xy;
}

// Gives the opacity of the separate image, whose place holds the direction of the lines on a brushed surface.
float GetOpacity(float4 uv)
{
    float4 turn = Anisotropy > 0 ? AnisotropyTurn : OpacityTurn;
    float3 move = Anisotropy > 0 ? AnisotropyMove : OpacityMove;
    float opacity = tex2D(OpacitySampler, PlaceMap(uv, turn, move)).g;
    return Anisotropy > 0 ? 1 : opacity;
}

// Reads the picture of what is behind the glass, at the place where the light comes out of it.
// A rough glass reads a smaller copy of the picture, which is blurred.
float3 ReadPicture(float3 position, float3 eye, float3 normal, float ior, float thickness, float roughness)
{
    float3 way = refract(-eye, normal, 1 / max(ior, 1));
    float4 end = float4(position + way * thickness, 1);
    float2 place = float2(dot(end, PictureRight), dot(end, PictureTop)) / max(dot(end, PictureDepth), 0.0001);
    float2 view = saturate(place * float2(0.5, -0.5) + 0.5);
    // bends the light less when the glass is close to air, so it also blurs less
    float level = roughness * saturate(ior * 2 - 2) * PictureLevels;
    float2 center = PictureArea.xy + view * PictureArea.zw;
    // mixes four places, because the pixels of a small copy would show as squares
    float2 apart = float2(ddx(center.x), ddy(center.y));
    apart = min(abs(apart), 0.002) * exp2(level) * 0.5 * saturate(level);
    float3 color = tex2Dbias(PictureSampler, float4(center + apart * float2(1, 0.4), 0, level)).rgb;
    color += tex2Dbias(PictureSampler, float4(center + apart * float2(-0.4, 1), 0, level)).rgb;
    color += tex2Dbias(PictureSampler, float4(center + apart * float2(-1, -0.4), 0, level)).rgb;
    color += tex2Dbias(PictureSampler, float4(center + apart * float2(0.4, -1), 0, level)).rgb;
    return ToLinear(color / 4);
}

// Gives what is seen through the glass: moved, blurred, and colored by the way inside.
float3 LookThrough(float3 position, float3 eye, float3 normal, float thickness, float roughness)
{
    // bends each color by its own angle
    float spread = (Ior - 1) * 0.025 * Dispersion;
    float3 color;
    color.r = ReadPicture(position, eye, normal, Ior - spread, thickness, roughness).r;
    color.g = ReadPicture(position, eye, normal, Ior, thickness, roughness).g;
    color.b = ReadPicture(position, eye, normal, Ior + spread, thickness, roughness).b;
    return color * exp(-Absorption * thickness);
}

// Gives the color that waves of light make when a part of them goes a longer way than the others.
// The way is in thousandths of a millimeter. The waves are summed up for the three kinds of cells of an eye.
float3 GetWaveColor(float way, float3 shift)
{
    float phase = 2 * PI * way;
    float square = phase * phase;
    float3 eye = float3(0.84659, 1.00022, 1.00112) * cos(float3(1.6810, 1.7953, 2.2084) * phase + shift)
                 * exp(-square * float3(0.0043278, 0.0093046, 0.0066121));
    // is the second top of the red cells, on the blue side
    eye.x += 0.15387 * cos(2.2399 * phase + shift.x) * exp(-square * 0.0045282);
    return float3(dot(eye, float3(3.2404542, -1.5371385, -0.4985314)),
                  dot(eye, float3(-0.9692660, 1.8760108, 0.0415560)),
                  dot(eye, float3(0.0556434, -0.2040259, 1.0572252)));
}

// Gives the color that a surface reflects under a film as thin as the one of a soap bubble, with the model of Belcour and Barla.
// A part of the light bounces on the top of the film, and a part on its bottom. The two meet again a little apart,
// so some colors grow and others vanish. It depends on the way through the film, hence on the side it is seen from.
float3 GetFilmMirror(float3 mirror, float normalEye, float thickness)
{
    // fades the film out when nearly nothing is left of it
    float ior = lerp(1, FilmIor, smoothstep(0, 30, thickness));
    float inside = 1 - (1 - normalEye * normalEye) / (ior * ior);
    float normalInside = sqrt(max(inside, 0));
    float low = pow(1 - normalEye, 5);

    // what bounces on the top of the film
    float top = pow((ior - 1) / (ior + 1), 2);
    top = top + (1 - top) * low;
    float through = 1 - top;
    // what bounces on the surface under it
    float3 root = sqrt(clamp(mirror + 0.0001, 0, 0.9999));
    float3 baseIor = (1 + root) / (1 - root);
    float3 bottom = (baseIor - ior) / (baseIor + ior);
    bottom *= bottom;
    bottom = bottom + (1 - bottom) * pow(1 - normalInside, 5);

    float way = 2 * ior * thickness * 0.001 * normalInside;
    float3 shift = PI + (baseIor < ior ? PI : 0);
    float3 both = clamp(top * bottom, 0.00001, 0.9999);
    float3 loop = sqrt(both);
    float3 sum = through * through * bottom / (1 - both);
    float3 wave = (sum - through) * loop;
    float3 color = top + sum + wave * 2 * GetWaveColor(way, shift);
    color += wave * loop * 2 * GetWaveColor(2 * way, 2 * shift);
    color = inside < 0 ? 1 : saturate(color);
    // takes away what a low angle adds, because the formulas of the light add it again
    float lowest = min(low, 0.9999);
    return saturate((color - lowest) / (1 - lowest));
}

// Adds the light of one lamp on the fibers of a fabric, with the formulas of Charlie (Sony) and Neubelt.
// The fibers stand up, so they shine where the surface turns away from the eye, unlike a mirror.
float3 AddFiberLamp(float3 lamp, float3 lampColor, float3 normal, float3 eye, float roughness)
{
    float normalLamp = saturate(dot(normal, lamp));
    float normalEye = saturate(dot(normal, eye));
    float normalHalf = saturate(dot(normal, normalize(lamp + eye)));
    float sharpness = 1 / (roughness * roughness);
    float distribution = (2 + sharpness) * pow(max(1 - normalHalf * normalHalf, 0.0078125), sharpness * 0.5) / (2 * PI);
    float shadow = saturate(1 / max(4 * (normalLamp + normalEye - normalLamp * normalEye), 0.001));
    return lampColor * normalLamp * distribution * shadow;
}

// Puts a layer of short fibers over a surface, as on velvet. It gets the light that the lamps give to the fibers.
float3 AddSheen(float3 under, float3 color, float roughness, float3 lamps, float3 normal, float3 eye, float occlusion)
{
    float normalEye = saturate(dot(normal, eye));
    // is how much of the light of a whole room the fibers send to the eye, with the approximation of three.js
    float2 low = float2((-339.2 * roughness + 161.4) * roughness - 25.9, (44 * roughness - 23.7) * roughness + 3.26);
    float2 high = float2((-8.48 * roughness + 14.3) * roughness - 9.95, (1.97 * roughness - 3.27) * roughness + 0.72);
    float2 curve = roughness < 0.25 ? low : high;
    float sent = saturate(exp(curve.x * normalEye + curve.y) + 0.1 * max(roughness - 0.25, 0));

    float3 light = lamps + GetAmbient(normal) * sent * occlusion;
    // darkens the surface under the fibers, because the light that they send back does not reach it
    return under * (1 - max(color.r, max(color.g, color.b)) * sent) + light * color;
}

// Puts a layer of varnish over a surface, as on the paint of a car. It gets the light of the lamps that the varnish reflects.
// It reflects 4 % in white, and more at a low angle. What it reflects does not reach the surface under it.
static const float3 CoatMirror = float3(0.04, 0.04, 0.04);

float3 AddCoat(float3 under, float coat, float roughness, float3 lamps, float3 normal, float3 eye, float occlusion)
{
    float normalEye = saturate(dot(normal, eye));
    float3 light = lamps + ReflectEnvironment(CoatMirror, 1, roughness, normalEye) * GetReflection(reflect(-eye, normal), roughness) * occlusion;
    float lost = 0.04 + 0.96 * pow(1 - normalEye, 5);
    return under * (1 - coat * lost) + light * coat;
}

// Shades all the kinds of surface. The compiler removes what the other kinds need, because the kind is written in the code.
#define SOLID 0
#define GLASS 1
#define LEAF 2
#define SKIN 3

// Splits the light that is scattered inside: what comes back, what comes out on the other side,
// and how far each color goes around the edge of a shadow. Follows the draft of KHR_materials_scatter.
void ScatterInside(float3 color, float depth, out float3 front, out float3 back, out float3 soft)
{
    float forward = (1 + ScatterDirection) / 2;
    front = color * (1 - forward);
    back = color * forward;
    soft = 0;
    // is a thin wall without a depth
    [branch]
    if (Thickness > 0)
    {
        // finds how much one meeting inside keeps of each color, from the color that is seen after many of them
        float3 lost = saturate(4.09712 + 4.20863 * color - sqrt(9.59217 + 41.6808 * color + 17.7126 * color * color));
        lost *= lost;
        float3 kept = (1 - lost) / (1 - ScatterDirection * lost);
        float3 met = Absorption * depth;
        // is how fast the scattered light fades inside, with the usual approximation of a dense matter
        float3 fade = met * sqrt(3 * saturate(1 - kept) * saturate(1 - kept * ScatterDirection));
        float3 crossed = exp(-fade) * forward;
        color *= 1 - exp(-met);
        front = color * (1 - crossed);
        back = color * crossed;
        // goes far around the edge in a small or clear thing, and stops at once in a large or dense one
        soft = 0.5 * saturate(1 / max(fade, 0.001));
    }
}

float4 Shade(PixelInput input, int kind)
{
    // 1. what is the surface here?
    float4 image = tex2D(BaseSampler, PlaceMap(input.Uv, BaseTurn, BaseMove));
    float alpha = image.a * BaseColor.a * GetOpacity(input.Uv);
    clip(alpha - AlphaCutoff);
    float3 base = ToLinear(image.rgb) * ToLinear(input.Color.rgb) * BaseColor.rgb;
    float4 surface = tex2D(RoughSampler, PlaceMap(input.Uv, RoughTurn, RoughMove));
    // reads both in the same image for glass, which only glTF has
    float metallic = saturate((kind == GLASS || kind == SKIN ? surface.b : tex2D(MetalSampler, PlaceMap(input.Uv, MetalTurn, MetalMove)).b) * Metallic);
    // keeps a little roughness, because a perfect mirror would show a lamp as a single pixel
    float roughness = clamp(surface.g * Roughness, 0.045, 1);
    float occlusion = lerp(1, tex2D(OcclusionSampler, PlaceMap(input.Uv, OcclusionTurn, OcclusionMove)).r, OcclusionStrength);
    float3 emissive = ToLinear(tex2D(EmissiveSampler, PlaceMap(input.Uv, EmissiveTurn, EmissiveMove)).rgb) * Emissive;

    float3 eye = normalize(EyePosition - input.WorldPosition);
    float3 normal = FaceEye(normalize(input.Normal), input.WorldPosition, eye);
    float keyLight = GetLight(input.WorldPosition, normal);
    // follows the smooth surface, because varnish fills the relief under it
    float3 coatNormal = normal;
    if (kind != SKIN)
    {
        float2 coatUv = PlaceMap(input.Uv, CoatNormalTurn, CoatNormalMove);
        coatNormal = BendNormal(normal, input.WorldPosition, coatUv, tex2D(CoatNormalSampler, coatUv).xyz, CoatNormalScale);
    }

    float2 normalUv = PlaceMap(input.Uv, NormalTurn, NormalMove);
    normal = BendNormal(normal, input.WorldPosition, normalUv, tex2D(NormalSampler, normalUv).xyz, NormalScale);

    // metal reflects with its color and scatters nothing, the rest reflects about 4 % in white and scatters its color
    float3 diffuse = base * (1 - metallic);
    float specular = Specular;
    float3 specularColor = SpecularColor;
    float3 fibers = 0;
    float fiberRoughness = 1;
    if (kind == SOLID)
    {
        // reads the fibers of a fabric, or the reflections of a surface without fibers, which share their places
        float3 colorImage = ToLinear(tex2D(SheenColorSampler, PlaceMap(input.Uv, SheenColorTurn, SheenColorMove)).rgb);
        float strengthImage = tex2D(SheenRoughSampler, PlaceMap(input.Uv, SheenRoughTurn, SheenRoughMove)).a;
        bool hasFibers = Sheen.r + Sheen.g + Sheen.b > 0;
        fibers = Sheen * colorImage;
        // keeps the formulas away from the smooth fibers, where they are not valid
        fiberRoughness = clamp(SheenRoughness * strengthImage, 0.07, 1);
        specular *= hasFibers ? 1 : strengthImage;
        specularColor *= hasFibers ? 1 : colorImage;
    }

    float3 mirror = lerp(min(pow((Ior - 1) / (Ior + 1), 2) * specularColor, 1) * specular, base, metallic);
    // is what it reflects at a low angle, where all the surfaces are white mirrors
    float edge = lerp(specular, 1, metallic);

    // 2. and 3. what light does it get, and how much reaches the eye?
    float normalEye = saturate(dot(normal, eye));
    float film = saturate(Film * tex2D(FilmSampler, PlaceMap(input.Uv, FilmTurn, FilmMove)).r);
    float thickness = lerp(ThinnestFilm, ThickestFilm, tex2D(FilmThicknessSampler, PlaceMap(input.Uv, FilmThicknessTurn, FilmThicknessMove)).g);
    // is left out on the other surfaces, because the formula is long
    [branch]
    if (film > 0)
    {
        float3 filmMirror = GetFilmMirror(mirror, normalEye, thickness);
        mirror = lerp(mirror, filmMirror, film);
        // scatters less, because what the film reflects does not reach the surface
        diffuse *= 1 - film * max(filmMirror.r, max(filmMirror.g, filmMirror.b));
    }

    float3 reflected = ReflectEnvironment(mirror, edge, roughness, normalEye);
    float3 through = 0;
    // is what comes out on the other side of a leaf, or of something that scatters the light inside
    float3 leaf = 0;
    float3 inside = 0;
    float3 soft = 0;
    if (kind == GLASS || kind == SKIN)
    {
        float transmission = saturate(Transmission * tex2D(TransmissionSampler, PlaceMap(input.Uv, TransmissionTurn, TransmissionMove)).r);
        float depth = Thickness * tex2D(ThicknessSampler, PlaceMap(input.Uv, ThicknessTurn, ThicknessMove)).g;
        float kept = 1 - saturate(max(reflected.r, max(reflected.g, reflected.b)));
        through = diffuse * LookThrough(input.WorldPosition, eye, normal, depth, roughness) * transmission * kept;
        if (kind == SKIN)
        {
            float scatter = saturate(Scatter * tex2D(ScatterSampler, PlaceMap(input.Uv, ScatterTurn, ScatterMove)).a);
            float3 color = ScatterColor * ToLinear(tex2D(ScatterColorSampler, PlaceMap(input.Uv, ScatterColorTurn, ScatterColorMove)).rgb) * scatter;
            ScatterInside(color, depth, inside, leaf, soft);
            inside *= transmission * (1 - metallic);
            leaf *= transmission * (1 - metallic);
            // is clear in a volume as far as its depth allows, and in a thin wall as far as it does not scatter
            through *= Thickness > 0 ? 1 : 1 - scatter;
        }

        diffuse *= 1 - transmission;
    }

    // finds the lines of a brushed surface along the image
    float3 right;
    float3 top;
    GetAxes(normal, input.WorldPosition, input.Uv.xy, right, top);
    float3 lines = tex2D(OpacitySampler, PlaceMap(input.Uv, AnisotropyTurn, AnisotropyMove)).rgb;
    lines.xy = lines.xy * 2 - 1;
    float2 heading = float2(lines.x * AnisotropyDirection.x - lines.y * AnisotropyDirection.y, lines.x * AnisotropyDirection.y + lines.y * AnisotropyDirection.x);
    float3 along = right * heading.x + top * heading.y;
    along -= normal * dot(normal, along);
    float size = length(along);

    float3 reflectionNormal = normal;
    // needs a direction, which a model without coordinates does not have
    bool isBrushed = Anisotropy > 0 && size > 0.0001;
    along = isBrushed ? along / max(size, 0.0001) : right;
    float3 across = cross(normal, along);
    float strength = isBrushed ? saturate(Anisotropy * lines.z) : 0;
    float2 spread = float2(lerp(roughness * roughness, 1, strength * strength), roughness * roughness);
    if (isBrushed)
    {
        // stretches the reflection of the room, by turning the normal to the eye around the lines
        float bend = 1 - strength * (1 - roughness);
        bend *= bend;
        float3 bent = cross(cross(across, eye), across);
        reflectionNormal = normalize(lerp(bent, normal, bend * bend));
    }

    float coat = 0;
    float coatRoughness = 1;
    if (kind != SKIN)
    {
        coat = saturate(Coat * tex2D(CoatSampler, PlaceMap(input.Uv, CoatTurn, CoatMove)).r);
        coatRoughness = clamp(CoatRoughness * tex2D(CoatRoughSampler, PlaceMap(input.Uv, CoatRoughTurn, CoatRoughMove)).g, 0.045, 1);
    }

    // splits the scattered light of a leaf: a part comes back, and a part comes out on the other side
    if (kind == LEAF)
    {
        float leaves = saturate(Leaf * tex2D(LeafSampler, PlaceMap(input.Uv, LeafTurn, LeafMove)).a);
        leaf = LeafColor * ToLinear(tex2D(LeafColorSampler, PlaceMap(input.Uv, LeafColorTurn, LeafColorMove)).rgb) * leaves * (1 - metallic);
        diffuse *= 1 - leaves;
    }

    float3 light = 0;
    float3 fiberLight = 0;
    float3 coatLight = 0;
    [loop]
    for (int i = 0; i < LAMP_COUNT; i++)
    {
        [branch]
        if (i < LampCount)
        {
            float3 lamp;
            float3 open = GetLamp(i, input.WorldPosition, lamp);
            // casts shadows with the first one only
            float3 color = i == 0 ? open * keyLight : open;
            [branch]
            if (isBrushed)
            {
                light += AddBrushedLamp(lamp, color, normal, eye, diffuse, mirror, edge, along, across, spread);
            }
            else
            {
                light += AddLamp(lamp, color, normal, eye, diffuse, mirror, edge, roughness);
            }

            if (kind == SOLID)
            {
                [branch]
                if (Sheen.r + Sheen.g + Sheen.b > 0)
                {
                    fiberLight += AddFiberLamp(lamp, color, normal, eye, fiberRoughness);
                }
            }

            if (kind == SKIN)
            {
                // softens the edge of the shadow by as much as the light goes around it
                float3 shadow = i == 0 ? lerp(keyLight, 1, soft) : 1;
                light += inside * open * shadow * saturate((dot(normal, lamp) + soft) / ((1 + soft) * (1 + soft))) / PI;
            }

            if (kind == LEAF || kind == SKIN)
            {
                // ignores the shadow, because a leaf always hides the lamp from its own other side
                light += leaf * open * saturate(-dot(normal, lamp)) / PI;
            }

            if (kind != SKIN)
            {
                [branch]
                if (Coat > 0)
                {
                    coatLight += AddLamp(lamp, color, coatNormal, eye, float3(0, 0, 0), CoatMirror, 1, coatRoughness);
                }
            }
        }
    }

    light += ((diffuse + inside) * GetAmbient(normal) + leaf * GetAmbient(-normal)) * occlusion;
    light += reflected * GetReflection(reflect(-eye, reflectionNormal), roughness) * occlusion;
    if (kind == SOLID)
    {
        light = AddSheen(light, fibers, fiberRoughness, fiberLight, normal, eye, occlusion);
    }

    // limits what glows by itself, because a file can ask for a light of 1,500, which dazzles in a dark room
    light += LimitLight(emissive, 1, 0.5);
    if (kind != SKIN)
    {
        light = AddCoat(light, coat, coatRoughness, coatLight, coatNormal, eye, occlusion);
        through *= 1 - coat * (0.04 + 0.96 * pow(1 - saturate(dot(coatNormal, eye)), 5));
    }

    // 4. how to show it on a screen?
    // adds the picture at the end, because its colors are already the ones of the screen
    float3 color = Unlit > 0.5 ? ToScreen(base * Light) : ToScreen(MapTone(light * Light) + through);

    // shows one ingredient instead, to see what the maps hold
    // keeps its true hue, and only follows the strength of the light
    float dim = ToScreen(Light).g;
    color = Channel > 0.5 ? ToScreen(base) : color;
    color = Channel > 1.5 ? normal * 0.5 + 0.5 : color;
    color = Channel > 2.5 ? metallic.xxx : color;
    color = Channel > 3.5 ? roughness.xxx : color;
    color = Channel > 4.5 ? occlusion.xxx : color;
    color = Channel > 5.5 ? ToScreen(emissive) : color;
    color *= Channel > 0.5 ? dim : 1;
    // mixes amber in, and follows the light, so that the mark never dazzles
    color = lerp(color, float3(1, 0.6, 0.15) * dim, Highlight * 0.5);
    return float4(color, alpha);
}

float4 ShadePixel(PixelInput input) : COLOR0
{
    return Shade(input, SOLID);
}

float4 ShadeGlass(PixelInput input) : COLOR0
{
    return Shade(input, GLASS);
}

float4 ShadeLeaf(PixelInput input) : COLOR0
{
    return Shade(input, LEAF);
}

float4 ShadeSkin(PixelInput input) : COLOR0
{
    return Shade(input, SKIN);
}

// Draws the picture of the lamp: each pixel holds the distance of what the lamp sees first.
struct DepthPixel
{
    float4 Position : SV_POSITION;
    float4 Uv : TEXCOORD0;
    float Depth : TEXCOORD1;
};

DepthPixel PlaceForLamp(VertexInput input)
{
    DepthPixel output;
    // takes the matrix of the camera, which holds the one of the lamp here
    // ShadowMatrix cannot be used: the compiler cuts its last column, because the pixels do not need it
    output.Position = mul(input.Position, WorldViewProjection);
    output.Uv = float4(input.Uv, input.SecondUv);
    output.Depth = output.Position.z;
    return output;
}

float4 StoreDepth(DepthPixel input) : COLOR0
{
    // cuts the leaves out here too, or a plant would have the shadow of its cards
    float alpha = tex2D(BaseSampler, PlaceMap(input.Uv, BaseTurn, BaseMove)).a * BaseColor.a * GetOpacity(input.Uv);
    clip(alpha - AlphaCutoff);
    return float4(input.Depth, 0, 0, 1);
}

struct GroundPixel
{
    float4 Position : SV_POSITION;
    float3 WorldPosition : TEXCOORD0;
};

GroundPixel PlaceGround(float4 position : POSITION0)
{
    GroundPixel output;
    output.WorldPosition = GroundCenter + position.xyz * GroundRadius;
    output.Position = mul(float4(output.WorldPosition, 1), WorldViewProjection);
    return output;
}

// Lights the ground around the model, and fades out so that it has no visible border.
float4 ShadeGround(GroundPixel input) : COLOR0
{
    float light = GetLight(input.WorldPosition, float3(0, 1, 0));
    float fade = saturate(1 - length(input.WorldPosition - GroundCenter) / GroundRadius);
    // keeps a little light in the shadow, which the other lamps give
    float3 strength = lerp(0.25, 1, light);
    [branch]
    if (GroundLamps > 0.5)
    {
        strength = 0.25;
        [loop]
        for (int i = 0; i < LAMP_COUNT; i++)
        {
            [branch]
            if (i < LampCount)
            {
                float3 lamp;
                float3 color = GetLamp(i, input.WorldPosition, lamp);
                strength += color * saturate(lamp.y) * (i == 0 ? light : 1) * 0.25;
            }
        }

        // stays calm close to a lamp
        strength = strength / (1 + strength * 0.25);
    }

    return float4(GroundColor * strength, smoothstep(0, 1, fade));
}

technique Material
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceVertex();
        PixelShader = compile ps_3_0 ShadePixel();
    }
}

technique Glass
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceVertex();
        PixelShader = compile ps_3_0 ShadeGlass();
    }
}

technique Leaves
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceVertex();
        PixelShader = compile ps_3_0 ShadeLeaf();
    }
}

technique Skin
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceVertex();
        PixelShader = compile ps_3_0 ShadeSkin();
    }
}

technique ShadowMap
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceForLamp();
        PixelShader = compile ps_3_0 StoreDepth();
    }
}

technique Ground
{
    pass Main
    {
        VertexShader = compile vs_3_0 PlaceGround();
        PixelShader = compile ps_3_0 ShadeGround();
    }
}
