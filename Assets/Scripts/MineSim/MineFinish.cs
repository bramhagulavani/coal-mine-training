using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>The place of a material in a shared texture.</summary>
    internal sealed class FinishSlot
    {
        public Material Material;       // what the merged mesh gets
        public Rect Area;               // part of the texture
        public Vector2 Size;            // metres that the area covers. For a strip y is the length after which it repeats
        public bool Strip;              // repeats along v
        public bool Free;               // a texture of its own that repeats both ways, not a part of a shared one
        public bool Rail;               // the whole profile of a rail goes across the strip
        public bool Tinted;             // the colour is in the corners of the mesh
        public Color Tint = Color.white;
    }

    /// <summary>
    /// The surfaces of the curved mine. Steel, bolts, timber, sleepers, rails, pipes and cable share one texture and one
    /// material, and all painted boards and sheets share a second one with a clear coat. SectionMerger then needs one
    /// draw call for each of the two in a section, instead of one for every material.
    /// The build code keeps using the materials it always used. They are only handles: SectionMerger asks this class
    /// for the place of each material. A material without a place keeps its own look and its own draw call.
    /// </summary>
    internal sealed class MineFinish
    {
        public enum Strip { Coal, Armour, Dark, Timber, Steel, Rail, Rock, Polish, Smooth, Paint }

        /// <summary>Complex Lit material that keeps the clear coat in a phone build. See MineFinishMenu.</summary>
        public const string CoatMaterial = "MineSim/ClearCoatPaint";

        /// <summary>Paint with this wear is a sign. It gets a softer coat, so that the cap lamp does not hide its text.</summary>
        public const float SignWear = 0.2f;

        // Part of the rail strip that the polished head takes. More than its real share, so that it stays sharp.
        public const float RailHeadFrom = 0.3f, RailHeadTo = 0.7f;

        // Widths in 1/1024 of the texture, in the order of Strip. Neighbours have a similar tone, because they mix in the distance.
        private static readonly int[] StripWidths = { 88, 48, 128, 176, 176, 80, 88, 64, 48, 128 };
        private const int StripMargin = 6;                          // of each side, in 1/1024
        private const int Columns = 5, Rows = 8, CellMargin = 6;    // painted cells
        private const float TexelsPerMetre = 1024f / MineSurfaces.TileLength, CellTexelsPerMetre = 170f;

        private struct Cell
        {
            public Color Colour;
            public bool Coat, Glow, Glass;
            public float Wear;

            public bool Same(Cell other)
            {
                return Colour == other.Colour && Coat == other.Coat && Glow == other.Glow && Glass == other.Glass && Wear == other.Wear;
            }
        }

        private readonly List<Object> assets;
        private readonly Dictionary<Material, FinishSlot> slots = new Dictionary<Material, FinishSlot>();
        private readonly List<Cell> cells = new List<Cell>();
        private readonly bool low;
        private MineSurfaces surfaces;

        /// <summary>Shared by steel, timber, rails, pipes and cable.</summary>
        public Material Worn { get; }

        /// <summary>Shared by everything painted, and by lamp glass that never changes.</summary>
        public Material Painted { get; }

        public bool HasCoat { get; }
        public int PaintedCells => cells.Count;

        // ------------------------------------------------------------------
        //  Which material goes where
        // ------------------------------------------------------------------
        /// <param name="library">Its materials get their places here. The materials themselves are not changed.</param>
        /// <param name="low">Half the texture size and no clear coat.</param>
        /// <param name="coat">False leaves the clear coat out at high quality too.</param>
        public MineFinish(CmvrCaveKit.Library library, List<Object> assets, bool low, bool coat = true)
        {
            this.assets = assets;
            this.low = low;

            // Particles/Lit is the lit shader of URP that uses the colours of the corners. The rock shell already uses it.
            Worn = CmvrCaveKit.Pbr(assets, "MineWorn", null, Color.white, 1f, 1f, 0f, true);
            Material reference = low || !coat ? null : Resources.Load<Material>(CoatMaterial);
            HasCoat = reference != null && reference.shader != null && reference.shader.isSupported && reference.HasProperty("_ClearCoatMap");
            if (HasCoat)
            {
                Painted = new Material(reference) { name = "MinePainted" };
                assets.Add(Painted);
            }
            else Painted = CmvrCaveKit.Pbr(assets, "MinePainted", null, Color.white, 1f, 1f, 0f, false);

            Map(library.steelM, Strip.Steel, Color.white);
            Map(library.boltM, Strip.Steel, new Color(0.74f, 0.74f, 0.74f));
            Map(library.darkM, Strip.Dark, new Color(0.66f, 0.67f, 0.7f));
            Map(library.railM, Strip.Rail, Color.white);
            slots[library.railM].Rail = true;
            Map(library.timberM, Strip.Timber, new Color(0.88f, 0.86f, 0.82f));
            Map(library.sleeperM, Strip.Timber, new Color(0.58f, 0.52f, 0.47f));
            Map(library.airPipeM, Strip.Paint, new Color(0.88f, 0.6f, 0.11f));
            Map(library.waterPipeM, Strip.Paint, new Color(0.15f, 0.38f, 0.65f));
            Map(library.redPaintM, Strip.Paint, new Color(0.78f, 0.09f, 0.07f));
            Map(library.cableM, Strip.Armour, new Color(0.8f, 0.8f, 0.84f));
            Map(library.porcelainM, Strip.Smooth, new Color(0.9f, 0.88f, 0.82f));
            Map(library.brassM, Strip.Polish, new Color(0.86f, 0.66f, 0.29f));

            // Concrete keeps its own texture, but boxes no longer stretch it over their whole side.
            slots[library.concreteM] = new FinishSlot { Material = library.concreteM, Area = new Rect(0f, 0f, 1f, 1f), Size = Vector2.one * 1.5f, Strip = true, Free = true };
        }

        public void Map(Material source, Strip strip, Color tint)
        {
            if (source != null) slots[source] = On(strip, tint);
        }

        public FinishSlot On(Strip strip, Color tint)
        {
            int left = 0;
            for (int i = 0; i < (int)strip; i++) left += StripWidths[i];
            float width = StripWidths[(int)strip] - 2f * StripMargin;
            return new FinishSlot
            {
                Material = Worn, Strip = true, Tinted = true, Tint = tint.linear,
                Area = new Rect((left + StripMargin) / 1024f, 0f, width / 1024f, 1f), Size = new Vector2(width / TexelsPerMetre, MineSurfaces.TileLength)
            };
        }

        /// <param name="coat">With a clear coat. Only the mine car, the signs and the lift have one.</param>
        /// <param name="glow">Reflective paint that stays readable in the dark.</param>
        /// <param name="wear">How much of the paint is gone, from 0 to 1.</param>
        public void Paint(Material source, Color colour, bool coat, bool glow, float wear)
        {
            Place(source, new Cell { Colour = colour, Coat = coat, Glow = glow, Wear = wear });
        }

        /// <summary>Glass of a lamp that never goes out.</summary>
        public void LampGlass(Material source, Color colour)
        {
            Place(source, new Cell { Colour = colour, Glow = true, Glass = true });
        }

        // One cell for each colour. When all are taken the material keeps its own look.
        private void Place(Material source, Cell wanted)
        {
            int index = cells.FindIndex(wanted.Same);
            if (index < 0)
            {
                if (cells.Count == Columns * Rows || surfaces != null) return;
                index = cells.Count;
                cells.Add(wanted);
            }
            const float width = 1024f / Columns - 2f * CellMargin, height = 1024f / Rows - 2f * CellMargin;
            slots[source] = new FinishSlot
            {
                Material = Painted,
                Area = new Rect((index % Columns) / (float)Columns + CellMargin / 1024f, index / Columns / (float)Rows + CellMargin / 1024f, width / 1024f, height / 1024f),
                Size = new Vector2(width, height) / CellTexelsPerMetre
            };
        }

        /// <summary>Null when the material keeps its own look.</summary>
        public FinishSlot Of(Material source)
        {
            return source != null && slots.TryGetValue(source, out FinishSlot slot) ? slot : null;
        }

        // ------------------------------------------------------------------
        //  Textures
        // ------------------------------------------------------------------
        /// <summary>Call it once, after the last colour is known.</summary>
        public void CreateTextures()
        {
            surfaces = new MineSurfaces();
            int size = low ? 512 : 1024;
            SurfaceTextures.Make("MineWorn", size, Vector2.one * MineSurfaces.TileLength, false, false, false, WornPoint, assets).PutOn(Worn);

            SurfaceTextures painted = SurfaceTextures.Make("MinePainted", size, Vector2.one * (1024f / CellTexelsPerMetre), false, true, HasCoat, PaintedPoint, assets);
            painted.PutOn(Painted);
            if (!HasCoat) return;
            SurfaceTextures.Put(Painted, "_ClearCoatMap", painted.Coat, "_CLEARCOATMAP");
            Painted.SetFloat("_ClearCoat", 1f);
            Painted.SetFloat("_ClearCoatMask", 1f);
            Painted.SetFloat("_ClearCoatSmoothness", 0.93f);
        }

        /// <summary>Copies of the shell materials with rock strata on the ribs and a wet floor. The roof keeps its picture of shale.</summary>
        public Material[] ShellMaterials(Material[] shell)
        {
            int size = low ? 256 : 512;
            SurfaceTextures floor = SurfaceTextures.Make("MineFloor", size, Vector2.one * 1.6f, true, false, false, (u, v) => surfaces.Floor(u, v, false), assets);
            SurfaceTextures wet = SurfaceTextures.Make("MineWetFloor", size, Vector2.one * 1.6f, true, false, false, (u, v) => surfaces.Floor(u, v, true), assets);
            SurfaceTextures strata = SurfaceTextures.Make("MineStrata", size, Vector2.one * 2.2f, true, false, false, surfaces.Strata, assets);
            return new[] { Shell(shell[CmvrCaveKit.Tunnel.SubFloor], floor, 1.6f), Shell(shell[CmvrCaveKit.Tunnel.SubWet], wet, 1.6f),
                           Shell(shell[CmvrCaveKit.Tunnel.SubRib], strata, 2.2f), shell[CmvrCaveKit.Tunnel.SubRoof] };
        }

        /// <summary>Textures for water that runs along v.</summary>
        public void PutWaterOn(Material material)
        {
            SurfaceTextures.Make("MineWater", 256, Vector2.one * 1.5f, true, false, false, surfaces.Water, assets).PutOn(material);
        }

        private Material Shell(Material source, SurfaceTextures textures, float metres)
        {
            Material material = new Material(source) { name = source.name + " curved" };
            assets.Add(material);
            CmvrCaveKit.SetColor(material, Color.white);
            textures.PutOn(material);
            if (material.HasProperty("_BaseMap")) material.SetTextureScale("_BaseMap", Vector2.one / metres);
            return material;
        }

        private SurfacePoint WornPoint(float u, float v)
        {
            float x = u * 1024f;
            int strip = 0;
            while (strip < StripWidths.Length - 1 && x >= StripWidths[strip]) x -= StripWidths[strip++];
            x -= StripMargin;
            return surfaces.Strip((Strip)strip, x / TexelsPerMetre, x / (StripWidths[strip] - 2f * StripMargin), v);
        }

        private SurfacePoint PaintedPoint(float u, float v)
        {
            int column = Mathf.Min((int)(u * Columns), Columns - 1), row = Mathf.Min((int)(v * Rows), Rows - 1), index = row * Columns + column;
            if (index >= cells.Count) return default;
            Cell cell = cells[index];
            float width = 1024f / Columns, height = 1024f / Rows, x = u * 1024f - column * width, y = v * 1024f - row * height;

            // Worn at the edges, with coal dust that has run down to the lower one.
            float edge = Mathf.Min(Mathf.Min(x, width - x), Mathf.Min(y, height - y)) - CellMargin;
            float wear = Mathf.Exp(-Mathf.Max(edge, 0f) / 5f), low = 1f - Mathf.Clamp01((y - CellMargin) / (height - 2f * CellMargin));
            float a = u * 1024f / CellTexelsPerMetre / MineSurfaces.TileLength, b = v * 3f;
            if (cell.Glass)
            {
                SurfacePoint glass = surfaces.Glass(a, b, cell.Colour);
                glass.Glow = Color.Lerp(cell.Colour, glass.Colour, 0.5f);
                return glass;
            }
            SurfacePoint point = surfaces.Paint(a, b, cell.Colour, wear, (0.03f + 0.2f * low * low) * (0.3f + cell.Wear) + 0.1f * cell.Wear, cell.Wear);
            if (!cell.Coat) point.Coat = 0f;
            if (cell.Glow)
            {
                // Mostly its own light, as before. A lamp close to the sign would bleach a bright paint.
                point.Glow = point.Colour * Mathf.Lerp(0.15f, 0.9f, Mathf.Clamp01(point.Height / 0.0005f));
                point.Colour *= 0.15f;
            }
            if (cell.Wear == SignWear)
            {
                // Reflective sheeting is matt. The highlight of a lamp in front of it would cover the text.
                point.Smooth *= cell.Glow ? 0.2f : 0.6f;
                point.Coat *= cell.Glow ? 0f : 0.4f;
                point.Matt = 0.35f;
            }
            return point;
        }
    }
}
