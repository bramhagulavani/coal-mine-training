using UnityEngine;
using UnityEngine.Rendering;
using CoalMineVR.MineSim;

namespace CoalMineVR.Conveyor
{
    /// <summary>
    /// Draws the coal of the long belt with GPU instancing: one group per belt section and lump shape, and only
    /// for sections near the trainee. Lumps that follow each other share a shape, so a section normally needs
    /// one or two groups. Allocates nothing while running.
    /// </summary>
    internal sealed class CoalBatches
    {
        /// <summary>
        /// Created by the menu CoalMineVR/VR/Create Instanced Coal Material. Unity leaves the instancing shaders
        /// out of a build when no material asset uses them.
        /// </summary>
        public const string BuildMaterial = "MineSim/InstancedLit";

        private const float LumpReach = 0.25f;  // furthest a lump sticks out beyond its centre, with a margin

        private readonly BeltRoute route;
        private readonly Mesh[] meshes;
        private readonly RenderParams[] looks;  // one per section, with its own bounds
        private readonly bool[] near;
        private readonly bool instanced;

        private readonly int[] section, count, start;
        private readonly Matrix4x4[] matrices;

        public CoalBatches(BeltRoute route, ConveyorBody body, int pieces, Mesh[] meshes, Material material)
        {
            this.route = route;
            this.meshes = meshes;
            section = new int[pieces];
            matrices = new Matrix4x4[pieces];
            count = new int[route.Sections * meshes.Length];
            start = new int[count.Length];
            near = new bool[route.Sections];

            instanced = SystemInfo.supportsInstancing && (Application.isEditor || Resources.Load<Material>(BuildMaterial) != null);
            if (!instanced)
                Debug.LogWarning("[Conveyor] GPU instancing is not available, so every lump needs its own draw call. " +
                                 "Run CoalMineVR/VR/Create Instanced Coal Material and build again.");

            looks = new RenderParams[route.Sections];
            for (int i = 0; i < looks.Length; i++)
                looks[i] = new RenderParams(material)
                {
                    worldBounds = BoundsOf(i, body.Height),
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    lightProbeUsage = LightProbeUsage.Off
                };
        }

        private Bounds BoundsOf(int index, float height)
        {
            Bounds bounds = new Bounds(route.ToWorld(new Vector3(0f, height, route.Border(index))), Vector3.zero);
            foreach (float at in route.Steps(route.Border(index), route.Border(index + 1)))
                bounds.Encapsulate(route.ToWorld(new Vector3(0f, height, at)));
            bounds.Expand(2f * (LumpReach + CoalFlow.FallDepth));
            return bounds;
        }

        public void Show(int index, bool isNear)
        {
            near[index] = isNear;
        }

        /// <summary>Sorts the lumps into groups. Needed only after the belt moved or other sections became near.</summary>
        public void Refresh(CoalFlow flow, ConveyorBody body)
        {
            System.Array.Clear(count, 0, count.Length);
            for (int i = 0; i < section.Length; i++)
            {
                ref readonly CoalFlow.Piece piece = ref flow[i];
                section[i] = -1;
                if (piece.state == CoalFlow.State.Pooled) continue;
                int at = route.SectionAt(ConveyorBody.LoadZ + piece.distance);
                if (!near[at]) continue;
                section[i] = at;
                count[at * meshes.Length + piece.shape]++;
            }

            int next = 0;
            for (int i = 0; i < count.Length; i++)
            {
                start[i] = next;
                next += count[i];
                count[i] = 0;   // counted again while filling
            }

            for (int i = 0; i < section.Length; i++)
            {
                if (section[i] < 0) continue;
                ref readonly CoalFlow.Piece piece = ref flow[i];
                int group = section[i] * meshes.Length + piece.shape;
                Vector3 place = body.PlaceOf(piece);
                matrices[start[group] + count[group]++] =
                    Matrix4x4.TRS(route.ToWorld(place), route.RotationAt(place.z) * piece.rotation, Vector3.one * piece.size);
            }
        }

        public void Draw()
        {
            for (int i = 0; i < count.Length; i++)
            {
                if (count[i] == 0) continue;
                ref readonly RenderParams look = ref looks[i / meshes.Length];
                Mesh mesh = meshes[i % meshes.Length];
                if (instanced) Graphics.RenderMeshInstanced(look, mesh, 0, matrices, count[i], start[i]);
                else
                    for (int k = 0; k < count[i]; k++) Graphics.RenderMesh(look, mesh, 0, matrices[start[i] + k]);
            }
        }

        /// <summary>Groups drawn at the moment and lumps in them. For tests.</summary>
        public (int groups, int lumps) Load()
        {
            int groups = 0, lumps = 0;
            foreach (int n in count)
            {
                if (n > 0) groups++;
                lumps += n;
            }
            return (groups, lumps);
        }
    }
}
