using System.Collections.Generic;
using UnityEngine;
using TMPro;
using CoalMineVR.MineSim;
using CoalMineVR.Scenarios;

/// <summary>
/// Moving effects of the curved mine: shadows of the cap lamp, depth of field, running water and drifting dust.
/// They exist at high quality only. On the straight route, which marker mode uses too, nothing here is created.
/// </summary>
public partial class MineSimulationManager
{
    [Header("Curved Tunnel Effects")]
    [SerializeField] private MineEffectSettings effects = new MineEffectSettings();

    private ShadowMeshes shadowMeshes;          // null when the cap lamp throws no shadows
    private FlowingWater water;                 // null when not used
    private FocusBlur focusBlur;                // null when not used
    private readonly List<Renderer> keepSharp = new List<Renderer>();
    private readonly Plane[] viewPlanes = new Plane[6];
    private Quaternion lastView = Quaternion.identity;
    private float stillFor;
    private bool shadowsWanted;

    private bool HighEffects { get { return !path.IsStraight && !ScenarioQuality.IsLow; } }
    private bool CalmFlashes { get { return !path.IsStraight && effects.calmFlashes; } }

    // ---------------------------------------------------------------- Start and end
    // Before the mine is built, because the shadow meshes are made together with the sections.
    void StartEffects()
    {
        styled = false;     // the lamps and signs of the mine keep their own colours on every visit
        if (!HighEffects || !effects.capLampShadows) return;
        shadowsWanted = true;
        ApplyShadows(true);
        if (ShadowPipeline.Active) shadowMeshes = new ShadowMeshes(runtimeAssets);
        else
        {
            shadowsWanted = false;
            Debug.Log("[MineSim] The cap lamp throws no shadows because Resources/" + ShadowPipeline.AssetName +
                      " is missing. Run CoalMineVR > VR > Create Mine Shadow Settings once.");
        }
    }

    void ApplyShadows(bool on)
    {
        if (on) on = ShadowPipeline.TryStart();
        else ShadowPipeline.Stop();
        if (capLamp != null) capLamp.shadows = on ? LightShadows.Hard : LightShadows.None;
    }

    // Every way out ends here: debrief, failure, menu, retry and a closed scene. Safe to call more than once.
    void StopEffects()
    {
        shadowsWanted = false;
        ApplyShadows(false);
        if (focusBlur != null) focusBlur.Stop();
    }

    void OnApplicationPause(bool paused)
    {
        if (paused && focusBlur != null) focusBlur.Stop();
        if (shadowsWanted) ApplyShadows(!paused);
    }

    void OnApplicationQuit()
    {
        StopEffects();
    }

    void OnDisable()
    {
        StopEffects();
    }

    // ---------------------------------------------------------------- Water
    void BuildWater()
    {
        if (!HighEffects || !effects.flowingWater) return;
        Material material = CmvrCaveKit.Pbr(runtimeAssets, "MineWater", null, Color.white, 1f, 1f, 0f, true);
        MakeTransparent(material);
        water = new FlowingWater(material);
        water.AddDrain(-2.2f, -1.935f, -0.03f, DrainFromZ, DrainToZ);

        // Two wet places on the left rib, where the water reaches the drain. No sign, bolt or pipe bracket is behind them.
        int rings = Mathf.CeilToInt(driftTunnel.length / driftTunnel.step);
        float ringStep = driftTunnel.length / rings;
        foreach (float z in new[] { 38.4f, 66.9f })
            water.AddWall(driftTunnel, ringStep, Mathf.RoundToInt((z - driftTunnel.origin.z) / ringStep), 7, 2.35f);
        water.Spawn(staticRoot, runtimeAssets);
    }

    // ---------------------------------------------------------------- After the mine is built
    void FinishEffects()
    {
        if (water != null)
            foreach (MeshRenderer mr in staticRoot.GetComponentsInChildren<MeshRenderer>())
                if (mr.name == FlowingWater.ObjectName) water.AddPiece(mr, tunnelView.Sight.Locate(mr.bounds.center).z);
        if (!HighEffects || !effects.depthOfField) return;
        focusBlur = new FocusBlur(cam, runtimeAssets);

        // Text, warnings and hazards. The blur starts behind the last of them that is in view.
        foreach (TMP_Text text in envRoot.GetComponentsInChildren<TMP_Text>(true)) keepSharp.Add(text.GetComponent<Renderer>());
        AddSharp(strataSlab);
        AddSharp(soundingTape.transform);
        AddSharp(cageGate);
        AddSharp(envRoot.Find("GasZone"));
        AddSharp(envRoot.Find("SelfRescuerStation"));
        foreach (Transform rock in rubble) AddSharp(rock);
        foreach (Rigidbody rock in looseRocks) AddSharp(rock.transform);
    }

    void AddSharp(Transform item)
    {
        if (item == null) return;
        foreach (MeshRenderer mr in item.GetComponentsInChildren<MeshRenderer>(true))
            if (!keepSharp.Contains(mr)) keepSharp.Add(mr);
    }

    // ---------------------------------------------------------------- Every frame, after the camera has moved
    void UpdateEffectsLate(float dt)
    {
        if (water != null) water.Update(dt, basePos.z);
        if (dustMotes != null && HighEffects && effects.driftingDust) DriftDust(dt);
        if (focusBlur != null) UpdateFocusBlur(dt);
    }

    // Fresh air comes in along the drift. When the main fan has tripped, the dust only hangs in the air.
    private float airSpeed = 0.16f;

    void DriftDust(float dt)
    {
        airSpeed = Mathf.MoveTowards(airSpeed, gasStarted ? 0.01f : 0.16f, dt * 0.03f);
        Vector3 wind = path.RotationAt(basePos.z) * Vector3.forward * airSpeed;
        ParticleSystem.VelocityOverLifetimeModule drift = dustMotes.velocityOverLifetime;
        drift.enabled = true;
        drift.space = ParticleSystemSimulationSpace.World;
        drift.x = wind.x;
        drift.y = wind.y;
        drift.z = wind.z;
    }

    void UpdateFocusBlur(float dt)
    {
        const float settle = 0.35f, turnLimit = 6f, behindObject = 2f;    // seconds, degrees per second, metres
        Transform eye = cam.transform;
        float turned = Quaternion.Angle(lastView, eye.rotation);
        lastView = eye.rotation;
        stillFor = !moving && turned <= turnLimit * dt ? stillFor + dt : 0f;

        // From the gas leak to the lift there is smoke or haze, and everything has to stay as clear as it can be.
        bool smoke = gasStarted && !(debriefOpen && survived);
        if (moving || smoke || arMarkerMode || (cinematicLock && !debriefOpen))
        {
            focusBlur.Stop();
            return;
        }
        bool wanted = stillFor >= settle && (decisionOpen || debriefOpen || focused != null);
        focusBlur.Update(dt, wanted, wanted ? SharpDistance(eye, focused == null ? 4f : Vector3.Distance(eye.position, focused.collider.bounds.center) + behindObject) : 0f);
    }

    // Distance behind the furthest text, warning or hazard in the picture.
    float SharpDistance(Transform eye, float atLeast)
    {
        const float margin = 0.5f;
        GeometryUtility.CalculateFrustumPlanes(cam, viewPlanes);
        for (int i = 0; i < keepSharp.Count; i++)
        {
            Renderer item = keepSharp[i];
            if (item == null || item.forceRenderingOff || !item.enabled || !item.gameObject.activeInHierarchy) continue;
            Bounds box = item.bounds;
            if (!GeometryUtility.TestPlanesAABB(viewPlanes, box)) continue;
            atLeast = Mathf.Max(atLeast, Vector3.Dot(box.center - eye.position, eye.forward) + box.extents.magnitude + margin);
        }
        return atLeast;
    }
}
