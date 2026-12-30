using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>One point of a surface. The normal map follows from the heights, so relief, colour and gloss always agree.</summary>
    internal struct SurfacePoint
    {
        public Color Colour;
        public float Height;    // metres
        public float Smooth, Metal;
        public float Coat;      // clear coat, 0 where the paint is gone
        public float Matt;      // takes the shine off the clear coat, from 0 to 1
        public Color Glow;
    }

    /// <summary>Noise that repeats, worked out once and then only looked up. That is what keeps the loading time short.</summary>
    internal sealed class NoiseField
    {
        private const int Size = 256;
        private readonly float[] values = new float[Size * Size];

        public NoiseField(Func<float, float, float> source)
        {
            Parallel.For(0, Size, y =>
            {
                for (int x = 0; x < Size; x++) values[y * Size + x] = source((x + 0.5f) / Size, (y + 0.5f) / Size);
            });
        }

        /// <summary>Repeats after 1 in both directions.</summary>
        public float At(float u, float v)
        {
            u = u * Size - 0.5f;
            v = v * Size - 0.5f;
            int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
            float fx = u - x, fy = v - y;
            int left = x & (Size - 1), right = (x + 1) & (Size - 1), low = (y & (Size - 1)) * Size, high = ((y + 1) & (Size - 1)) * Size;
            float a = values[low + left] + (values[low + right] - values[low + left]) * fx;
            float b = values[high + left] + (values[high + right] - values[high + left]) * fx;
            return a + (b - a) * fy;
        }
    }

    /// <summary>The textures of one material, made from a function that describes the surface.</summary>
    internal sealed class SurfaceTextures
    {
        public Texture2D Colour, Normal, Mask, Coat, Glow;

        /// <param name="metres">Size of the whole texture on a wall, for the slope of the relief.</param>
        /// <param name="at">Describes the surface at u, v from 0 to 1. Runs on several threads, so it may only calculate.</param>
        /// <param name="glow">Also make the glow, at half size.</param>
        /// <param name="coat">Also make the clear coat, at half size.</param>
        public static SurfaceTextures Make(string name, int size, Vector2 metres, bool repeatU, bool glow, bool coat, Func<float, float, SurfacePoint> at, List<Object> assets)
        {
            Color32[] colour = new Color32[size * size], mask = new Color32[size * size], normal = new Color32[size * size];
            float[] height = new float[size * size];
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    SurfacePoint point = at((x + 0.5f) / size, (y + 0.5f) / size);
                    height[i] = point.Height;
                    colour[i] = new Color(point.Colour.r, point.Colour.g, point.Colour.b, 1f);
                    mask[i] = new Color(point.Metal, 1f, 0f, point.Smooth);
                }
            });

            float perMetreX = size * 0.5f / metres.x, perMetreY = size * 0.5f / metres.y;
            Parallel.For(0, size, y =>
            {
                int below = (y + size - 1) % size * size, above = (y + 1) % size * size;
                for (int x = 0; x < size; x++)
                {
                    int left = repeatU ? (x + size - 1) % size : Mathf.Max(x - 1, 0), right = repeatU ? (x + 1) % size : Mathf.Min(x + 1, size - 1);
                    Vector3 n = new Vector3((height[y * size + left] - height[y * size + right]) * perMetreX, (height[below + x] - height[above + x]) * perMetreY, 1f).normalized;
                    float nx = n.x * 0.5f + 0.5f;
#if UNITY_ANDROID && !UNITY_EDITOR
                    const bool packed = true;       // the same two ways of storing a normal as in CmvrCaveKit.MakeSurface
#else
                    const bool packed = false;
#endif
                    normal[y * size + x] = new Color(nx, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, packed ? nx : 1f);
                }
            });

            SurfaceTextures made = new SurfaceTextures
            {
                Colour = Upload(name + " colour", size, repeatU, false, colour, assets),
                Normal = Upload(name + " normal", size, repeatU, true, normal, assets),
                Mask = Upload(name + " metal and gloss", size, repeatU, true, mask, assets)
            };
            if (!glow && !coat) return made;

            int half = size / 2;
            Color32[] coating = new Color32[half * half], light = new Color32[half * half];
            Parallel.For(0, half, y =>
            {
                for (int x = 0; x < half; x++)
                {
                    SurfacePoint point = at((x + 0.5f) / half, (y + 0.5f) / half);
                    coating[y * half + x] = new Color(point.Coat, 1f - point.Matt, 0f, 1f);
                    light[y * half + x] = point.Glow;
                }
            });
            if (coat) made.Coat = Upload(name + " clear coat", half, repeatU, true, coating, assets);
            if (glow) made.Glow = Upload(name + " glow", half, repeatU, false, light, assets);
            return made;
        }

        private static Texture2D Upload(string name, int size, bool repeatU, bool linear, Color32[] pixels, List<Object> assets)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = name,
                wrapModeU = repeatU ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                wrapModeV = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = linear ? 1 : 4
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            assets.Add(texture);
            return texture;
        }

        public void PutOn(Material material)
        {
            Put(material, "_BaseMap", Colour, null);
            Put(material, "_BumpMap", Normal, "_NORMALMAP");
            Put(material, "_MetallicGlossMap", Mask, "_METALLICSPECGLOSSMAP");
            if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", 1f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 1f);     // the mask holds the real value
            if (Glow == null) return;
            Put(material, "_EmissionMap", Glow, "_EMISSION");
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.white);
        }

        internal static void Put(Material material, string property, Texture texture, string keyword)
        {
            if (!material.HasProperty(property)) return;
            material.SetTexture(property, texture);
            if (keyword != null) material.EnableKeyword(keyword);
        }
    }

    /// <summary>
    /// What the surfaces of the curved mine look like: steel, timber, paint, polished metal, rock strata, wet floor.
    /// Every surface carries dirt or wear. The functions only calculate, so they can run on several threads.
    /// </summary>
    internal sealed class MineSurfaces
    {
        public const float TileLength = 1.6f;                       // metres before a strip repeats

        private static readonly Color Rust = new Color(0.44f, 0.21f, 0.09f), Dust = new Color(0.33f, 0.3f, 0.26f);
        private readonly NoiseField cloud, grain, stones, tones;

        public MineSurfaces()
        {
            cloud = new NoiseField((u, v) => (CmvrCaveKit.TileFbm(u, v, 4, 5, 211) - 0.5f) * 1.7f + 0.5f);
            grain = new NoiseField((u, v) => CmvrCaveKit.TileFbm(u, v, 32, 3, 223));
            stones = new NoiseField((u, v) => CmvrCaveKit.Worley(u, v, 8, 227, out _));
            tones = new NoiseField((u, v) => { CmvrCaveKit.Worley(u, v, 8, 227, out float tone); return tone; });
        }

        private static float Ramp(float low, float high, float value)
        {
            float t = Mathf.Clamp01((value - low) / (high - low));
            return t * t * (3f - 2f * t);
        }

        private static Color Grey(float value) { return new Color(value, value, value); }

        /// <summary>A strip of the shared texture.</summary>
        /// <param name="x">Metres from the left edge of the strip.</param>
        /// <param name="f">The same from 0 to 1.</param>
        /// <param name="v">Along the strip, from 0 to 1. Repeats, so it may only be multiplied by whole numbers.</param>
        public SurfacePoint Strip(MineFinish.Strip strip, float x, float f, float v)
        {
            float a = x / TileLength;
            switch (strip)
            {
                case MineFinish.Strip.Coal: return Broken(a, v, new Color(0.16f, 0.165f, 0.18f), 0.62f);
                case MineFinish.Strip.Rock: return Broken(a + 0.4f, v, new Color(0.44f, 0.41f, 0.36f), 0.24f);
                case MineFinish.Strip.Armour: return Armour(a, f, v);
                case MineFinish.Strip.Dark: return Steel(a + 0.23f, v, new Color(0.23f, 0.235f, 0.25f), 0.69f, 0.46f);
                case MineFinish.Strip.Steel: return Steel(a, v, new Color(0.42f, 0.43f, 0.45f), 0.55f, 0.6f);
                case MineFinish.Strip.Timber: return Timber(a, f, v);
                case MineFinish.Strip.Rail: return Rail(a, f, v);
                case MineFinish.Strip.Polish: return Polish(a, v);
                case MineFinish.Strip.Smooth: return Smooth(a, v);
                default: return Paint(a, v, Color.white, 0f, 0.18f, 0.75f);
            }
        }

        private SurfacePoint Steel(float a, float v, Color clean, float rustFrom, float smooth)
        {
            float rust = Ramp(rustFrom, rustFrom + 0.16f, 0.6f * cloud.At(a * 2f, v * 2f) + 0.4f * cloud.At(a * 7f, v * 7f));
            float mottle = grain.At(a * 3f, v * 3f), scratch = Ramp(0.62f, 0.76f, grain.At(a * 7f, v)) * (1f - rust);
            float pit = Ramp(0.34f, 0.24f, grain.At(a * 5f, v * 5f)) * rust;
            Color steel = clean * (0.78f + 0.44f * mottle) + Grey(0.12f) * scratch;
            return new SurfacePoint
            {
                Colour = Color.Lerp(steel, Rust * (0.65f + 0.7f * cloud.At(a * 5f, v * 5f)), rust),
                Height = rust * 0.0007f + mottle * 0.0005f - pit * 0.0006f - scratch * 0.0002f,
                Smooth = Mathf.Lerp(smooth * (0.8f + 0.35f * mottle) + scratch * 0.12f, 0.17f, rust),
                Metal = Mathf.Lerp(0.8f, 0.1f, rust)
            };
        }

        // The head of the rail is polished by the wheels. The rest is rusty and oily.
        private SurfacePoint Rail(float a, float f, float v)
        {
            float edge = Mathf.Min(f - MineFinish.RailHeadFrom, MineFinish.RailHeadTo - f) + (cloud.At(a * 6f, v * 6f) - 0.5f) * 0.05f;
            float head = Ramp(0f, 0.045f, edge), smudge = cloud.At(a * 3f, v * 5f), line = grain.At(a * 9f, v);
            SurfacePoint side = Steel(a, v, new Color(0.3f, 0.29f, 0.28f), 0.36f, 0.42f);
            return new SurfacePoint
            {
                Colour = Color.Lerp(side.Colour * 0.8f, Grey(0.66f + 0.14f * line), head),
                Height = side.Height * (1f - head) + line * 0.00008f * head,
                Smooth = Mathf.Lerp(side.Smooth, 0.88f - 0.22f * smudge, head),
                Metal = Mathf.Lerp(side.Metal, 1f, head)
            };
        }

        private SurfacePoint Polish(float a, float v)
        {
            float smudge = Ramp(0.4f, 0.8f, cloud.At(a * 3f, v * 3f)), pit = Ramp(0.66f, 0.74f, cloud.At(a * 8f, v * 8f)), line = grain.At(a * 8f, v);
            return new SurfacePoint
            {
                Colour = Color.Lerp(Grey(0.8f + 0.12f * line) * (1f - 0.3f * smudge), Rust, pit * 0.7f),
                Height = line * 0.00005f - pit * 0.0002f,
                Smooth = 0.9f - 0.24f * smudge - 0.4f * pit,
                Metal = 1f - 0.6f * pit
            };
        }

        private SurfacePoint Smooth(float a, float v)
        {
            float grime = Ramp(0.35f, 0.85f, cloud.At(a * 3f, v * 3f));
            return new SurfacePoint { Colour = Grey(0.97f - 0.3f * grime), Height = grime * 0.0001f, Smooth = 0.86f - 0.4f * grime };
        }

        private SurfacePoint Timber(float a, float f, float v)
        {
            float bend = cloud.At(a, v), year = Mathf.Sin((f * 15f + bend * 5f) * Mathf.PI) * 0.5f + 0.5f, fibre = grain.At(a * 6f, v);
            float across = f * 4f + bend * 0.5f, crack = Ramp(0.06f, 0.015f, Mathf.Abs(across - Mathf.Round(across))) * Ramp(0.5f, 0.62f, cloud.At(a * 2f + 0.3f, v * 2f));
            float stain = Ramp(0.5f, 0.8f, cloud.At(a * 3f + 0.6f, v * 2f));
            float tone = (0.66f + 0.3f * year + 0.5f * (fibre - 0.5f)) * (1f - 0.65f * crack) * (1f - 0.35f * stain);
            return new SurfacePoint
            {
                Colour = new Color(0.56f, 0.41f, 0.26f) * tone,
                Height = year * 0.0005f + fibre * 0.0008f - crack * 0.0025f,
                Smooth = 0.12f + 0.12f * year + 0.1f * stain
            };
        }

        private SurfacePoint Armour(float a, float f, float v)
        {
            float wire = Mathf.Sin((f * 6f + v * 64f) * Mathf.PI * 2f) * 0.5f + 0.5f, tar = cloud.At(a * 3f, v * 3f);
            return new SurfacePoint
            {
                Colour = Color.Lerp(Grey(0.2f + 0.14f * wire), Dust * 0.8f, Ramp(0.55f, 0.85f, tar) * 0.7f),
                Height = wire * 0.0011f,
                Smooth = 0.24f + 0.3f * wire * (1f - tar),
                Metal = 0.3f * wire
            };
        }

        private SurfacePoint Broken(float a, float v, Color colour, float smooth)
        {
            float distance = stones.At(a * 2f, v * 2f), tone = tones.At(a * 2f, v * 2f), layer = grain.At(a, v * 3f), dirt = cloud.At(a * 2f, v * 2f);
            float edge = Ramp(0.42f, 0.75f, distance);
            return new SurfacePoint
            {
                Colour = colour * ((0.7f + 0.45f * tone + 0.4f * (layer - 0.5f)) * (1f - 0.45f * edge)),
                Height = -distance * 0.006f + layer * 0.002f,
                Smooth = smooth * (0.5f + 0.7f * tone) * (1f - 0.5f * dirt * edge)
            };
        }

        /// <param name="edge">More wear, from 0 to 1, for example at the edge of a board.</param>
        /// <param name="grime">How much coal dust sticks to it.</param>
        /// <param name="wear">How much paint is gone, from 0 to 1. Signs have little wear, so that they can be read.</param>
        public SurfacePoint Paint(float a, float v, Color colour, float edge, float grime, float wear)
        {
            float spots = 0.45f * cloud.At(a * 3f, v * 3f) + 0.55f * cloud.At(a * 11f, v * 11f) + 0.24f * edge, gone = Mathf.Lerp(0.98f, 0.7f, wear);
            float chip = Ramp(gone, gone + 0.03f, spots), bare = Ramp(gone + 0.05f, gone + 0.12f, spots);
            float scratch = Ramp(0.7f, 0.76f, grain.At(a * 5f, v * 2f)) * 0.35f, dirt = grime * (0.4f + 1.2f * cloud.At(a * 2f + 0.5f, v * 2f));
            Color below = Color.Lerp(Rust * 0.8f, Rust * (0.7f + 0.6f * cloud.At(a * 6f, v * 6f)), bare);
            Color paint = Color.Lerp(colour * (1f - 0.25f * scratch), Dust, Mathf.Clamp01(dirt));
            return new SurfacePoint
            {
                Colour = Color.Lerp(paint, below, chip),
                Height = (1f - chip) * 0.0006f + bare * 0.0003f - scratch * 0.0001f,
                Smooth = Mathf.Lerp(0.6f - 0.3f * dirt - 0.2f * scratch, 0.2f, chip),
                Metal = 0.35f * chip * (1f - bare),
                Coat = Mathf.Clamp01((1f - chip) * (1f - 0.7f * dirt - 0.5f * scratch))
            };
        }

        /// <summary>Lamp glass: smooth, with some dust.</summary>
        public SurfacePoint Glass(float a, float v, Color colour)
        {
            float dirt = Ramp(0.45f, 0.95f, cloud.At(a * 2f, v * 2f));
            return new SurfacePoint { Colour = Color.Lerp(colour, Dust, dirt * 0.4f), Smooth = 0.94f - 0.5f * dirt, Coat = 0f };
        }

        // ------------------------------------------------------------------
        //  Rock
        // ------------------------------------------------------------------
        /// <summary>The ribs: beds of coal with bands of shale and thin bright layers. v is the height.</summary>
        public SurfacePoint Strata(float u, float v)
        {
            // Beds of unequal thickness, broken by a few joints. With many joints they would look like a wall of stones.
            float wave = v + (cloud.At(u, v) - 0.5f) * 0.09f, bed = wave * 9f + 0.5f * Mathf.Sin(wave * 4f * Mathf.PI) + 0.1f * Mathf.Sin(wave * 6f * Mathf.PI + 1f);
            int number = Mathf.FloorToInt(bed);
            float within = bed - number, kind = CmvrCaveKit.Hash01(((number % 9) + 9) % 9, 3, 241);
            float distance = stones.At(u + kind, v * 3f), tone = tones.At(u + kind, v * 3f), layer = grain.At(u, v * 3f);
            float joint = Ramp(0.5f, 0.78f, distance) * Ramp(0.45f, 0.7f, cloud.At(u * 2f, v * 2f + 0.4f)), parting = Mathf.Min(Ramp(0f, 0.09f, within), Ramp(1f, 0.93f, within));
            bool shale = kind > 0.66f;
            Color rock = shale ? new Color(0.33f, 0.3f, 0.26f) : new Color(0.125f, 0.13f, 0.145f);
            float bright = shale ? 0f : Ramp(0.62f, 0.7f, grain.At(u + kind, v * 6f));
            float dust = Ramp(0.55f, 0.85f, cloud.At(u * 2f + 0.3f, v * 2f)) * 0.45f;
            return new SurfacePoint
            {
                Colour = Color.Lerp(rock * ((0.75f + 0.5f * tone + 0.5f * (layer - 0.5f)) * (0.55f + 0.45f * parting) * (1f - 0.4f * joint)), Dust * 0.75f, dust),
                Height = parting * 0.01f + tone * (1f - joint) * 0.003f - joint * 0.004f + layer * 0.006f + (shale ? 0.005f : 0f),
                Smooth = Mathf.Lerp(shale ? 0.2f : 0.36f + 0.24f * tone + 0.2f * bright, 0.14f, dust),
                Metal = 0f
            };
        }

        /// <summary>The floor: trodden coal mud with small stones. Low places are wet and mirror the lamps.</summary>
        public SurfacePoint Floor(float u, float v, bool wet)
        {
            float level = 0.65f * cloud.At(u, v) + 0.35f * cloud.At(u * 3f, v * 3f), distance = stones.At(u * 3f, v * 3f), tone = tones.At(u * 3f, v * 3f), small = stones.At(u * 7f, v * 7f);
            float stone = Ramp(0.42f, 0.2f, distance) * Ramp(0.3f, 0.4f, tone), grit = Ramp(0.5f, 0.2f, small);
            float height = level * 0.5f + stone * 0.36f + grit * (wet ? 0.03f : 0.1f), water = wet ? 0.36f : 0.22f;
            float pool = Ramp(water + 0.05f, water - 0.03f, height), damp = Ramp(water + 0.3f, water, height);
            Color ground = Color.Lerp(new Color(0.17f, 0.158f, 0.14f), new Color(0.3f, 0.285f, 0.26f), Mathf.Max(stone * (0.5f + 0.5f * tone), grit * 0.35f)) * (0.8f + 0.4f * level);
            return new SurfacePoint
            {
                Colour = ground * (1f - 0.42f * damp) * (1f - 0.35f * pool),
                Height = Mathf.Max(height, water) * 0.022f,
                Smooth = Mathf.Lerp(Mathf.Lerp(0.14f, wet ? 0.5f : 0.38f, damp), 0.94f, pool)
            };
        }

        /// <summary>Running water with long ripples along v and a little coal dust that floats on it.</summary>
        public SurfacePoint Water(float u, float v)
        {
            float ripple = 0.6f * cloud.At(u * 5f + 0.25f * cloud.At(u * 2f, v * 2f), v * 2f) + 0.4f * cloud.At(u * 13f, v * 5f);
            float dust = Ramp(0.66f, 0.82f, grain.At(u * 5f, v * 3f)) * Ramp(0.45f, 0.65f, cloud.At(u * 2f, v * 2f + 0.3f));
            return new SurfacePoint
            {
                Colour = Color.Lerp(new Color(0.075f, 0.085f, 0.08f), new Color(0.24f, 0.22f, 0.19f), dust),
                Height = ripple * 0.012f,
                Smooth = Mathf.Lerp(0.95f, 0.5f, dust)
            };
        }
    }
}
