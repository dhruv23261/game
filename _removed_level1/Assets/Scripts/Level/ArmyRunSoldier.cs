using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 1 SQUAD — the Meshy "Tactical Soldier", rigged on Mixamo:
    ///
    ///   Resources/ArmyRun/Mixamo/Soldier/Character.fbx   skinned mesh + "Firing Rifle" (walk-and-shoot loop, made in place)
    ///                                    Death.fbx       "Dying" (animation only)
    ///                                    Roar.fbx        "Taunt" (animation only, victory)
    ///   Resources/ArmyRun/Baked/Tex/Soldier             texture
    ///   Resources/ArmyRun/Level1/RifleLow               700-triangle rifle (decimated Meshy assault rifle)
    ///
    /// Mobile budget: up to 36 squad soldiers are skinned at once, so each squad copy gets a vertex-clustered
    /// mesh (≈35 000 → a few thousand triangles, bone weights kept), 2-bone skinning and no shadows.
    /// The commander keeps the full mesh. Animation runs on a tiny PlayableGraph per soldier (no controller asset).
    /// </summary>
    public static class ArmyRunSoldier
    {
        public const string FOLDER = "ArmyRun/Mixamo/Soldier/";
        private const string RIFLE = "ArmyRun/Level1/RifleLow";

        public static bool Available => Resources.Load<GameObject>(FOLDER + "Character") != null;

        private static readonly Dictionary<long, Mesh> s_lods = new Dictionary<long, Mesh>();
        private static Material s_rifleMat;
        /// <summary>Rifle height on the soldier (× body height) — bullets leave from here (ArmyRunLevel.Combat).</summary>
        public const float MUZZLE_Y = 0.79f;
        /// <summary>Muzzle distance in front of the soldier (× body height).</summary>
        public const float MUZZLE_Z = 0.4f;

        /// <summary>
        /// Template (inactive) of a soldier 'height' metres tall, feet on 0, facing +Z.
        /// grid > 0 = simplify the skinned mesh on a grid of that many cells over the height (crowd copies).
        /// </summary>
        public static GameObject BuildTemplate(string name, float height, Transform parent, int grid)
        {
            // squad copies: CharacterLOD.fbx = the same rigged soldier simplified offline with a quality simplifier
            // (35k → 12k triangles, 0.27 % shape error, UV seams + skin + animation untouched;
            // game/scripts/mixamo/skinned_lod.js). The runtime grid simplifier is only a fallback.
            GameObject prefab = null;
            if (grid > 0) { prefab = Resources.Load<GameObject>(FOLDER + "CharacterLOD"); if (prefab != null) grid = 0; }
            if (prefab == null) prefab = Resources.Load<GameObject>(FOLDER + "Character");
            if (prefab == null) return null;
            AnimationClip fire = Clip("Character"), death = Clip("Death"), taunt = Clip("Roar");
            if (fire == null) return null;

            var tmpl = new GameObject(name);
            tmpl.SetActive(false);
            tmpl.transform.SetParent(parent, false);
            var model = Object.Instantiate(prefab, tmpl.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            Material mat = ArmyRunMixamo.BuildMaterial("Soldier");
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (grid > 0 && smr.sharedMesh != null) smr.sharedMesh = Simplified(smr.sharedMesh, grid);
                if (mat != null)
                {
                    var mats = new Material[smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 1];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    smr.sharedMaterials = mats;
                }
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.receiveShadows = false;
                smr.quality = SkinQuality.Bone4;                 // full Mixamo weights: no joint creasing
                smr.updateWhenOffscreen = false;
                smr.skinnedMotionVectors = false;
                Bounds eb = smr.localBounds; eb.Expand(1.2f); smr.localBounds = eb;
            }

            // height + feet on 0 + centred, measured in the bind pose
            tmpl.SetActive(true);
            Bounds b = ArmyRunModels.MeasureBounds(model);
            if (b.size.y > 1e-4f)
            {
                float s = height / b.size.y;
                model.transform.localScale *= s;
                Vector3 c = tmpl.transform.InverseTransformPoint(b.center);
                Vector3 min = tmpl.transform.InverseTransformPoint(b.min);
                model.transform.localPosition = new Vector3(-c.x * s, -min.y * s, -c.z * s);
            }

            var anim = model.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            Transform rifle = AttachRifle(model, height, out Vector3 grip);
            tmpl.SetActive(false);

            var rig = tmpl.AddComponent<ArmySoldierRig>();
            rig.animator = anim;
            rig.fire = fire;
            rig.death = death;
            rig.taunt = taunt;
            rig.rifle = rifle;
            rig.rightHand = FindBone(model.transform, "RightHand");
            rig.leftHand = FindBone(model.transform, "LeftHand");
            rig.gripLocal = grip;
            rig.palm = height * 0.035f;
            rig.spine = FindBone(model.transform, "Spine2") ?? FindBone(model.transform, "Spine1");
            return tmpl;
        }

        private static AnimationClip Clip(string file)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(FOLDER + file))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        // ═════════════════════════════════════ Rifle ══

        /// <summary>
        /// The rifle mesh, a real rifle's size (≈ 0.36 × body height). ArmySoldierRig puts it into the hands every
        /// frame after the animation has moved them: grip in the right hand, barrel through the left hand — so it
        /// stays in the hands through firing, dying and the taunt. (Parenting it to one hand bone once at load
        /// time pointed it at the sky; fixing it to the body made it float in front of the face.)
        /// grip = the grip point in rifle mesh units.
        /// </summary>
        private static Transform AttachRifle(GameObject model, float height, out Vector3 grip)
        {
            grip = Vector3.zero;
            var src = Resources.Load<GameObject>(RIFLE);
            var mf = src != null ? src.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return null;
            Transform holder = model.transform.parent != null ? model.transform.parent : model.transform;

            const float RIFLE_LEN = 0.714f;          // mesh: stock z = -0.237 … muzzle z = +0.477, up = +Y, grip ≈ (0, −0.03, −0.05)
            float s = height * 0.27f / RIFLE_LEN;    // compact game-style rifle (0.27 × body height)
            grip = new Vector3(0f, -0.03f, -0.05f);                         // rifle mesh units (scaled at use)

            var gun = new GameObject("Rifle");
            gun.transform.SetParent(holder, false);
            gun.transform.localPosition = new Vector3(height * 0.02f, height * MUZZLE_Y, height * 0.13f);   // until the first frame
            gun.transform.localRotation = Quaternion.identity;
            gun.transform.localScale = Vector3.one * s;
            gun.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = gun.AddComponent<MeshRenderer>();
            // the Meshy rifle's own colour texture, on the bright two-sided character shader: Standard + its metallic
            // map rendered it almost black on the phone; this keeps the blue / orange paint vivid
            if (s_rifleMat == null)
            {
                var meshy = Resources.Load<Material>("Materials/M_MeshyAssaultRifle");
                var baseMat = Resources.Load<Material>(ArmyRunBakedModels.TEX_MAT);
                if (meshy != null && meshy.mainTexture != null && baseMat != null)
                {
                    s_rifleMat = new Material(baseMat) { name = "SoldierRifle", mainTexture = meshy.mainTexture, color = new Color(1.3f, 1.3f, 1.3f) };
                    if (s_rifleMat.HasProperty("_Glossiness")) s_rifleMat.SetFloat("_Glossiness", 0.55f);
                    if (meshy.HasProperty("_BumpMap") && s_rifleMat.HasProperty("_BumpMap")) s_rifleMat.SetTexture("_BumpMap", meshy.GetTexture("_BumpMap"));
                }
                else s_rifleMat = meshy;
            }
            if (s_rifleMat == null)
            {
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse");
                s_rifleMat = new Material(sh) { name = "SoldierRifle", color = new Color(0.16f, 0.17f, 0.19f) };
                if (s_rifleMat.HasProperty("_Glossiness")) s_rifleMat.SetFloat("_Glossiness", 0.45f);
                if (s_rifleMat.HasProperty("_Metallic")) s_rifleMat.SetFloat("_Metallic", 0.35f);
            }
            mr.sharedMaterial = s_rifleMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return gun.transform;
        }

        private static Transform FindBone(Transform root, string suffix)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(suffix)) return t;
            return null;
        }

        // ═════════════════════════════════════ Crowd LOD ══

        /// <summary>
        /// Vertex clustering on a grid (cell = mesh height / grid), split by UV cell so texture seams survive.
        /// Each cluster keeps its first vertex (position, UV, bone weights), so the result skins exactly like
        /// the source. Degenerate / duplicate triangles are dropped. Cached per (mesh, grid).
        /// </summary>
        public static Mesh Simplified(Mesh src, int grid)
        {
            long key = ((long)src.GetHashCode() << 16) ^ grid;
            if (s_lods.TryGetValue(key, out var cached) && cached != null) return cached;
            if (!src.isReadable) { Debug.LogWarning("[ArmyRun] soldier mesh not readable — crowd uses the full mesh"); return src; }

            Vector3[] pos = src.vertices;
            Vector2[] uv = src.uv;
            BoneWeight[] bw = src.boneWeights;
            bool hasUv = uv != null && uv.Length == pos.Length, hasBw = bw != null && bw.Length == pos.Length;
            Bounds b = src.bounds;
            float cell = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) / grid;
            const float UV_CELL = 1f / 40f;

            var map = new Dictionary<long, int>(pos.Length / 4);
            var remap = new int[pos.Length];
            var nPos = new List<Vector3>(); var nUv = new List<Vector2>(); var nBw = new List<BoneWeight>();
            for (int i = 0; i < pos.Length; i++)
            {
                Vector3 p = pos[i] - b.min;
                long k = (long)(p.x / cell) | ((long)(p.y / cell) << 10) | ((long)(p.z / cell) << 20);
                if (hasUv) k |= ((long)Mathf.FloorToInt(Mathf.Repeat(uv[i].x, 1f) / UV_CELL) << 30) | ((long)Mathf.FloorToInt(Mathf.Repeat(uv[i].y, 1f) / UV_CELL) << 40);
                if (!map.TryGetValue(k, out int id))
                {
                    id = nPos.Count; map[k] = id;
                    nPos.Add(pos[i]);
                    if (hasUv) nUv.Add(uv[i]);
                    if (hasBw) nBw.Add(bw[i]);
                }
                remap[i] = id;
            }

            var m = new Mesh { name = src.name + "_LOD" + grid };
            if (nPos.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(nPos);
            if (hasUv) m.SetUVs(0, nUv);
            m.subMeshCount = src.subMeshCount;
            var seen = new HashSet<long>();
            int tris = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                int[] t = src.GetTriangles(sm);
                var nt = new List<int>(t.Length / 4);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int a = remap[t[i]], c = remap[t[i + 1]], d = remap[t[i + 2]];
                    if (a == c || c == d || a == d) continue;
                    int lo = Mathf.Min(a, Mathf.Min(c, d)), hi = Mathf.Max(a, Mathf.Max(c, d)), mid = a + c + d - lo - hi;
                    long tk = ((long)lo << 42) | ((long)mid << 21) | (long)hi;
                    if (!seen.Add(tk)) continue;
                    nt.Add(a); nt.Add(c); nt.Add(d);
                }
                m.SetTriangles(nt, sm);
                tris += nt.Count / 3;
            }
            if (hasBw) m.boneWeights = nBw.ToArray();
            m.bindposes = src.bindposes;
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.UploadMeshData(true);
            Debug.Log($"[ArmyRun] soldier crowd LOD: {src.vertexCount} → {nPos.Count} verts, {tris} triangles (grid {grid})");
            s_lods[key] = m;
            return m;
        }
    }

    /// <summary>
    /// Squad soldier animation without an AnimatorController: one PlayableGraph (fire loop / death / taunt),
    /// updated by Unity's animation system with the Animator (so culling and multithreading still apply).
    /// </summary>
    public class ArmySoldierRig : MonoBehaviour
    {
        public Animator animator;
        public AnimationClip fire, death, taunt;
        public bool IsDead => state == 1;
        // rifle in the hands (set by ArmyRunSoldier.BuildTemplate; Instantiate remaps them to the copy's own bones)
        public Transform rifle, rightHand, leftHand;
        public Vector3 gripLocal;
        public float palm;
        public Transform spine;              // recoil kicks the chest back a little on every shot
        // STILL MODEL: the soldier holds one aiming pose (no walking sway); firing shows as a recoil kick +
        // muzzle flash several times a second. AIM_FRAC = the aiming frame of Mixamo's "Firing Rifle".
        private const float AIM_FRAC = 0.4f;
        private float recoil, recoilTimer;
        // rifle mesh: grip (0, −0.03, −0.05) → handguard (0, 0, 0.25); this rotation maps that line onto +Z
        private static readonly Quaternion s_handLineFix = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(0f, 0.03f, 0.30f)));

        /// <summary>World position of the rifle muzzle right now (bullets leave from here).</summary>
        public Vector3 Muzzle => rifle != null ? rifle.TransformPoint(new Vector3(0f, 0.08f, 0.48f)) : transform.position + Vector3.up;

        /// <summary>After the animation moved the bones: grip in the right palm, barrel through the left hand.</summary>
        private void LateUpdate()
        {
            // recoil: a short kick of the chest (hands and rifle follow) 6–9 times a second while alive
            if (built && state == 0)
            {
                recoilTimer -= Time.deltaTime;
                if (recoilTimer <= 0f) { recoil = 1f; recoilTimer = Random.Range(0.11f, 0.17f); }
                recoil = Mathf.Max(0f, recoil - Time.deltaTime * 11f);
                if (spine != null && recoil > 0f) spine.localRotation *= Quaternion.Euler(-recoil * 4f, 0f, 0f);
            }
            else recoil = 0f;
            if (rifle == null || rightHand == null) return;
            Vector3 r = rightHand.position;
            Vector3 dir = leftHand != null ? leftHand.position - r : transform.forward;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            dir.Normalize();
            bool alive = !IsDead;
            if (alive) dir = transform.forward;   // perfectly straight and level, along the road (exactly where the bullets fly)
            Vector3 up = Vector3.Cross(dir, transform.right);              // keeps the rifle's top up, also when lying on the ground
            if (Vector3.Dot(up, transform.up) < 0f) up = -up;
            if (up.sqrMagnitude < 1e-4f) up = transform.up;
            // the hands hold the grip (low) and the handguard (on the bore line): turn that line, not the bore, onto dir
            Quaternion rot = alive ? Quaternion.LookRotation(dir, up) : Quaternion.LookRotation(dir, up) * s_handLineFix;
            float k = transform.lossyScale.x;                               // squad copies are scaled (formation pop / UNIT_SCALE)
            Vector3 gripWorld = r + dir * (palm * k);                       // palm is a little past the wrist bone
            rifle.SetPositionAndRotation(gripWorld - rot * (gripLocal * rifle.lossyScale.x) - dir * (recoil * 0.05f * k), rot);   // gun kicks back on each shot
        }

        // STANDING AND SHOOTING (the road moves, the squad holds its ground):
        //   layer 0 (full body)  = standing pose (first frame of "Taunt", frozen) | Dying | Taunt
        //   layer 1 (upper body) = "Firing Rifle": spine, arms, head only — the legs stay planted, no walking
        private PlayableGraph graph;
        private AnimationLayerMixerPlayable layers;
        private AnimationMixerPlayable body;
        private AnimationClipPlayable pStand, pFire, pDeath, pTaunt;
        private int state;            // 0 fire · 1 dead · 2 taunt
        private bool built;
        private static AvatarMask s_upperBody;
        private static bool s_loggedBuild;
        /// <summary>Diagnostics: is the frozen aim pose really applied (fire clip speed 0)?</summary>
        public string DebugState => built ? $"state {state}, fire speed {pFire.GetSpeed():F1}, upper weight {layers.GetInputWeight(1):F1}" : "not built";

        /// <summary>Generic-rig mask: every bone at or below mixamorig:Spine (arms, head, rifle hands); not hips / legs.</summary>
        private static AvatarMask UpperBodyMask(Transform root)
        {
            if (s_upperBody != null) return s_upperBody;
            var all = root.GetComponentsInChildren<Transform>(true);
            var m = new AvatarMask { name = "SoldierUpperBody" };
            m.transformCount = all.Length;
            for (int i = 0; i < all.Length; i++)
            {
                string path = "";
                for (var t = all[i]; t != null && t != root; t = t.parent) path = path.Length == 0 ? t.name : t.name + "/" + path;
                m.SetTransformPath(i, path);
                m.SetTransformActive(i, path.Contains("Spine"));
            }
            return s_upperBody = m;
        }

        private void Build()
        {
            if (built || animator == null || fire == null) return;
            graph = PlayableGraph.Create("Soldier");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            body = AnimationMixerPlayable.Create(graph, 3);
            pStand = AnimationClipPlayable.Create(graph, taunt != null ? taunt : fire);
            pDeath = AnimationClipPlayable.Create(graph, death != null ? death : fire);
            pTaunt = AnimationClipPlayable.Create(graph, taunt != null ? taunt : fire);
            pFire = AnimationClipPlayable.Create(graph, fire);
            foreach (var p in new[] { pStand, pDeath, pTaunt, pFire }) p.SetApplyFootIK(false);
            pStand.SetTime(0); pStand.SetSpeed(0);                          // frozen: feet together, standing tall
            graph.Connect(pStand, 0, body, 0);
            graph.Connect(pDeath, 0, body, 1);
            graph.Connect(pTaunt, 0, body, 2);
            layers = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(body, 0, layers, 0);
            graph.Connect(pFire, 0, layers, 1);
            layers.SetLayerMaskFromAvatarMask(1, UpperBodyMask(animator.transform));
            layers.SetInputWeight(0, 1f);
            AnimationPlayableOutput.Create(graph, "Anim", animator).SetSourcePlayable(layers);
            built = true;
            if (!s_loggedBuild)
            {
                s_loggedBuild = true;
                int active = 0; var mk = UpperBodyMask(animator.transform);
                for (int i = 0; i < mk.transformCount; i++) if (mk.GetTransformActive(i)) active++;
                Debug.Log($"[ArmyRun] soldier rig OK: still aim pose (fire clip '{fire.name}' {fire.length:F2}s frozen at {AIM_FRAC:P0}), stand pose from '{(taunt != null ? taunt.name : "none")}', upper-body mask {active}/{mk.transformCount} bones, rifle {(rifle != null ? "in hands" : "MISSING")}");
            }
            SetState(0);
        }

        private void SetState(int s)
        {
            state = s;
            body.SetInputWeight(0, s == 0 ? 1f : 0f);
            body.SetInputWeight(1, s == 1 ? 1f : 0f);
            body.SetInputWeight(2, s == 2 ? 1f : 0f);
            layers.SetInputWeight(1, s == 0 ? 1f : 0f);                    // upper-body shooting only while alive
        }

        /// <summary>Back to standing + shooting at a random phase (pooled soldiers).</summary>
        public void Revive(float phase01)
        {
            Build();
            if (!built) return;
            pFire.SetTime(AIM_FRAC * fire.length);                           // frozen aim: standing still, rifle up
            pFire.SetSpeed(0);
            recoilTimer = phase01 * 0.15f;                                   // copies don't all kick in sync
            SetState(0);
            if (isActiveAndEnabled && !graph.IsPlaying()) graph.Play();
        }

        public void Die()
        {
            Build();
            if (!built || death == null) return;
            pDeath.SetTime(0);
            pDeath.SetSpeed(1.6f);
            SetState(1);
        }

        public void Taunt()
        {
            Build();
            if (!built || taunt == null || state == 1) return;
            pTaunt.SetTime(0);
            pTaunt.SetSpeed(1f);
            SetState(2);
        }

        private void OnEnable() { Build(); if (built) graph.Play(); }
        private void OnDisable() { if (built && graph.IsValid()) graph.Stop(); }
        private void OnDestroy() { if (built && graph.IsValid()) graph.Destroy(); }

        private void Update()
        {
            if (!built) return;
            if (state == 1 && pDeath.GetTime() >= death.length - 0.02f) pDeath.SetSpeed(0);          // stay down
            else if (state == 2 && taunt != null && pTaunt.GetTime() >= taunt.length) { pTaunt.SetTime(0); }   // victory loop
        }
    }
}
