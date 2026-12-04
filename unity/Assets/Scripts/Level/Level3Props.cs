using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════
    //  LEVEL 3 props made from the user's Sketchfab downloads (converted by scripts/mixamo/glb_to_lite_obj.js):
    //    Resources/Level3/Sandbags   — "Sandbags" by Evan (sketchfab.com/Evanz), CC-BY-4.0: one bag, stacked in code
    //    Resources/Level3/Helicopter — "Merlin MK2 Helicopter" by sudreyskr (sketchfab.com/sudreyskr), CC-BY-4.0
    //  (credits also listed in Assets/Resources/Level3/CREDITS.txt)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Import-unit fix: the OBJ importer can scale files (e.g. cm → m), which made the bridge ~100x too small and
    /// invisible under the road. Every prop measures its imported size against the size the converter wrote.
    /// </summary>
    public static class L3Units
    {
        private static readonly Dictionary<string, float> s_fix = new Dictionary<string, float>();

        /// <summary>Factor that turns the imported model at <paramref name="path"/> back into converter units
        /// (<paramref name="expectedLongest"/> = its longest side as written).</summary>
        public static float Fix(string path, float expectedLongest)
        {
            if (s_fix.TryGetValue(path, out float f)) return f;
            f = 1f;
            var src = Resources.Load<GameObject>(path);
            if (src != null)
            {
                var g = Object.Instantiate(src);
                g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = g.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                    float m = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    if (m > 1e-6f) f = expectedLongest / m;
                }
                Object.DestroyImmediate(g);
            }
            s_fix[path] = f;
            if (Mathf.Abs(f - 1f) > 0.05f) Debug.Log("[Level3] " + path + " imported at another scale, fixed x" + f.ToString("0.###"));
            return f;
        }
    }

    /// <summary>Shared bits for the Level 3 model props.</summary>
    public static class L3Art
    {
        private static Material s_sand, s_dust;
        private static Mesh s_bag;
        private static bool s_bagLoaded;

        /// <summary>One sandbag (long side on X, bottom on y = 0, centred), about 1.54 x 0.51 x 0.96 units.</summary>
        public static Mesh Bag
        {
            get
            {
                if (s_bagLoaded) return s_bag;
                s_bagLoaded = true;
                var go = Resources.Load<GameObject>("Level3/Sandbags/Sandbag");
                if (go != null)
                {
                    var mf = go.GetComponentInChildren<MeshFilter>(true);
                    if (mf != null) s_bag = mf.sharedMesh;
                }
                return s_bag;
            }
        }

        public static Material Sand
        {
            get
            {
                if (s_sand != null) return s_sand;
                s_sand = Level2Arena.Lit("M_L3_Sandbags", Color.white, 0.12f, 0f);
                var albedo = Resources.Load<Texture2D>("Level3/Sandbags/Sandbags_Sandbags");
                var normal = Resources.Load<Texture2D>("Level3/Sandbags/Sandbags_Sandbags_N");
                if (albedo != null) s_sand.mainTexture = albedo;
                else s_sand.color = new Color(0.55f, 0.47f, 0.36f);
                if (normal != null && s_sand.HasProperty("_BumpMap"))
                {
                    s_sand.SetTexture("_BumpMap", normal);
                    s_sand.SetFloat("_BumpScale", 1f);
                    s_sand.EnableKeyword("_NORMALMAP");
                }
                return s_sand;
            }
        }

        /// <summary>A one-shot puff of dust (sand-coloured by default) at <paramref name="at"/>.</summary>
        public static void Dust(Vector3 at, Vector3 boxSize, int count, Color a, Color b, float speed = 3f)
        {
            var go = new GameObject("L3_Dust");
            go.transform.SetParent(Level2Arena.Root, true);
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.75f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = 0.3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = boxSize;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.7f));
            if (s_dust == null) s_dust = new Material(Shader.Find("Sprites/Default")) { name = "M_L3_Dust", color = Color.white };
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = s_dust;
            ps.Play();
            Object.Destroy(go, 2f);
        }

        public static readonly Color SandA = new Color(0.82f, 0.72f, 0.55f, 0.85f), SandB = new Color(0.6f, 0.52f, 0.42f, 0.6f);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  SANDBAG WALL: a barricade of stacked bags across part of the deck (zombies hide behind it).
    //  Bullets stop on it (HP number); every hit knocks bags off the top until it falls apart. Run into it while
    //  it stands = the front of the squad piles into it and soldiers are lost.
    // ═════════════════════════════════════════════════════════════════════
    public class L3Sandbags : MonoBehaviour
    {
        private static readonly List<L3Sandbags> s_all = new List<L3Sandbags>();
        public static void ClearRegistry() => s_all.Clear();

        private const float BAG_SCALE_BASE = 0.5f;      // one bag ≈ 0.77 m long, 0.25 m tall, 0.48 m deep
        // the bag mesh is 1.536 units long as converted; if the importer rescaled it, undo that
        private static float BAG_SCALE => BAG_SCALE_BASE * (L3Art.Bag != null && L3Art.Bag.bounds.size.x > 1e-6f ? 1.536f / L3Art.Bag.bounds.size.x : 1f);
        private const int ROWS = 3;
        private const float DEPTH = 0.5f;               // wall thickness (z) for bullets / contact
        private const int CRASH_LOST = 5;               // soldiers lost if the squad runs into a standing wall

        private float x0, x1;
        private int hp, maxHp, shownHp = -1;
        private bool broken;
        private float flash, punch;
        private bool flashOn;
        private readonly List<Transform> bags = new List<Transform>();   // top row last → popped first
        private int bagTotal;
        private readonly List<Renderer> rends = new List<Renderer>();
        private MaterialPropertyBlock mpb;
        private Transform hud;
        private TextMeshPro hpText;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");

        public static L3Sandbags Build(Transform course, float localZ, float x0, float x1, int hp, int seed)
        {
            var go = new GameObject("L3_Sandbags");
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var w = go.AddComponent<L3Sandbags>();
            w.x0 = x0; w.x1 = x1;
            w.maxHp = w.hp = Mathf.Max(1, hp);
            w.BuildLook(seed);
            return w;
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        private void BuildLook(int seed)
        {
            mpb = new MaterialPropertyBlock();
            var rnd = new System.Random(seed);
            Mesh bag = L3Art.Bag;
            Vector3 bagSize = bag != null ? bag.bounds.size * BAG_SCALE : new Vector3(0.77f, 0.25f, 0.48f);
            bagSize = Vector3.Max(bagSize, new Vector3(0.3f, 0.1f, 0.2f));   // never thousands of tiny bags
            float len = bagSize.x * 0.92f, h = bagSize.y * 0.78f;   // bags squash into each other a little
            float width = x1 - x0;
            for (int row = 0; row < ROWS; row++)
            {
                // brick pattern: odd rows shifted half a bag; upper rows a bit narrower
                float inset = row * 0.12f;
                float a = x0 + inset + (row % 2 == 1 ? len * 0.5f : 0f), b = x1 - inset;
                int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / len));
                float step = (b - a) / n;
                for (int i = 0; i < n; i++)
                {
                    float jx = ((float)rnd.NextDouble() - 0.5f) * 0.06f, jz = ((float)rnd.NextDouble() - 0.5f) * 0.08f;
                    Vector3 p = new Vector3(a + step * (i + 0.5f) + jx, row * h, jz);
                    Quaternion r = Quaternion.Euler(((float)rnd.NextDouble() - 0.5f) * 6f, ((float)rnd.NextDouble() - 0.5f) * 14f + (rnd.NextDouble() < 0.5 ? 180f : 0f),
                                                    ((float)rnd.NextDouble() - 0.5f) * 6f);
                    float s = BAG_SCALE * (0.95f + (float)rnd.NextDouble() * 0.1f) * (step / len);
                    bags.Add(MakeBag(transform, p, r, new Vector3(Mathf.Min(s, BAG_SCALE * 1.2f), BAG_SCALE, BAG_SCALE)));
                }
            }
            // a couple of loose bags slumped in front
            for (int i = 0; i < 2; i++)
            {
                float x = Mathf.Lerp(x0 + 0.3f, x1 - 0.3f, (float)rnd.NextDouble());
                bags.Insert(0, MakeBag(transform, new Vector3(x, 0f, -0.45f - (float)rnd.NextDouble() * 0.2f),
                                       Quaternion.Euler(0f, (float)rnd.NextDouble() * 60f - 30f, 8f), Vector3.one * BAG_SCALE * 0.9f));
            }
            bagTotal = bags.Count;
            float top = ROWS * h;
            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3((x0 + x1) * 0.5f, top + 0.55f, 0f);
            hpText = Level2Arena.Label(hud, Vector3.zero, new Vector2(1.6f, 0.6f), maxHp.ToString(), new Color(1f, 0.92f, 0.6f), new Color32(70, 40, 10, 255));
        }

        private Transform MakeBag(Transform parent, Vector3 localPos, Quaternion rot, Vector3 scale)
        {
            GameObject go;
            if (L3Art.Bag != null)
            {
                go = new GameObject("Bag");
                go.AddComponent<MeshFilter>().sharedMesh = L3Art.Bag;
                go.AddComponent<MeshRenderer>().sharedMaterial = L3Art.Sand;
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);   // asset missing: still a readable wall
                Destroy(go.GetComponent<Collider>());
                go.GetComponent<MeshRenderer>().sharedMaterial = L3Art.Sand;
                rot *= Quaternion.Euler(0f, 0f, 90f);
                scale = new Vector3(0.25f, 0.38f, 0.45f);
                localPos.y += 0.12f;
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = (MobControl.Core.MobilePerformance.Active ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On);   // phones: no shadow pass for many bags / deck
            rends.Add(r);
            return go.transform;
        }

        /// <summary>Bullets stop on a standing wall (checked before the horde, so zombies behind it are safe).</summary>
        public static bool TryBulletHit(Vector3 p, float step)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.broken) continue;
                if (p.x < w.x0 || p.x > w.x1) continue;
                float z = w.transform.position.z;
                if (z + DEPTH * 0.5f < p.z || z - DEPTH * 0.5f > p.z + step) continue;
                w.Hit(new Vector3(p.x, p.y, z - 0.3f));
                return true;
            }
            return false;
        }

        /// <summary>Drum blasts nearby rip the wall apart.</summary>
        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.broken) continue;
                float z = w.transform.position.z;
                float dx = at.x < w.x0 ? w.x0 - at.x : at.x > w.x1 ? at.x - w.x1 : 0f;
                if (Mathf.Abs(at.z - z) <= r && dx <= r) w.Break(at);
            }
        }

        private void Hit(Vector3 at)
        {
            hp--;
            flash = 1f;
            punch = Mathf.Min(1f, punch + 0.35f);
            // bags pop off the top as the HP drains (keep the bottom row until it breaks)
            int keep = Mathf.CeilToInt(bagTotal * (0.35f + 0.65f * hp / (float)maxHp));
            while (bags.Count > keep) PopTop(at);
            if (hp <= 0) Break(at);
        }

        private void PopTop(Vector3 from)
        {
            int i = bags.Count - 1;
            Transform t = bags[i];
            bags.RemoveAt(i);
            if (t == null) return;
            rends.Remove(t.GetComponent<Renderer>());
            L3FlyingBag.Launch(t, (t.position - from).normalized * 1.5f + new Vector3(Random.Range(-1f, 1f), Random.Range(2.5f, 4f), Random.Range(1.5f, 3f)));
            if (Random.value < 0.5f) L3Art.Dust(t.position, new Vector3(0.4f, 0.1f, 0.3f), 6, L3Art.SandA, L3Art.SandB, 1.5f);
        }

        private void Break(Vector3 from)
        {
            if (broken) return;
            broken = true;
            if (hud != null) hud.gameObject.SetActive(false);
            Vector3 c = new Vector3((x0 + x1) * 0.5f, 0.3f, transform.position.z);
            foreach (var t in bags)
                if (t != null)
                    L3FlyingBag.Launch(t, new Vector3((t.position.x - from.x) * 1.2f + Random.Range(-1.2f, 1.2f), Random.Range(3f, 6f), Random.Range(2f, 5f)));
            bags.Clear();
            rends.Clear();
            L3Art.Dust(c, new Vector3(x1 - x0, 0.3f, 0.6f), 30, L3Art.SandA, L3Art.SandB, 3.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(c);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.15f);
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            float z = transform.position.z, lz = leader.transform.position.z;
            if (z < lz - 8f) { Destroy(gameObject); return; }
            if (broken) return;

            if (hpText != null && hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.2f * punch);
            Level2Arena.FaceCamera(hud);
            if (flash <= 0f && !flashOn) goto crash;   // phones: no property-block writes unless a hit flash is fading
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 7f);
            flashOn = flash > 0f;
            mpb.Clear();
            mpb.SetColor(ID_COLOR, Color.Lerp(Color.white, new Color(1.7f, 1.5f, 1.3f, 1f), flash));
            for (int i = 0; i < rends.Count; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);

        crash:
            // the squad runs into a standing wall
            if (!Level2Arena.Running || z - DEPTH > lz + 0.5f || z < lz - 0.5f) return;
            float frac = Level3Bridge.SquadOverlap(x0, x1);
            if (frac <= 0.05f) return;
            int lost = Mathf.Max(2, Mathf.CeilToInt(CRASH_LOST * frac + Level2Arena.Squad * frac * 0.2f));
            Vector3 lp = leader.transform.position;
            Level3Bridge.HurtTeam(lost, new Vector3(Mathf.Clamp(lp.x, x0, x1), 0f, z - 0.3f), 0.25f);
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("CRASHED! -" + lost);
            Break(new Vector3(lp.x, 0.3f, lp.z));
        }
    }

    /// <summary>A sandbag knocked off a wall: flies, tumbles, thumps on the deck and rides away with the road.</summary>
    public class L3FlyingBag : MonoBehaviour
    {
        private Vector3 vel, spin;
        private float t;
        private bool landed;

        public static void Launch(Transform bag, Vector3 velocity)
        {
            bag.SetParent(Level2Arena.Root, true);
            var f = bag.gameObject.AddComponent<L3FlyingBag>();
            f.vel = velocity;
            f.spin = Random.insideUnitSphere * 480f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            Vector3 p = transform.position;
            if (!landed)
            {
                vel.y -= 16f * dt;
                p += vel * dt;
                transform.rotation = Quaternion.Euler(spin * dt) * transform.rotation;
                if (p.y <= 0f && vel.y < 0f)
                {
                    p.y = 0f;
                    if (vel.y < -3f) { vel = new Vector3(vel.x * 0.35f, -vel.y * 0.25f, vel.z * 0.35f); spin *= 0.3f; }
                    else landed = true;
                }
            }
            if (Level2Arena.Running) p += Vector3.back * Level2Arena.RoadSpeed * dt;
            transform.position = p;
            if (t > 3.5f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  RESCUE HELICOPTER (finale): flies in over the broken end and hovers while the team fights the boss; when
    //  the boss is down it comes in low over the team, drops a rope, then lifts off. Spinning rotors.
    // ═════════════════════════════════════════════════════════════════════
    public class L3Helicopter : MonoBehaviour
    {
        public enum Phase { FlyIn, Hover, Rescue, Leave }
        public Phase State { get; private set; }
        public bool Arrived => State != Phase.FlyIn;
        /// <summary>True once the rope is down at the team (rescue done → victory can show).</summary>
        public bool RescueDone { get; private set; }

        private const float LENGTH_M = 9f;    // nose-to-tail in game (the real one is 22.8 m: too big next to a 6.6 m road)
        private const float MAIN_DEG_S = 900f, TAIL_DEG_S = 1700f;   // rotor spin (deg/s): fast blur, no strobing

        private Transform body, rotor, tail, rope;
        private Vector3 noseLocal = Vector3.forward, sideLocal = Vector3.right;
        private Vector3 hoverAt, fromPos, rescueAt;
        private float t, phaseT, flyInDur = 3.2f;
        /// <summary>How long the fly-in swoop takes (Level 4's drop comes in faster).</summary>
        public float FlyInSeconds { get => flyInDur; set => flyInDur = Mathf.Max(0.5f, value); }
        /// <summary>Extra offset / roll added on top of the flight path (Level 9: a jungle vine drags the chopper). Zero elsewhere.</summary>
        public Vector3 Nudge;
        public float NudgeRoll;
        /// <summary>Direction the nose points while hovering (default: side-on to the camera). The rescue-ad
        /// chopper sets forward so it faces the enemies in front of the squad.</summary>
        public Vector3 HoverFace = Vector3.left;
        /// <summary>Hover point; the rescue-ad chopper moves it to keep station ahead of the squad.</summary>
        public Vector3 HoverAt { get => hoverAt; set => hoverAt = value; }
        private Vector3 lastPos;
        private float bank, pitch;
        private Vector3 ropeTop;   // local (body) point under the cabin door
        private AudioSource rotorAudio;   // looping rotor sound: swells as it flies in, fades as it leaves
        private float audioFade = 1f;

        private static Material[] s_mats;
        private static readonly string[] TEX = { "Body", "BodyTop", "Sides", "Windows", "BackWing", "Door", "Prop", "BackProp" };

        public static L3Helicopter Spawn(Vector3 hover, Vector3 from)
        {
            var go = new GameObject("L3_RescueHelicopter");
            go.transform.SetParent(Level2Arena.Root, true);
            go.transform.position = from;
            var h = go.AddComponent<L3Helicopter>();
            h.hoverAt = hover;
            h.fromPos = from;
            h.Build();
            h.StartRotorSound();
            return h;
        }

        private static Material Mat(string key)
        {
            if (s_mats == null)
            {
                s_mats = new Material[TEX.Length];
                for (int i = 0; i < TEX.Length; i++)
                {
                    bool glass = TEX[i] == "Windows";
                    var m = Level2Arena.Lit("M_L3_Heli_" + TEX[i], Color.white, glass ? 0.75f : 0.35f, glass ? 0.2f : 0.25f);
                    var tex = Resources.Load<Texture2D>("Level3/Helicopter/Helicopter_" + TEX[i]);
                    if (tex != null) m.mainTexture = tex; else m.color = new Color(0.42f, 0.45f, 0.48f);
                    s_mats[i] = m;
                }
            }
            for (int i = 0; i < TEX.Length; i++) if (TEX[i] == key) return s_mats[i];
            return s_mats[0];
        }

        /// <summary>Material by the importer's child name (the OBJ has one object per material, named after it).</summary>
        private static Material MatFor(string objName, string fallback)
        {
            // longest key first so "BodyTop" wins over "Body" and "BackProp" over "Prop"
            string best = null;
            foreach (var k in TEX) if (objName.Contains(k) && (best == null || k.Length > best.Length)) best = k;
            return Mat(best ?? fallback);
        }

        private GameObject Load(string path, string fallbackTex)
        {
            var src = Resources.Load<GameObject>(path);
            if (src == null) return null;
            var m = Instantiate(src);
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = MatFor(r.gameObject.name, fallbackTex);
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return m;
        }

        private static Bounds BoundsOf(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(true);
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(g.transform.position, Vector3.one);
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private void Build()
        {
            // everything is built at the origin with identity rotation, then sized, then moved
            Vector3 keep = transform.position;
            transform.position = Vector3.zero;
            body = new GameObject("Model").transform;
            body.SetParent(transform, false);

            GameObject hull = Load("Level3/Helicopter/Helicopter", "Body");
            GameObject main = Load("Level3/Helicopter/Helicopter_Rotor", "Prop");
            GameObject back = Load("Level3/Helicopter/Helicopter_TailRotor", "BackProp");
            if (hull == null)
            {
                // asset missing: a plain grey capsule still sells "a helicopter is coming"
                hull = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(hull.GetComponent<Collider>());
                hull.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                hull.transform.localScale = new Vector3(2.5f, 7f, 2.5f);
                hull.GetComponent<Renderer>().sharedMaterial = Mat("Body");
            }
            foreach (var g in new[] { hull, main, back }) if (g != null) g.transform.SetParent(body, false);

            // nose direction: cockpit windows are at the front, the tail rotor at the back
            Bounds hb = BoundsOf(hull);
            Vector3 front = hb.center, rear = hb.center;
            foreach (var r in hull.GetComponentsInChildren<Renderer>(true))
                if (r.gameObject.name.Contains("Windows")) front = r.bounds.center;
            if (back != null) rear = BoundsOf(back).center;
            Vector3 nose = front - rear; nose.y = 0f;
            if (nose.sqrMagnitude < 0.01f) nose = Vector3.forward;
            noseLocal = nose.normalized;
            sideLocal = Vector3.Cross(Vector3.up, noseLocal);

            // size: nose-to-tail LENGTH_M, then centre it on the origin
            Bounds all = BoundsOf(body.gameObject);
            float len = Mathf.Abs(Vector3.Dot(all.size, new Vector3(Mathf.Abs(noseLocal.x), 0f, Mathf.Abs(noseLocal.z))));
            if (len > 1e-3f) body.localScale = Vector3.one * (LENGTH_M / len);
            all = BoundsOf(body.gameObject);
            body.localPosition -= all.center;

            // rotors spin about their own centres: wrap each in a pivot at its bounds centre
            rotor = Pivot(main, "MainRotorPivot");
            tail = Pivot(back, "TailRotorPivot");

            // rope hangs from under the middle of the cabin
            all = BoundsOf(body.gameObject);
            ropeTop = new Vector3(all.center.x, all.min.y + all.size.y * 0.25f, all.center.z) + sideLocal * all.extents.magnitude * 0.08f;
            var rp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rp.name = "Rope";
            Destroy(rp.GetComponent<Collider>());
            rope = rp.transform;
            rope.SetParent(transform, false);
            rp.GetComponent<Renderer>().sharedMaterial = Level2Arena.Lit("M_L3_Rope", new Color(0.5f, 0.38f, 0.22f), 0.1f);
            rp.SetActive(false);

            transform.position = keep;
            lastPos = keep;
            // start pointed along the flight path
            Vector3 dir = hoverAt - fromPos; dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = YawFor(dir);
        }

        private Transform Pivot(GameObject g, string name)
        {
            if (g == null) return null;
            Bounds b = BoundsOf(g);
            var p = new GameObject(name).transform;
            p.SetParent(body, true);
            p.position = b.center;
            p.rotation = body.rotation;
            g.transform.SetParent(p, true);
            return p;
        }

        /// <summary>Rotation that points the model's nose along world <paramref name="dir"/>.</summary>
        private Quaternion YawFor(Vector3 dir)
        {
            dir.y = 0f;
            return Quaternion.AngleAxis(Vector3.SignedAngle(noseLocal, dir, Vector3.up), Vector3.up);   // yaw only, never flips over
        }

        /// <summary>World point where the rope hangs from (the cabin door).</summary>
        public Vector3 RopeTopWorld => transform.TransformPoint(ropeTop);

        public void BeginRescue(Vector3 teamPos)
        {
            if (State == Phase.Rescue || State == Phase.Leave) return;
            rescueAt = new Vector3(Mathf.Clamp(teamPos.x, -1.5f, 1.5f), 4.8f, teamPos.z + 3.4f);
            fromPos = transform.position;
            State = Phase.Rescue;
            phaseT = 0f;
        }

        public void Leave()
        {
            if (State == Phase.Leave) return;
            fromPos = transform.position;
            State = Phase.Leave;
            phaseT = 0f;
            if (rope != null) rope.gameObject.SetActive(false);
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        private void StartRotorSound()
        {
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            var clip = sm != null ? sm.HeliLoopClip : null;
            if (clip == null) return;
            rotorAudio = gameObject.AddComponent<AudioSource>();
            rotorAudio.clip = clip;
            rotorAudio.loop = true;
            rotorAudio.playOnAwake = false;
            rotorAudio.spatialBlend = 0f;   // 2D: phone speakers; loudness is set from the distance below
            rotorAudio.volume = 0f;
            rotorAudio.priority = 40;
            rotorAudio.Play();
        }

        /// <summary>Loud when close over the team, quiet far away; fades out as it flies off; silent while paused.</summary>
        private void UpdateRotorSound(float dt)
        {
            if (rotorAudio == null) return;
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            var ui = MobControl.UI.ZombieRunnerUIManager.Instance;
            bool paused = Time.timeScale <= 0f || (ui != null && ui.IsModalOpen);
            if (paused) { if (rotorAudio.isPlaying) rotorAudio.Pause(); return; }
            if (!rotorAudio.isPlaying) rotorAudio.UnPause();
            Camera cam = Camera.main;
            float d = cam != null ? Vector3.Distance(cam.transform.position, transform.position) : 15f;
            float near = Mathf.Clamp01(1f - (d - 8f) / 40f);          // 8 m → full, 48 m → silent
            if (State == Phase.Leave) audioFade = Mathf.MoveTowards(audioFade, 0f, dt / 4f);
            float vol = (sm != null ? sm.EffectiveSfxVolume : 0.9f) * 0.75f * near * near * audioFade;
            rotorAudio.volume = Mathf.MoveTowards(rotorAudio.volume, vol, dt * 1.5f);
            rotorAudio.pitch = State == Phase.Leave ? Mathf.MoveTowards(rotorAudio.pitch, 1.12f, dt * 0.1f) : 1f;   // throttles up to climb away
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            phaseT += dt;
            if (rotor != null) rotor.Rotate(Vector3.up, MAIN_DEG_S * dt, Space.Self);
            if (tail != null) tail.Rotate(sideLocal, TAIL_DEG_S * dt, Space.Self);
            UpdateRotorSound(dt);

            Vector3 bob = new Vector3(Mathf.Sin(t * 0.9f) * 0.25f, Mathf.Sin(t * 1.7f) * 0.18f, Mathf.Sin(t * 0.6f) * 0.2f);
            Vector3 p = transform.position;
            Vector3 face = HoverFace;   // hovering side-on to the camera (nose toward the road centre) unless told otherwise
            switch (State)
            {
                case Phase.FlyIn:
                {
                    float k = Smooth(phaseT / flyInDur);
                    Vector3 a = fromPos, c = hoverAt + Vector3.up * 2.5f;
                    p = Vector3.Lerp(Vector3.Lerp(a, c, k), Vector3.Lerp(c, hoverAt, k), k);   // swoops down into the hover
                    face = Vector3.Slerp(hoverAt - fromPos, HoverFace, k * k);
                    if (phaseT >= flyInDur) { State = Phase.Hover; phaseT = 0f; }
                    break;
                }
                case Phase.Hover:
                    p = hoverAt + bob;
                    break;
                case Phase.Rescue:
                {
                    float k = Smooth(phaseT / 1.8f);
                    p = Vector3.Lerp(fromPos, rescueAt, k) + bob * 0.5f;
                    if (phaseT > 1.6f && rope != null)
                    {
                        // the rope drops to the deck
                        float drop = Mathf.Clamp01((phaseT - 1.6f) / 0.5f);
                        Vector3 top = transform.TransformPoint(ropeTop);
                        float full = Mathf.Max(0.5f, top.y);
                        float l = full * drop;
                        rope.gameObject.SetActive(true);
                        rope.position = top + Vector3.down * l * 0.5f;
                        rope.rotation = Quaternion.identity;
                        rope.localScale = new Vector3(0.06f, l * 0.5f, 0.06f) / Mathf.Max(0.01f, transform.lossyScale.x);
                        if (drop >= 1f && !RescueDone)
                        {
                            RescueDone = true;
                            L3Art.Dust(new Vector3(top.x, 0.1f, top.z), new Vector3(3f, 0.1f, 3f), 26, new Color(0.75f, 0.72f, 0.68f, 0.7f), new Color(0.55f, 0.55f, 0.55f, 0.5f), 4.5f);
                        }
                    }
                    break;
                }
                case Phase.Leave:
                {
                    float k = phaseT;
                    p = fromPos + new Vector3(0f, k * k * 2.2f + k * 1.5f, k * k * 3.5f);
                    face = Vector3.forward;
                    if (phaseT > 6f) { Destroy(gameObject); return; }
                    break;
                }
            }
            transform.position = p + Nudge;

            // bank into the motion, nose dips when it speeds up
            Vector3 v = (p - lastPos) / Mathf.Max(1e-4f, dt);
            lastPos = p;
            face.y = 0f;
            if (face.sqrMagnitude < 0.01f) face = HoverFace.sqrMagnitude > 0.01f ? HoverFace : Vector3.left;
            Quaternion yaw = YawFor(face);
            Vector3 fwd = yaw * noseLocal, right = Vector3.Cross(Vector3.up, fwd);
            bank = Mathf.Lerp(bank, Mathf.Clamp(-Vector3.Dot(v, right) * 2.5f, -18f, 18f), dt * 3f);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(Vector3.Dot(v, fwd) * 2.5f, -14f, 14f), dt * 3f);
            transform.rotation = Quaternion.AngleAxis(bank + NudgeRoll, fwd) * Quaternion.AngleAxis(pitch, right) * yaw;
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════
    //  SUSPENSION BRIDGE (user's Sketchfab "Car.animation" by jitin8573, CC-BY-4.0 — only its towers, main cables
    //  and hangers; Resources/Level3/Bridge). Laid along the Level 3 course so the run happens ON a real suspension
    //  bridge: the main cables sweep down from a tower behind the start to the deck mid-way and rise again to the
    //  second tower that stands just past the broken gap (the finale fight happens at its feet).
    // ═════════════════════════════════════════════════════════════════════
    public static class L3SuspensionBridge
    {
        private const float SCALE = 2.95f;              // model deck is ~3.8 units wide → hangers land just outside the parapets
        private const float DECK_Y = 6.45f;             // model deck height
        private const float TOWER_HALF_SPAN = 41.4f;    // model towers stand at x = ±41.4
        private const float TOWER_PAST_GAP = 16f;       // the second tower: this far past the broken edge
        private const float FIRST_TOWER_Z = 9f;         // the first tower: right at the start, the team runs between its legs

        private static readonly Color C_TOWER = new Color(0.86f, 0.36f, 0.24f);   // same red-orange as Levels 1-2 bridge towers
        private static readonly Color C_CABLE = new Color(0.78f, 0.3f, 0.2f);
        private static readonly Color C_HANGER = new Color(0.93f, 0.93f, 0.95f);
        private static Material s_tower, s_cable, s_hanger;

        public static Transform Build(Transform course, float edgeLocalZ)
        {
            if (s_tower == null)
            {
                s_tower = Level2Arena.Lit("M_L3_BridgeTower", C_TOWER, 0.35f, 0.2f);
                s_cable = Level2Arena.Lit("M_L3_BridgeCable", C_CABLE, 0.45f, 0.35f);
                s_hanger = Level2Arena.Lit("M_L3_BridgeHanger", C_HANGER, 0.6f, 0.3f);
            }
            var root = new GameObject("L3_SuspensionBridge").transform;
            root.SetParent(course, false);
            // the model runs along its X: turn it onto the road (Z); it is symmetric, so either way round is fine
            root.localRotation = Quaternion.Euler(0f, 90f, 0f);
            // towers: one right at the start (seen straight away), one just past the broken gap; the span between them
            // is squeezed/stretched along the road to fit the course (width and height keep SCALE)
            float towerZ = edgeLocalZ + TOWER_PAST_GAP;
            float along = (towerZ - FIRST_TOWER_Z) / (2f * TOWER_HALF_SPAN);
            float u = L3Units.Fix("Level3/Bridge/Bridge_Towers", 84.6f);   // towers file spans 84.6 units (x -42.4..42.2)
            root.localScale = new Vector3(along, SCALE, SCALE) * u;   // model X = along the road (turned by the Y rotation)
            root.localPosition = new Vector3(0f, -DECK_Y * SCALE, (towerZ + FIRST_TOWER_Z) * 0.5f);

            int parts = 0;
            parts += Part(root, "Level3/Bridge/Bridge_Towers", s_tower);
            parts += Part(root, "Level3/Bridge/Bridge_Cables", s_cable);
            parts += Part(root, "Level3/Bridge/Bridge_Hangers", s_hanger);
            if (parts == 0) { Debug.LogWarning("[Level3] bridge model not found in Resources/Level3/Bridge, using the old frames"); Object.Destroy(root.gameObject); return null; }
            Debug.Log("[Level3] suspension bridge built, scale " + root.localScale);
            return root;
        }

        private static int Part(Transform root, string path, Material m)
        {
            var src = Resources.Load<GameObject>(path);
            if (src == null) return 0;
            var go = Object.Instantiate(src, root, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 60 m towers would shade the whole road
                r.receiveShadows = false;
            }
            return 1;
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════
    //  BROKEN DECK (finale): a Meshy-generated chunk of snapped concrete deck with rebar (Resources/Level3/BrokenDeck,
    //  made with the user's Meshy account) set into the broken gap, its torn slabs sticking up out of the drop.
    // ═════════════════════════════════════════════════════════════════════
    public static class L3BrokenDeck
    {
        public static bool Build(Transform end, float gap)
        {
            var src = Resources.Load<GameObject>("Level3/BrokenDeck/BrokenDeck");
            if (src == null) return false;
            var m = Level2Arena.Lit("M_L3_BrokenDeck", Color.white, 0.12f, 0f);
            var albedo = Resources.Load<Texture2D>("Level3/BrokenDeck/BrokenDeck_Mat0");
            var normal = Resources.Load<Texture2D>("Level3/BrokenDeck/BrokenDeck_Mat0_N");
            if (albedo != null) m.mainTexture = albedo; else m.color = new Color(0.62f, 0.61f, 0.58f);
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            var go = Object.Instantiate(src, end, false);
            go.name = "L3_BrokenDeck";
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
                r.shadowCastingMode = (MobControl.Core.MobilePerformance.Active ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On);   // phones: no shadow pass for many bags / deck
            }
            // model ≈ 2 x 1.2 x 1.6 units, snapped across its long X axis: X onto the road so the break runs across it
            go.transform.localRotation = Quaternion.Euler(9f, 90f, -4f);    // sagging into the drop
            go.transform.localScale = new Vector3(4.6f, 3.2f, 6.2f) * L3Units.Fix("Level3/BrokenDeck/BrokenDeck", 2.0f);   // ≈ 9.2 m along, 9.9 m across, 3.8 m deep
            go.transform.localPosition = new Vector3(0f, -1.75f, gap * 0.5f);   // only the torn slab tops stick out of the drop
            return true;
        }
    }
}
