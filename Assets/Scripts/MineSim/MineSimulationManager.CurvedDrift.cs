using System.Collections.Generic;
using UnityEngine;
using TMPro;
using CoalMineVR.MineSim;

/// <summary>
/// The parts of the Scenario 1 mine that exist only on the curved route: the bend pass, the floor collider,
/// the gas haze sections, the light switching, the drawing by section and the dressing of the long walk to the
/// junction.
/// The straight tunnel does not use anything in this file except the empty group scopes.
/// </summary>
public partial class MineSimulationManager
{
    // Refuge bay: a recess in the left rib between the arches at 48.5 and 51.5, where the short straight meets the
    // last bend. The middle of the straight itself has an arch in front of it.
    private const float RefugeZ = 50f, RefugeFront = 2.2f;
    // Hole in the rock. The part after RefugeZ is in the bend, where the left rib is longer than the centre line.
    private const float RefugeOpenBefore = 1.55f, RefugeOpenAfter = 1.2f;

    private const float DrainFromZ = 32f, DrainToZ = 71.9f;
    private const float RouteMarkerZ = 66f;

    private MineBender bender;
    private TunnelLights tunnelLights;          // null on the straight route
    private TunnelView tunnelView;              // null on the straight route
    private readonly List<ParticleSystem> gasHazeSections = new List<ParticleSystem>();

    // ---------------------------------------------------------------- Bend pass
    void BendMine()
    {
        tunnelLights = new TunnelLights(envRoot);

        bender.AddLong(MineBender.SurfacePieceLength, "IntakeDriftShell", "Ballast");
        bender.AddLong(MineBender.PieceLength, "WestCoalSeam", "EastCoalFace", "ShedCoalPlates", "WeldMeshLagging", "RailL", "RailR",
                       "ArmouredCable", "AirMain", "WaterMain", "AirMainRiser", "WaterMainRiser", "VentDuct", "DrainKerb", FlowingWater.ObjectName);
        bender.AddContainer(staticRoot);
        foreach (Transform child in envRoot)
            if (child.name == "StrataSoundingStation" || child.name == "CaveInZone" || child.name == "GasZone" ||
                child.name == "SelfRescuerStation" || child.name == "JunctionSignage")
                bender.AddContainer(child);

        // These have their pivot at the origin and must stay in one piece.
        bender.Anchor(soundingTape.transform, SoundingGateZ + 0.35f);
        bender.Anchor(staticRoot.Find("MineCar"), -4.6f);
        bender.Anchor(staticRoot.Find("CrossCutShell"), XcutZ);

        bender.Apply(envRoot);
    }

    // ---------------------------------------------------------------- Drawing by section
    // Joins the small static meshes of each section and registers everything that the rock can hide. The
    // conveyor hides its own sections with the same view. Particles and objects made during the drill are not
    // registered and are always drawn.
    void BuildTunnelView()
    {
        tunnelView = new TunnelView(path);
        SectionMerger merger = new SectionMerger(runtimeAssets, finish, shadowMeshes);
        HashSet<Renderer> done = new HashSet<Renderer>();

        // The rock shell and the ballast already are one mesh per piece. Longer pieces would show edges in the lamp light.
        List<MeshRenderer> props = new List<MeshRenderer>();
        foreach (MeshRenderer mr in staticRoot.GetComponentsInChildren<MeshRenderer>())
            if (mr.name != "IntakeDriftShell" && mr.name != "CrossCutShell" && mr.name != "Ballast" && mr.GetComponent<TMP_Text>() == null) props.Add(mr);
        merger.Merge(staticRoot, props, mr => DrawSection(mr, true), true, (made, corners) =>
        {
            tunnelView.Add(made, corners);
            done.Add(made);
        }, mr => DrawSection(mr, false));

        // Units that move as a whole, and the two stations. Their materials can change during the drill, so equal ones stay separate.
        MergeUnit(merger, cage, cageGate);
        MergeUnit(merger, cageGate);
        MergeUnit(merger, soundingTape.transform);
        MergeUnit(merger, strataSlab);
        MergeUnit(merger, envRoot.Find("SelfRescuerStation"));
        MergeUnit(merger, envRoot.Find("StrataSoundingStation"), soundingTape.transform, strataSlab);

        foreach (Transform rock in rubble) AddTraveller(rock, done);
        foreach (Rigidbody rock in looseRocks) AddTraveller(rock.transform, done);
        foreach (MeshRenderer mr in envRoot.GetComponentsInChildren<MeshRenderer>(true))
            if (!merger.IsGone(mr) && !done.Contains(mr))
                tunnelView.Add(mr, mr.transform.IsChildOf(staticRoot) ? 0f : TunnelView.LooseMargin);
        tunnelView.Update(MineToWorld(basePos));
    }

    // Sections are 6 m long with a roof lamp in the middle, like the long pieces of the mine. Near a lamp that is
    // not a roof lamp they are half as long, because URP lights an object with four lamps at most. The junction block
    // is divided across the drift, and the shaft by height, with a shaft lamp in the middle of each part.
    int DrawSection(MeshRenderer mr, bool lit)
    {
        const int block = 100, shaft = 200;
        const float shaftLampSpacing = 9f, extraLampReach = 6f;
        Vector3 at = tunnelView.Sight.Locate(mr.transform.TransformPoint(mr.GetComponent<MeshFilter>().sharedMesh.bounds.center));
        if (at.z < path.DriftEndZ)
        {
            int half = Mathf.FloorToInt((at.z - MinePath.StartZ) / MineBender.PieceLength * 2f);
            foreach (float lamp in new[] { RefugeZ, RouteMarkerZ })
                if (lit && Mathf.Abs(at.z - lamp) < extraLampReach) return half;
            return half & ~1;
        }
        if (at.y > RoofHeight) return shaft + Mathf.RoundToInt(at.y / shaftLampSpacing);
        return block + Mathf.RoundToInt(at.x / MineBender.PieceLength);
    }

    void MergeUnit(SectionMerger merger, Transform unit, params Transform[] except)
    {
        List<MeshRenderer> parts = new List<MeshRenderer>();
        foreach (MeshRenderer mr in unit.GetComponentsInChildren<MeshRenderer>())
            if (!System.Array.Exists(except, mr.transform.IsChildOf) && mr.name != "HoistRope" && mr.GetComponent<TMP_Text>() == null) parts.Add(mr);
        merger.Merge(unit, parts, _ => 0, false);
    }

    void AddTraveller(Transform rock, HashSet<Renderer> done)
    {
        MeshRenderer mr = rock.GetComponent<MeshRenderer>();
        tunnelView.AddTraveller(mr);
        done.Add(mr);
    }

    void BuildCurvedDriftFloor()
    {
        foreach (Vector2 box in MineBender.FloorBoxes(path, DriftStartZ - 0.3f, DriftEndZ + 0.3f, DriftHalfWidth + 0.3f))
            ColliderBox("DriftFloorCollider", staticRoot, new Vector3(0f, -0.1f, box.x), new Vector3(DriftHalfWidth * 2f + 0.6f, 0.2f, box.y));
    }

    // One haze box per straight and short ones in the bends. Rate and particle count are shared by length.
    void BuildGasHazeSections(Transform root)
    {
        const float from = 15.5f, to = 31.5f, rate = 18f, count = 140f;
        foreach (Vector2 span in MineBender.Spans(path, from, to, 3f))
        {
            float share = (span.y - span.x) / (to - from);
            gasHazeSections.Add(GasHaze(root, (span.x + span.y) * 0.5f, span.y - span.x, rate * share, Mathf.CeilToInt(count * share)));
        }
    }

    // ---------------------------------------------------------------- Smoke maze
    Vector3 LocalEscapeHeading()
    {
        return MineToWorldRot(Quaternion.identity, basePos.z) * Vector3.forward;
    }

    // Same limits as the box of the straight tunnel, measured across and along the local tunnel.
    Vector3 KeepBoardInDrift(Vector3 world)
    {
        const float margin = 0.25f;
        float side = DriftHalfWidth - 0.3f - margin;
        Vector3 mine = WorldToMine(world, basePos.z);
        mine.x = Mathf.Clamp(mine.x, -side, side);
        mine.z = Mathf.Clamp(mine.z, CollapseZ + 2f + margin, XcutZ + XcutHalfDepth - margin);
        return MineToWorld(mine);
    }

    // ---------------------------------------------------------------- The long walk between check 3 and the junction
    void BuildEscapeDrift()
    {
        BuildRefugeBay();
        BuildDrain();
        BuildWater();

        // Old timber sets from before the steel arches. Their z keeps clear of bolts, brackets, lamps and arches.
        float[] sets = { 55.6f, 58.1f, 61.4f, 64.0f };
        for (int i = 0; i < sets.Length; i++)
            using (bender.Rigid(sets[i], staticRoot))
                dresser.TimberSet(new Vector3(0f, 0f, sets[i]), driftTunnel, 2.2f, 2.5f, 2.05f, i + 20);

        // Spare props on the floor against the left rib, under the mains and past the end of the drain.
        const float stackZ = 77.5f;
        Vector3[] stack = { new Vector3(-2.02f, 0.13f, 0f), new Vector3(-2.25f, 0.13f, 0.06f) };
        using (bender.Rigid(stackZ, staticRoot))
            for (int i = 0; i < stack.Length; i++)
                CmvrCaveKit.Spawn("SpareProp", staticRoot, dresser.PostMesh(i), new[] { mTimber }, new Vector3(stack[i].x, stack[i].y, stackZ - 0.65f + stack[i].z),
                                  Quaternion.Euler(90f, 0f, 0f), new Vector3(1f, 0.45f, 1f));

        using (bender.Rigid(43.4f, staticRoot)) dresser.Gauge(new Vector3(-2.02f, 0.61f, 43.4f), Vector3.right, 10f);
        using (bender.Rigid(69.2f, staticRoot)) dresser.Valve(new Vector3(-2.04f, 0.86f, 69.2f), Vector3.forward, 0.042f);

        // Reflective direction signs on the outside of the bends, where the trainee looks. Forward is to the
        // left on the right rib and to the right on the left rib. Those on the right hang above the belt. They do not say which way to turn at the junction.
        DirectionSign(35f, 1);
        DirectionSign(53f, -1);
        DirectionSign(62.7f, -1);
        DirectionSign(74f, -1);
        Sign("RefugeDirection", staticRoot, new Vector3(2.12f, 1.75f, 41.2f), Quaternion.Euler(0f, 90f, 0f), new Vector2(1.2f, 0.4f),
             new Color(0f, 0.45f, 0.2f), Color.white, "<<  REFUGE BAY", 1.15f, true, Color.white);

        // Battery lamp half way round the last bend, so that the walk after the blackout has something to aim for.
        SteadyGreenLamp(new Vector3(-2.05f, 2.75f, RouteMarkerZ), 6f, 0.9f);
    }

    void DirectionSign(float z, int side)
    {
        int metres = Mathf.RoundToInt((XcutZ - z + ShaftX) / 5f) * 5;
        string text = (side > 0 ? "<<  ESCAPE ROUTE" : "ESCAPE ROUTE  >>") + "\nSHAFT " + metres + " m";
        Sign("RouteSign", staticRoot, new Vector3(side * 2.12f, 1.75f, z), Quaternion.Euler(0f, side * 90f, 0f), new Vector2(1.2f, 0.5f),
             new Color(0f, 0.45f, 0.2f), Color.white, text, 0.95f, true, Color.white);
    }

    void SteadyGreenLamp(Vector3 p, float range, float intensity)
    {
        Color green = new Color(0.45f, 1f, 0.62f);
        using (bender.Rigid(p.z, staticRoot, envRoot))
        {
            Box("RouteLampBase", staticRoot, p + Vector3.up * 0.09f, new Vector3(0.18f, 0.06f, 0.18f), mDarkMetal);
            Prim(PrimitiveType.Sphere, "RouteLampLens", staticRoot, p, new Vector3(0.14f, 0.12f, 0.14f), LampGlass(Glow(green)));
            Light l = PointLight("RouteLamp", envRoot, p + Vector3.down * 0.15f, green, range, intensity);
            dresser.Halo(envRoot, p, l, green, glows, 0.3f, 0.8f, false);
        }
    }

    // Concrete kerb beside the drainage channel of the floor, with steel gratings over the channel.
    void BuildDrain()
    {
        const float kerbX = -1.905f, step = 0.5f;
        CmvrCaveKit.MeshBuilder kerb = new CmvrCaveKit.MeshBuilder(1);
        List<Vector3> line = new List<Vector3>();
        int steps = Mathf.RoundToInt((DrainToZ - DrainFromZ) / step);
        for (int i = 0; i <= steps; i++) line.Add(new Vector3(0f, 0f, (DrainToZ - DrainFromZ) * i / steps));
        Vector2[] profile = { new Vector2(-0.03f, -0.12f), new Vector2(0.03f, -0.12f), new Vector2(0.03f, 0.035f), new Vector2(0.02f, 0.045f), new Vector2(-0.03f, 0.045f) };
        CmvrCaveKit.Sweep(kerb, 0, profile, true, line, Vector3.up, false, true, Color.white);
        CmvrCaveKit.Spawn("DrainKerb", staticRoot, kerb.ToMesh(runtimeAssets, "DrainKerb"), mConcrete, new Vector3(kerbX, 0f, DrainFromZ), Quaternion.identity);

        // One mesh for all gratings: two side bars and nine cross bars.
        CmvrCaveKit.MeshBuilder grate = new CmvrCaveKit.MeshBuilder(1);
        Vector2[] bar = { new Vector2(-0.011f, -0.011f), new Vector2(0.011f, -0.011f), new Vector2(0.011f, 0.011f), new Vector2(-0.011f, 0.011f) };
        const float halfWidth = 0.13f, halfLength = 0.4f;
        foreach (float x in new[] { -halfWidth, halfWidth })
            CmvrCaveKit.Sweep(grate, 0, bar, true, new List<Vector3> { new Vector3(x, 0f, -halfLength), new Vector3(x, 0f, halfLength) }, Vector3.up, false, true, Color.white);
        for (int i = 0; i < 9; i++)
        {
            float z = Mathf.Lerp(-halfLength + 0.03f, halfLength - 0.03f, i / 8f);
            CmvrCaveKit.Sweep(grate, 0, bar, true, new List<Vector3> { new Vector3(-halfWidth, 0f, z), new Vector3(halfWidth, 0f, z) }, Vector3.up, false, false, Color.white);
        }
        Mesh grateMesh = grate.ToMesh(runtimeAssets, "DrainGrate");
        for (float z = DrainFromZ + 1.4f; z < DrainToZ; z += 4f)
            CmvrCaveKit.Spawn("DrainGrate", staticRoot, grateMesh, mDarkMetal, new Vector3(kerbX - 0.03f - halfWidth, 0.034f, z), Quaternion.identity);
    }

    // A main that climbs over the doorway of the refuge bay. The water main starts to climb further out than the
    // air main below it, so the two never cross.
    void PipeOverRefuge(string name, Vector3 from, Vector3 to, float radius, Material mat, float flangeEvery, float overY, float riserOffset)
    {
        const float bend = 0.13f;
        const int bendSteps = 5;
        float x = from.x, y = from.y, end = riserOffset + bend + 0.05f;
        Vector3 lower = new Vector3(x, y, RefugeZ - end), upper = new Vector3(x, y, RefugeZ + end);
        dresser.PipeRun(name, from, lower, radius, mat, flangeEvery, Vector3.left);
        dresser.PipeRun(name, upper, to, radius, mat, flangeEvery, Vector3.left);

        Vector3[] corners = { lower, new Vector3(x, y, RefugeZ - riserOffset), new Vector3(x, overY, RefugeZ - riserOffset),
                              new Vector3(x, overY, RefugeZ + riserOffset), new Vector3(x, y, RefugeZ + riserOffset), upper };
        List<Vector3> line = new List<Vector3> { lower };
        for (int i = 1; i < corners.Length - 1; i++)
        {
            Vector3 a = corners[i] + (corners[i - 1] - corners[i]).normalized * bend, b = corners[i] + (corners[i + 1] - corners[i]).normalized * bend;
            for (int k = 0; k <= bendSteps; k++)
            {
                float t = (float)k / bendSteps;
                line.Add(Vector3.Lerp(Vector3.Lerp(a, corners[i], t), Vector3.Lerp(corners[i], b, t), t));
            }
        }
        line.Add(upper);
        CmvrCaveKit.MeshBuilder pipe = new CmvrCaveKit.MeshBuilder(1);
        CmvrCaveKit.Sweep(pipe, 0, CmvrCaveKit.Circle(12, radius), false, line, Vector3.right, false, true, Color.white);
        CmvrCaveKit.Spawn(name + "Riser", staticRoot, pipe.ToMesh(runtimeAssets, name + "Riser"), mat, Vector3.zero, Quaternion.identity);

        // Couplings hide the joints. Two brackets hold the pipe to the concrete above the door.
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 joint = new Vector3(x, y, RefugeZ + side * end);
            Rod(name + "Coupling", staticRoot, joint + Vector3.back * 0.04f, joint + Vector3.forward * 0.04f, radius * 2.7f, mat);
            Box(name + "Bracket", staticRoot, new Vector3((x - radius - RefugeFront - 0.1f) * 0.5f, overY, RefugeZ + side * 0.9f),
                new Vector3(RefugeFront + 0.1f + x - radius, 0.03f, 0.05f), mDarkMetal);
        }
    }

    // Concrete-lined recess with a bench, water and a stretcher. The rib is left open here (see BuildDrift), and the
    // portal frame covers the edges of the opening. The trainee cannot walk in: it lies outside the walking limit.
    void BuildRefugeBay()
    {
        const float half = 1.3f, front = RefugeFront, frameBack = 3.04f, back = 4.4f, height = 2.05f;
        // Distances from the centre line, on the left side.
        Vector3 At(float outward, float y, float z) { return new Vector3(-outward, y, RefugeZ + z); }
        Material amber = Reflective(Glow(new Color(0.85f, 0.65f, 0.05f))), canvas = Lit(new Color(0.62f, 0.36f, 0.12f), null, 1f, 0.1f);
        Material water = Worn(Lit(new Color(0.12f, 0.3f, 0.55f), null, 1f, 0.45f), MineFinish.Strip.Smooth);
        Color light = new Color(0.7f, 1f, 0.8f);

        using (bender.Rigid(RefugeZ, staticRoot, envRoot))
        {
            Box("RefugeFloor", staticRoot, At((front + back) * 0.5f, 0f, 0f), new Vector3(back - front, 0.06f, half * 2f + 0.3f), mConcrete);
            Box("RefugeBack", staticRoot, At(back + 0.06f, height * 0.5f, 0f), new Vector3(0.12f, height + 0.3f, half * 2f + 0.3f), mConcrete);
            Box("RefugeRoof", staticRoot, At((frameBack + back) * 0.5f, height + 0.08f, 0f), new Vector3(back - frameBack, 0.16f, half * 2f + 0.3f), mConcrete);
            Box("RefugeHeader", staticRoot, At((front + frameBack) * 0.5f, height + 0.36f, 0f), new Vector3(frameBack - front, 0.72f, half * 2f), mConcrete);
            foreach (float side in new[] { -1f, 1f })
            {
                Box("RefugeSide", staticRoot, At((frameBack + back) * 0.5f, height * 0.5f, side * (half + 0.08f)), new Vector3(back - frameBack, height + 0.3f, 0.16f), mConcrete);
                Box("RefugeJamb", staticRoot, At((front + frameBack) * 0.5f, 1.32f, side * (half + 0.275f)), new Vector3(frameBack - front, 2.9f, 0.55f), mConcrete);
                Box("RefugeEdge", staticRoot, At(front - 0.004f, 1.05f, side * (half + 0.08f)), new Vector3(0.008f, 1.7f, 0.07f), amber);
                Box("BenchLeg", staticRoot, At(4.12f, 0.23f, side * 0.95f), new Vector3(0.36f, 0.4f, 0.08f), mTimber);
            }
            Box("BenchSeat", staticRoot, At(4.12f, 0.455f, 0f), new Vector3(0.44f, 0.05f, 2.3f), mTimber);
            Rod("WaterCan", staticRoot, At(3.3f, 0.03f, -0.98f), At(3.3f, 0.62f, -0.98f), 0.36f, water);
            Rod("WaterCanLid", staticRoot, At(3.3f, 0.62f, -0.98f), At(3.3f, 0.66f, -0.98f), 0.2f, mDarkMetal);
            Box("StoreBox", staticRoot, At(4.1f, 0.6f, -0.75f), new Vector3(0.34f, 0.24f, 0.46f), mYellow);

            // Stretcher standing against the side wall.
            foreach (float x in new[] { -0.2f, 0.2f })
                Rod("StretcherPole", staticRoot, At(3.6f + x, 0.03f, 1.05f), At(3.6f + x, 1.85f, 1.22f), 0.035f, mTimber);
            Box("StretcherCanvas", staticRoot, At(3.6f, 0.95f, 1.135f), new Vector3(0.4f, 1.45f, 0.02f), canvas, Quaternion.Euler(5.3f, 0f, 0f));

            Sign("RefugeSign", staticRoot, At(front - 0.02f, height + 0.52f, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector2(1.5f, 0.3f),
                 new Color(0f, 0.45f, 0.2f), Color.white, "REFUGE BAY", 1.6f, true, Color.white);

            Vector3 lens = At(3.5f, height - 0.05f, 0f);
            Box("RefugeLampHousing", staticRoot, lens + Vector3.up * 0.03f, new Vector3(0.2f, 0.05f, 0.5f), mDarkMetal);
            Box("RefugeLampLens", staticRoot, lens, new Vector3(0.14f, 0.03f, 0.4f), LampGlass(Glow(light)));
            Light l = PointLight("RefugeLamp", envRoot, lens + Vector3.down * 0.25f, light, 7f, 1.3f);
            dresser.Halo(envRoot, lens + Vector3.down * 0.04f, l, light, glows, 0.25f, 0.8f, false);
        }
    }
}
