using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using CoalMineVR.MineSim;
using CoalMineVR.Scenarios;
using Debug = UnityEngine.Debug;

/// <summary>
/// The surfaces of the curved mine: shared textures, clear coat, glass, chrome, wet floor and reflections.
/// On the straight route, which marker mode uses too, finish is null and every method here leaves things as they were.
/// </summary>
public partial class MineSimulationManager
{
    private MineFinish finish;                  // null on the straight route
    private MineReflections reflections;        // null on the straight route and at low quality

    private const float SignWear = MineFinish.SignWear, RescueWear = 0.35f, SheetWear = 0.75f;

    void StartFinish()
    {
        if (path.IsStraight) return;
        finish = new MineFinish(lib, runtimeAssets, ScenarioQuality.IsLow, effects.clearCoat);
        finish.Paint(mYellow, mYellow.color, false, false, SheetWear);
    }

    // ---------------------------------------------------------------- Places for the materials of the build code
    // Each of these returns its material, so it can stand around the call that makes it.
    // Painted sheet metal. Only the mine car, the signs and the lift get a clear coat.
    Material Painted(Material material, bool coat, float wear = SheetWear)
    {
        if (finish != null) finish.Paint(material, material.color, coat, false, wear);
        return material;
    }

    // Reflective paint, which can be read in the dark.
    Material Reflective(Material material, bool coat = false)
    {
        if (finish != null) finish.Paint(material, material.color, coat, true, SignWear);
        return material;
    }

    Material Worn(Material material, MineFinish.Strip strip)
    {
        if (finish != null) finish.Map(material, strip, material.color);
        return material;
    }

    // Small stones can share the texture of the steel and timber. Larger rock keeps its picture.
    Material Chip(Material rock, MineFinish.Strip strip)
    {
        return finish == null ? rock : Worn(Track(new Material(rock)), strip);
    }

    Material LampGlass(Material material)
    {
        if (finish != null) finish.LampGlass(material, material.color);
        return material;
    }

    // Glass of a lamp that changes during the drill. It cannot share a material, but it can shine like glass.
    Material LiveGlass(Color color)
    {
        if (finish == null) return Glow(color);
        Material material = Lit(color, null, 1f, 0.92f);
        material.EnableKeyword("_EMISSION");
        SetMatColor(material, color);
        return material;
    }

    Material MakePaneGlass()
    {
        Material material = Lit(new Color(0.85f, 0.93f, 0.92f, 1f), null, 1f, 0.95f);
        const int size = 128;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Clean in the middle, with coal dust towards the edges and at the bottom.
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size, edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                float dust = 0.6f * Mathf.Exp(-edge * 20f) + 0.35f * Mathf.Clamp01(CmvrCaveKit.TileFbm(u, v, 5, 4, 277) * 3f - 1.6f) + 0.08f * (1f - v);
                pixels[y * size + x] = Color.Lerp(Color.white, new Color(0.42f, 0.38f, 0.33f), Mathf.Clamp01(dust * 2f));
                pixels[y * size + x].a = 0.02f + 0.3f * Mathf.Clamp01(dust);
            }
        Texture2D dirt = Track(new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "GlassDust", wrapMode = TextureWrapMode.Clamp });
        dirt.SetPixels(pixels);
        dirt.Apply(true, true);
        SurfaceTextures.Put(material, "_BaseMap", dirt, null);

        MakeTransparent(material);
        return material;
    }

    // Transparent, but with full highlights, as the inspector of URP Lit sets it.
    static void MakeTransparent(Material material)
    {
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.One);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_SrcBlendAlpha")) material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (material.HasProperty("_DstBlendAlpha")) material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    // ---------------------------------------------------------------- Glass and chrome
    // After everything is built, but before it is bent.
    void DressGlass()
    {
        Mesh lens = LensMesh(), dialMesh = DiscMesh("GaugeDial", 0.5f, 0f, 0f), dialGlass = DiscMesh("GaugeGlass", 0.0605f, -0.0075f, 0.004f), dialRim = DialRimMesh();
        Material paneGlass = MakePaneGlass();
        Material chrome = Worn(Lit(new Color(0.96f, 0.96f, 0.95f)), MineFinish.Strip.Polish);

        foreach (Transform child in envRoot)
            if (child.name == "LampLens") child.GetComponent<MeshFilter>().sharedMesh = lens;

        List<Transform> dials = new List<Transform>();
        foreach (Transform child in staticRoot)
        {
            if (child.name == "GaugeNeedle") Worn(child.GetComponent<MeshRenderer>().sharedMaterial, MineFinish.Strip.Smooth);
            if (child.name != "GaugeDial") continue;
            dials.Add(child);
            child.GetComponent<MeshFilter>().sharedMesh = dialMesh;     // the flat square stood out behind the round rim
            finish.LampGlass(child.GetComponent<MeshRenderer>().sharedMaterial, new Color(0.5f, 0.49f, 0.45f));
        }
        foreach (Transform dial in dials)
            using (bender.Rigid(dial.position.z, staticRoot))
            {
                CmvrCaveKit.Spawn("GaugeRim", staticRoot, dialRim, chrome, dial.localPosition, dial.localRotation);
                CmvrCaveKit.Spawn("GaugeGlass", staticRoot, dialGlass, paneGlass, dial.localPosition, dial.localRotation);
            }

        // The window of the self-rescuer cabinet, in front of the latches and behind the handle. It has no collider,
        // so the cabinet is used exactly as before.
        Transform cabinet = envRoot.Find("SelfRescuerStation").Find("SCSRCabinet");
        Vector3 at = cabinet.position + Vector3.right * 0.198f;
        using (bender.Rigid(at.z, staticRoot))
        {
            CmvrCaveKit.Spawn("CabinetWindow", staticRoot, PaneMesh(), new[] { paneGlass }, at, Quaternion.Euler(0f, -90f, 0f), new Vector3(0.82f, 0.98f, 1f));
            foreach (float side in new[] { -1f, 1f })
            {
                Box("WindowRail", staticRoot, at + Vector3.up * (0.485f * side), new Vector3(0.012f, 0.022f, 0.82f), chrome);
                Box("WindowRail", staticRoot, at + Vector3.forward * (0.399f * side), new Vector3(0.012f, 0.98f, 0.022f), chrome);
            }
        }
    }

    // A moulded lamp glass. It fits the same box as the flat one, with the open side up in the housing.
    Mesh LensMesh()
    {
        const int across = 8, along = 14;
        CmvrCaveKit.MeshBuilder lens = new CmvrCaveKit.MeshBuilder(1);
        for (int j = 0; j <= along; j++)
            for (int i = 0; i <= across; i++)
            {
                float x = 2f * i / across - 1f, z = 2f * j / along - 1f;
                float bulge = Mathf.Pow((1f - Mathf.Pow(Mathf.Abs(x), 3f)) * (1f - Mathf.Pow(Mathf.Abs(z), 6f)), 0.6f);
                lens.Vert(new Vector3(x * 0.5f, 0.5f - 1.15f * bulge, z * 0.5f), new Vector2(x, z) * 0.5f, Color.white);
            }
        for (int j = 0; j < along; j++)
            for (int i = 0; i < across; i++)
            {
                int a = j * (across + 1) + i;
                lens.QuadFacing(0, a, a + 1, a + across + 2, a + across + 1, Vector3.down);
            }
        return lens.ToMesh(runtimeAssets, "LampLens");
    }

    // Round, facing along -z like the gauge dials.
    Mesh DiscMesh(string meshName, float radius, float front, float dome)
    {
        const int sides = 20, rings = 3;
        CmvrCaveKit.MeshBuilder glass = new CmvrCaveKit.MeshBuilder(1);
        for (int ring = 0; ring <= rings; ring++)
            for (int i = 0; i < sides; i++)
            {
                float r = (float)ring / rings, angle = Mathf.PI * 2f * i / sides;
                Vector2 at = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                glass.Vert(new Vector3(at.x * radius, at.y * radius, front - dome * (1f - r * r)), at * 0.5f + Vector2.one * 0.5f, Color.white);
            }
        for (int ring = 0; ring < rings; ring++)
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides, a = ring * sides;
                if (ring == 0) glass.TriFacing(0, i, sides + i, sides + next, Vector3.back);
                else glass.QuadFacing(0, a + i, a + next, a + sides + next, a + sides + i, Vector3.back);
            }
        return glass.ToMesh(runtimeAssets, meshName);
    }

    Mesh DialRimMesh()
    {
        const int sides = 20;
        List<Vector3> ring = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            float angle = Mathf.PI * 2f * i / sides;
            ring.Add(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.063f + Vector3.back * 0.004f);
        }
        CmvrCaveKit.MeshBuilder rim = new CmvrCaveKit.MeshBuilder(1);
        CmvrCaveKit.Sweep(rim, 0, CmvrCaveKit.Circle(8, 0.0055f), false, ring, Vector3.forward, true, false, Color.white);
        return rim.ToMesh(runtimeAssets, "GaugeRim");
    }

    // One square, facing along -z.
    Mesh PaneMesh()
    {
        CmvrCaveKit.MeshBuilder pane = new CmvrCaveKit.MeshBuilder(1);
        for (int i = 0; i < 4; i++)
        {
            Vector2 at = new Vector2(i == 1 || i == 2 ? 1f : 0f, i > 1 ? 1f : 0f);
            pane.Vert(new Vector3(at.x - 0.5f, at.y - 0.5f, 0f), at, Color.white);
        }
        pane.QuadFacing(0, 0, 1, 2, 3, Vector3.back);
        return pane.ToMesh(runtimeAssets, "Pane");
    }

    // ---------------------------------------------------------------- Rock
    // Broad patches of dust and damp over the shell, in the colours that its corners already have. They are far
    // longer than the textures, so the eye does not find the repetition.
    void WeatherShell(Material[] materials)
    {
        List<Color> colours = new List<Color>();
        List<Vector3> corners = new List<Vector3>();
        foreach (MeshRenderer mr in staticRoot.GetComponentsInChildren<MeshRenderer>())
        {
            if (mr.name != "IntakeDriftShell" && mr.name != "CrossCutShell") continue;
            Material[] used = mr.sharedMaterials;
            for (int i = 0; i < used.Length; i++)
            {
                int part = System.Array.IndexOf(lib.Shell(), used[i]);
                if (part >= 0) used[i] = materials[part];
            }
            mr.sharedMaterials = used;

            Mesh mesh = mr.GetComponent<MeshFilter>().sharedMesh;
            mesh.GetColors(colours);
            mesh.GetVertices(corners);
            for (int i = 0; i < colours.Count; i++)
            {
                Vector3 at = mr.transform.TransformPoint(corners[i]);
                float broad = CmvrCaveKit.Fbm3(new Vector3(at.x * 0.28f, at.y * 0.5f, at.z * 0.28f), 2, 281), near = CmvrCaveKit.Fbm3(at * 0.9f, 2, 283);
                float tone = Mathf.Clamp(0.42f + 0.8f * broad + 0.35f * near, 0.45f, 1f);
                Color warm = Color.Lerp(new Color(0.86f, 0.93f, 1f), new Color(1f, 0.93f, 0.82f), Mathf.Clamp01(broad * 2f - 0.5f));
                Color colour = colours[i] * warm * tone;
                colour.a = colours[i].a;
                colours[i] = colour;
            }
            mesh.SetColors(colours);
        }
    }

    // ---------------------------------------------------------------- After the merge
    void FinishSurfaces()
    {
        Stopwatch clock = Stopwatch.StartNew();
        finish.CreateTextures();
        WeatherShell(finish.ShellMaterials(lib.Shell()));
        Debug.Log("[MineSim] Mine surfaces made in " + clock.ElapsedMilliseconds + " ms (" + (ScenarioQuality.IsLow ? "low" : "high") + " quality, clear coat " +
                  (finish.HasCoat ? "on" : ScenarioQuality.IsLow || !effects.clearCoat ? "off" : "off because Resources/" + MineFinish.CoatMaterial + " is missing") + ", " + finish.PaintedCells + " paints).");
        if (water != null) finish.PutWaterOn(water.Material);
        if (!ScenarioQuality.IsLow && effects.reflections) AddReflections();
    }

    void AddReflections()
    {
        reflections = new MineReflections(envRoot, runtimeAssets);
        int layers = cam.cullingMask & ~(1 << 5);       // without the user interface
        // At the mine car, taken from the first step of the drill while the picture is still black.
        reflections.Add("StartReflection", MineToWorld(new Vector3(0f, 1.75f, -6.9f)), RoomInWorld(new Vector3(-2.6f, -0.1f, DriftStartZ), new Vector3(2.6f, RoofHeight + 0.1f, 1f)),
                        new Vector3(-3f, 0f, DriftStartZ - 1f), new Vector3(3f, 0f, 0f), layers);
        // In front of the lift, taken when the trainee is about to reach it.
        reflections.Add("LiftReflection", MineToWorld(new Vector3(ShaftX - 2.5f, 1.75f, XcutZ)), RoomInWorld(new Vector3(ShaftX - 7f, -0.1f, XcutZ - XcutHalfDepth), new Vector3(XcutMaxX, RoofHeight + 0.1f, XcutZ + XcutHalfDepth)),
                        new Vector3(ShaftX - 7f, 0f, XcutZ - 3f), new Vector3(XcutMaxX, 0f, XcutZ + 3f), layers);
    }

    Bounds RoomInWorld(Vector3 low, Vector3 high)
    {
        Bounds room = new Bounds(MineToWorld((low + high) * 0.5f), Vector3.zero);
        for (int i = 0; i < 8; i++)
            room.Encapsulate(MineToWorld(new Vector3((i & 1) == 0 ? low.x : high.x, (i & 2) == 0 ? low.y : high.y, (i & 4) == 0 ? low.z : high.z)));
        return room;
    }
}
