using System.Collections.Generic;
using UnityEngine;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 1 (Overgrown Highway content) is a SUSPENSION BRIDGE:
    ///   • white concrete parapets with a blue stripe along both road edges (replace the steel guard rails),
    ///   • lamp posts leaning over the road (one per side per segment, staggered),
    ///   • every second 30 m segment: a red-orange tower (two legs + two cross beams over the road) with a fan of
    ///     white stay cables down to the deck edges.
    /// Every part is built ONCE, merged into one mesh per material, and shared by all segments, so the bridge
    /// scrolls and recycles with the road for a handful of draw calls per segment and no per-frame work.
    /// Wrecks, vines, rocks, pines and the plant monsters of the level stay as they are.
    /// </summary>
    public partial class EndlessRoadManager
    {
        private const float BRIDGE_PARAPET_X = GUARDRAIL_X;       // centre line of the parapets (rails used to be here)
        private const float BRIDGE_TOWER_X = GUARDRAIL_X + 0.5f;  // tower legs just outside the parapets, clear of the wrecks
        private const float BRIDGE_TOWER_H = 20f;
        private const int BRIDGE_TOWER_EVERY = 2;                 // towers every 60 m (NUM_SEGMENTS is even, so spacing stays even on recycle)

        private static readonly Color C_BRIDGE_TOWER = new Color(0.86f, 0.36f, 0.24f);
        private static readonly Color C_BRIDGE_CABLE = new Color(0.95f, 0.95f, 0.97f);
        private static readonly Color C_BRIDGE_WALL = new Color(0.92f, 0.93f, 0.96f);
        private static readonly Color C_BRIDGE_STRIPE = new Color(0.20f, 0.45f, 0.85f);
        private static readonly Color C_BRIDGE_POLE = new Color(0.30f, 0.33f, 0.40f);
        private static readonly Color C_BRIDGE_LAMP = new Color(1f, 0.95f, 0.78f);

        private static List<KeyValuePair<Material, Mesh>> s_bridgeDeck, s_bridgeTower;

        /// <summary>True when the current content is the bridge level (played as Level 1).</summary>
        private bool IsBridgeLevel => (currentLevel == 2 || ArenaMode) && !Level4Graveyard.IsActive && !Level5Desert.IsActive && !Level6Frost.IsActive && !Level7Lake.IsActive && !Level8Citadel.IsActive && !Level9Jungle.IsActive;   // Level 4 is the graveyard, Level 5 is desert sandstorm

        private void CreateBridgeSegment(Transform parent, int segmentIndex)
        {
            if (s_bridgeDeck == null) BuildBridgeMeshes();
            var root = new GameObject("Bridge").transform;
            root.SetParent(parent, false);
            AddBridgeMeshes(root, s_bridgeDeck);
            // Level 3 has the real suspension bridge (L3SuspensionBridge): no extra procedural towers there
            if (segmentIndex % BRIDGE_TOWER_EVERY == 0 && !Level3Bridge.IsActive) AddBridgeMeshes(root, s_bridgeTower);
        }

        private static void AddBridgeMeshes(Transform root, List<KeyValuePair<Material, Mesh>> parts)
        {
            foreach (var kv in parts)
            {
                var go = new GameObject(kv.Key.name);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = kv.Value;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // tall towers would shade the whole road
                mr.receiveShadows = true;
            }
        }

        private static void BuildBridgeMeshes()
        {
            Material tower = BridgeMat("Bridge_Tower", C_BRIDGE_TOWER, 0.35f), cable = BridgeMat("Bridge_Cable", C_BRIDGE_CABLE, 0.6f);
            Material wall = BridgeMat("Bridge_Parapet", C_BRIDGE_WALL, 0.3f), stripe = BridgeMat("Bridge_Stripe", C_BRIDGE_STRIPE, 0.4f);
            Material pole = BridgeMat("Bridge_Pole", C_BRIDGE_POLE, 0.5f), lamp = BridgeMat("Bridge_Lamp", C_BRIDGE_LAMP, 0.1f);
            if (lamp.HasProperty("_EmissionColor")) { lamp.EnableKeyword("_EMISSION"); lamp.SetColor("_EmissionColor", C_BRIDGE_LAMP * 0.8f); }

            float len = SEGMENT_LENGTH, mid = len * 0.5f;

            // ── deck dressing, every segment ──
            var deck = new GameObject("BridgeDeckTemp").transform;
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * BRIDGE_PARAPET_X;
                Box(deck, new Vector3(x, 0.35f, mid), new Vector3(0.4f, 0.7f, len), wall);              // parapet
                Box(deck, new Vector3(x, 0.52f, mid), new Vector3(0.42f, 0.1f, len), stripe);           // blue band
                Box(deck, new Vector3(x - side * 0.25f, 0.012f, mid), new Vector3(0.14f, 0.02f, len), stripe);   // blue edge line on the asphalt
            }
            Lamp(deck, -BRIDGE_PARAPET_X - 0.05f, 7.5f, +1, pole, lamp);
            Lamp(deck, BRIDGE_PARAPET_X + 0.05f, 22.5f, -1, pole, lamp);
            s_bridgeDeck = Combine(deck);

            // ── suspension tower + stay cables, every second segment ──
            var tw = new GameObject("BridgeTowerTemp").transform;
            // tower in the gap between the wreck slots (3 / 12.5 / 22 m) of this segment and the next one
            float H = BRIDGE_TOWER_H, X = BRIDGE_TOWER_X, zc = len - 2.5f;
            foreach (float s in new[] { -1f, 1f })
                Box(tw, new Vector3(s * X, H * 0.5f - 1.5f, zc), new Vector3(0.9f, H + 3f, 1.1f), tower);      // legs
            Box(tw, new Vector3(0f, H, zc), new Vector3(X * 2f + 0.9f, 1.0f, 1.1f), tower);                     // top beam over the road
            Box(tw, new Vector3(0f, H * 0.55f, zc), new Vector3(X * 2f + 0.9f, 0.7f, 0.9f), tower);             // middle beam
            foreach (float s in new[] { -1f, 1f })
                for (int k = 1; k <= 5; k++)
                    foreach (float dir in new[] { -1f, 1f })
                    {
                        Vector3 top = new Vector3(s * X, H - 0.8f - k * 0.5f, zc);
                        Vector3 bottom = new Vector3(s * (BRIDGE_PARAPET_X + 0.1f), 0.7f, zc + dir * k * 5.5f);
                        var c = Box(tw, (top + bottom) * 0.5f, new Vector3(0.07f, 0.07f, (top - bottom).magnitude), cable);
                        c.transform.localRotation = Quaternion.LookRotation(top - bottom);
                    }
            s_bridgeTower = Combine(tw);
        }

        private static void Lamp(Transform t, float x, float z, int towardRoad, Material pole, Material lamp)
        {
            Cyl(t, new Vector3(x, 2.6f, z), new Vector3(0.14f, 2.6f, 0.14f), pole);
            Box(t, new Vector3(x + towardRoad * 0.6f, 5.15f, z), new Vector3(1.3f, 0.1f, 0.12f), pole);
            Box(t, new Vector3(x + towardRoad * 1.15f, 5.05f, z), new Vector3(0.45f, 0.12f, 0.22f), lamp);
        }

        private static Material s_l3Water, s_l3Glint, s_l3Slab, s_l3Girder;

        /// <summary>
        /// LEVEL 3 (Bridge Collapse) sides: no grass, rocks or wrecks — the deck ends at the parapets with a thick concrete
        /// edge and a red steel girder under it, and far below there is only the river (with a few light glints).
        /// </summary>
        private void CreateLevel3BridgeSides(Transform root)
        {
            if (s_l3Water == null)
            {
                s_l3Water = BridgeMat("L3_River", new Color(0.13f, 0.36f, 0.45f), 0.85f);
                s_l3Glint = BridgeMat("L3_RiverGlint", new Color(0.55f, 0.78f, 0.85f), 0.9f);
                s_l3Slab = BridgeMat("L3_DeckEdge", new Color(0.7f, 0.7f, 0.68f), 0.15f);
                s_l3Girder = BridgeMat("L3_Girder", new Color(0.78f, 0.27f, 0.16f), 0.35f);
            }
            float len = SEGMENT_LENGTH, mid = len * 0.5f;
            float edge = BRIDGE_PARAPET_X + 0.2f;
            foreach (float s in new[] { -1f, 1f })
            {
                Box(root, new Vector3(s * (edge + 0.25f), -0.55f, mid), new Vector3(0.5f, 1.2f, len + 0.02f), s_l3Slab);     // deck edge
                Box(root, new Vector3(s * (edge - 0.6f), -1.9f, mid), new Vector3(0.35f, 1.6f, len + 0.02f), s_l3Girder);  // box girder
                Box(root, new Vector3(s * (edge - 0.6f), -1.05f, mid), new Vector3(0.7f, 0.12f, len + 0.02f), s_l3Girder); // girder flange
            }
            Box(root, new Vector3(0f, -0.65f, mid), new Vector3(edge * 2f, 1.2f, len + 0.02f), s_l3Slab);                     // deck slab under the road
            var water = Box(root, new Vector3(0f, -26f, mid), new Vector3(260f, 0.2f, len + 0.5f), s_l3Water);
            foreach (var r in water.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var rnd = new System.Random(GetHashCode() ^ (int)(root.position.z * 10f));
            for (int i = 0; i < 7; i++)
            {
                float x = ((float)rnd.NextDouble() < 0.5f ? -1f : 1f) * (9f + (float)rnd.NextDouble() * 40f);
                Box(root, new Vector3(x, -25.85f, (float)rnd.NextDouble() * len), new Vector3(1.5f + (float)rnd.NextDouble() * 4f, 0.05f, 0.25f), s_l3Glint);
            }
        }

        private static Material BridgeMat(string name, Color c, float gloss)
        {
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse")) { name = name, color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            return m;
        }

        private static GameObject Box(Transform parent, Vector3 pos, Vector3 scale, Material mat) => Prim(PrimitiveType.Cube, parent, pos, scale, mat);
        private static GameObject Cyl(Transform parent, Vector3 pos, Vector3 scale, Material mat) => Prim(PrimitiveType.Cylinder, parent, pos, scale, mat);

        private static GameObject Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Merges every renderer under temp into one mesh per material (positions relative to temp).</summary>
        private static List<KeyValuePair<Material, Mesh>> Combine(Transform temp)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            foreach (var mf in temp.GetComponentsInChildren<MeshFilter>())
            {
                var mat = mf.GetComponent<MeshRenderer>().sharedMaterial;
                if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = temp.worldToLocalMatrix * mf.transform.localToWorldMatrix });
            }
            var result = new List<KeyValuePair<Material, Mesh>>();
            foreach (var kv in groups)
            {
                var m = new Mesh { name = "Bridge_" + kv.Key.name };
                m.CombineMeshes(kv.Value.ToArray(), true, true);
                m.RecalculateBounds();
                m.UploadMeshData(true);
                result.Add(new KeyValuePair<Material, Mesh>(kv.Key, m));
            }
            Object.DestroyImmediate(temp.gameObject);
            return result;
        }
    }
}
