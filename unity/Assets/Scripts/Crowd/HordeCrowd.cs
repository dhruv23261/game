using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 1 "red carpet" horde: hundreds of the project's own HQ chibi red zombies, like the Mob Control ad.
    ///
    /// The chibi zombie is ~29 separate mesh parts animated on the CPU, so a few dozen GameObjects already choke a
    /// phone. Here it is baked ONCE at runtime into 8 walk-cycle poses (same meshes, same materials, same
    /// procedural walk as <see cref="ChibiZombieAnimator"/>), one combined mesh per pose with a sub-mesh per material,
    /// and every zombie is drawn with GPU instancing: ~48 instanced draw calls for the whole horde, no GameObjects,
    /// no physics. Bullets test against the horde directly (<see cref="TryBulletHit"/>).
    ///
    /// Rules (ad style): each zombie dies to one bullet (stronger bullets pierce through several); a zombie that
    /// reaches the squad's line kills one soldier (the leader is only hurt when no soldiers are left).
    /// </summary>
    public class HordeCrowd : MonoBehaviour
    {
        public static HordeCrowd Instance { get; private set; }
        public static bool Ready => Instance != null && Instance.baked;

        private const int CAPACITY = 1400;
        private const int POSES = 8;
        private const int FAR_POSES = 4;                     // distant zombies: half the poses, a third of the triangles
        private const float ANIM_SPEED = 5.2f;               // same stride rate as ChibiZombieAnimator
        private const float HIT_RADIUS_X = 0.36f;
        /// <summary>Per-level size of every horde zombie (Level 8: bigger, user). Hit width grows with it. 1 = normal.</summary>
        public static float DrawScale = 1f;
        /// <summary>Rescue-ad helicopter: every zombie stands still until this time (Time.time). Self-expiring, so a
        /// cancelled strike can never leave the horde frozen.</summary>
        public static float FrozenUntil;
        public static bool Frozen => Time.time < FrozenUntil;
        private const float BUCKET_W = 0.5f;
        private const float BUCKET_MIN_X = -5f;
        private const int BUCKETS = 20;
        private const float DIE_TIME = 0.18f;

        // ── entities (struct of arrays) ──
        private readonly Vector3[] pos = new Vector3[CAPACITY];
        private readonly float[] walkSpeed = new float[CAPACITY];
        private readonly float[] phase = new float[CAPACITY];
        private readonly int[] hp = new int[CAPACITY];
        private readonly float[] dieT = new float[CAPACITY];      // <0 alive, >=0 dying
        private readonly float[] age = new float[CAPACITY];       // seconds since spawn (grow-in)
        private readonly bool[] used = new bool[CAPACITY];
        private readonly bool[] harmless = new bool[CAPACITY];   // army-lane marchers: scenery, never hit the squad
        private readonly bool[] brute = new bool[CAPACITY];
        private readonly float[] riseT = new float[CAPACITY];     // crawling out of the ground: <0 still buried (delay), 0..RISE_TIME climbing
        private readonly bool[] rising = new bool[CAPACITY];
        private const float RISE_TIME = 0.9f, RISE_DEPTH = 1.25f, RISE_LEAN = 55f;
        // Level 7 junction: a zombie that follows a road coming in at an angle — diagonal until the bend, then straight
        // (x = roadX0 + roadSlope * max(0, z - roadBend); the bend scrolls with the road like everything else)
        private readonly bool[] onRoad = new bool[CAPACITY];
        private readonly float[] roadX0 = new float[CAPACITY];
        private readonly float[] roadSlope = new float[CAPACITY];
        private readonly float[] roadBend = new float[CAPACITY];
        // Level 9 (user): the red army fills TWO lanes (its own + the one behind the "3" block). Beside the block the
        // whole band SQUEEZES right to get past it, then FANS back out over both lanes in front of it. Each zombie
        // keeps its place across the band (divX = its home X), so the rows keep their shape.
        private readonly float[] divX = new float[CAPACITY];
        private readonly float[] lastVx = new float[CAPACITY];
        /// <summary>Squeeze on: while a hostile is between <see cref="SqueezeNearZ"/> and <see cref="SqueezeFarZ"/> m
        /// ahead of the squad, its home X in [BandMin..BandMax] is mapped into [SqueezeMinX..BandMax]; outside that
        /// stretch it walks at its home X. Turned off by <see cref="Clear"/>.</summary>
        public bool Squeeze;
        public float SqueezeFarZ = 12f, SqueezeNearZ = 6f, SqueezeMinX, BandMin, BandMax, SqueezeRate = 0.95f;
        /// <summary>Dirt colour of the puff when a zombie breaks out of the ground.</summary>
        public static Color RiseDirt = new Color(0.32f, 0.26f, 0.22f, 0.8f);      // big armored zombie: more HP, drawn bigger, a breach costs 3
        public const float BRUTE_SCALE = 1.5f;
        public const int BRUTE_BREACH = 3;
        private readonly Stack<int> free = new Stack<int>(CAPACITY);
        private int count;                                          // used slots
        private int highWater;                                      // 1 + highest slot index in use: loops stop here, not at CAPACITY
        private int aliveCount;                                     // hostile, used and not dying

        // x-buckets of alive zombies, rebuilt each frame for bullet tests
        private readonly List<int>[] buckets = new List<int>[BUCKETS];

        // ── baked art ──
        private bool baked, bakeTried;
        private Mesh[] poseMeshes;
        private Material[] mats;
        private Vector3 modelScale = Vector3.one;

        // ── draw buffers ──
        private readonly Matrix4x4[][] poseBuffers = new Matrix4x4[POSES][];
        private readonly int[] poseCounts = new int[POSES];
        // big GREEN zombies (brutes) are drawn in their own batch with green-skinned material copies
        private readonly Matrix4x4[][] bruteBuffers = new Matrix4x4[POSES][];
        private readonly int[] bruteCounts = new int[POSES];
        private Material[] bruteMats;
        /// <summary>Beyond this many metres ahead a zombie is drawn with the light mesh. Lowered on weak phones.</summary>
        public static float LodDistance = 14f;
        private Mesh[] farMeshes;
        private readonly Matrix4x4[][] farBuffers = new Matrix4x4[FAR_POSES][];
        private readonly int[] farCounts = new int[FAR_POSES];
        private readonly Matrix4x4[][] farBruteBuffers = new Matrix4x4[FAR_POSES][];
        private readonly int[] farBruteCounts = new int[FAR_POSES];
        private readonly Matrix4x4[] chunk = new Matrix4x4[1023];

        private float nextLeaderHit, nextDieSound;

        public int AliveCount => aliveCount;
        /// <summary>Farthest hostile zombie ahead of the squad (Z relative to the leader), updated each frame; -1 if none.</summary>
        public float FarthestHostileZ { get; private set; } = -1f;

        /// <summary>X range hostile zombies may drift into when closing on the squad (its lane).</summary>
        public float ClampMinX = -2.6f, ClampMaxX = 2.6f;

        /// <summary>
        /// Entry: zombies spawn far up the road (in the haze) and jog in faster while still farther than this from
        /// the squad, then slow to their normal walk. They also grow in over their first half second. No pop-in.
        /// </summary>
        public float EntryRushZ = 34f, EntryRushMul = 2.6f;
        /// <summary>Scales every zombie's own walk speed (e.g. Level 10's slow start). Reset to 1 by Clear().</summary>
        public float WalkScale = 1f;
        private const float GROW_IN = 0.5f;
        public int KilledThisRun { get; private set; }
        public int LeakedThisRun { get; private set; }

        /// <summary>Called whenever a zombie reaches the squad line (for the difficulty director).</summary>
        public System.Action OnLeak;

        public static HordeCrowd Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Level1_HordeCrowd");
            return go.AddComponent<HordeCrowd>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            EnsureBuffers();
            ResetSlots();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>
        /// Work buffers. Also re-made lazily: a script recompile during Play mode (domain reload) keeps the component
        /// but empties these non-serialized arrays without calling Awake again → NullReference in Update.
        /// </summary>
        private void EnsureBuffers()
        {
            for (int i = 0; i < BUCKETS; i++) if (buckets[i] == null) buckets[i] = new List<int>(64);
            for (int k = 0; k < POSES; k++)
            {
                if (poseBuffers[k] == null) poseBuffers[k] = new Matrix4x4[CAPACITY];
                if (bruteBuffers[k] == null) bruteBuffers[k] = new Matrix4x4[256];
            }
            for (int k = 0; k < FAR_POSES; k++)
            {
                if (farBuffers[k] == null) farBuffers[k] = new Matrix4x4[CAPACITY];
                if (farBruteBuffers[k] == null) farBruteBuffers[k] = new Matrix4x4[256];
            }
        }

        private void ResetSlots()
        {
            free.Clear();
            for (int i = CAPACITY - 1; i >= 0; i--) { used[i] = false; free.Push(i); }
            count = 0;
            aliveCount = 0;
            highWater = 0;
        }

        public void Clear()
        {
            ResetSlots();
            KilledThisRun = 0;
            FarthestHostileZ = -1f;
            LeakedThisRun = 0;
            Squeeze = false;
            WalkScale = 1f;
            EnsureBuffers();
            for (int i = 0; i < BUCKETS; i++) buckets[i].Clear();
        }

        // ─────────────────────────── spawning ───────────────────────────

        /// <summary>Bakes the zombie art if needed. False if the prefab/art is missing (caller falls back to GameObject zombies).</summary>
        public bool EnsureBaked(GameObject zombiePrefab)
        {
            if (baked && bakedKey == null) return true;
            if (baked) { ReleaseBake(); bakeTried = false; }   // a level used a rigged look (Level 9): back to the chibi
            if (bakeTried) return false;
            bakeTried = true;
            try { baked = Bake(zombiePrefab); }
            catch (System.Exception e) { Debug.LogWarning("[HordeCrowd] bake failed: " + e.Message); baked = false; }
            return baked;
        }

        public void Spawn(Vector3 p, float speed, int health, bool isHarmless = false, bool visibleNow = false)
        {
            if (free.Count == 0) return;
            int i = free.Pop();
            used[i] = true;
            pos[i] = new Vector3(p.x, 0f, p.z);
            walkSpeed[i] = speed;
            phase[i] = Random.Range(0f, Mathf.PI * 2f);
            hp[i] = Mathf.Max(1, health);
            dieT[i] = -1f;
            // pre-placed rows show at full size straight away; so does anything laid out before the first swipe
            // (age only ticks while the run is going, so those would sit invisible and then pop in on the swipe)
            var leader = PlayerRunnerController.Instance;
            bool beforeRun = leader != null && leader.IsWaitingToStart;
            age[i] = visibleNow || beforeRun ? GROW_IN : 0f;
            harmless[i] = isHarmless;
            brute[i] = false;
            rising[i] = false;
            onRoad[i] = false;
            lastVx[i] = 0f;
            divX[i] = p.x;   // home X across the band
            count++;
            if (i >= highWater) highWater = i + 1;
            if (!isHarmless) aliveCount++;
        }

        /// <summary>
        /// A zombie that CRAWLS OUT OF THE GROUND at <paramref name="p"/>: buried for <paramref name="delay"/> s, then claws
        /// its way up leaning forward (dirt bursts up), stands, and only then starts walking. Can't be hit while buried.
        /// </summary>
        public void SpawnRising(Vector3 p, float speed, int health, float delay, bool asBrute = false)
        {
            if (free.Count == 0) return;
            int i = free.Peek();
            Spawn(p, speed, health, false, true);
            if (!used[i]) return;
            brute[i] = asBrute;
            rising[i] = true;
            riseT[i] = -Mathf.Max(0f, delay);
        }

        /// <summary>A big armored zombie (Level 1 "tough" enemy): <paramref name="health"/> HP, drawn bigger, costs 3 soldiers if it gets in.</summary>
        public void SpawnBrute(Vector3 p, float speed, int health)
        {
            if (free.Count == 0) return;
            int i = free.Peek();
            Spawn(p, speed, health);
            if (used[i]) brute[i] = true;
        }

        private static bool s_bruteFrost;
        /// <summary>Level 7: the big zombies are WHITE frost zombies instead of green (user). Off = the normal green brutes.</summary>
        public static bool BruteFrost
        {
            get => s_bruteFrost;
            set
            {
                if (s_bruteFrost == value) return;
                s_bruteFrost = value;
                if (Instance != null) Instance.ApplyBruteLook();
            }
        }

        private void ApplyBruteLook()
        {
            if (bruteMats == null || mats == null) return;
            for (int i = 0; i < bruteMats.Length && i < mats.Length; i++)
            {
                if (bruteMats[i] == null || mats[i] == null) continue;
                string mn = mats[i].name.ToLower();
                Color c = mats[i].color;
                if (mn.Contains("skin")) c = s_bruteFrost ? new Color(0.9f, 0.95f, 1f, 1f) : new Color(0.48f, 0.8f, 0.14f, 1f);
                else if (mn.Contains("shirt")) c = s_bruteFrost ? new Color(0.78f, 0.86f, 0.95f, 1f) : new Color(0.32f, 0.36f, 0.2f, 1f);
                else if (mn.Contains("pants") && s_bruteFrost) c = new Color(0.6f, 0.72f, 0.88f, 1f);
                bruteMats[i].color = c;
            }
        }

        /// <summary>
        /// Level 7 junction: a zombie on a road that joins at an angle. It walks the diagonal
        /// x = <paramref name="x0"/> + <paramref name="slope"/> · max(0, z − <paramref name="bendZ"/>) (world Z) down to the bend,
        /// then straight on to the squad. <paramref name="z"/> is world Z.
        /// </summary>
        public void SpawnOnRoad(float z, float x0, float slope, float bendZ, float speed, int health, bool asBrute)
        {
            if (free.Count == 0) return;
            int i = free.Peek();
            Spawn(new Vector3(x0 + slope * Mathf.Max(0f, z - bendZ), 0f, z), speed, health);
            if (!used[i]) return;
            brute[i] = asBrute;
            onRoad[i] = true;
            roadX0[i] = x0;
            roadSlope[i] = slope;
            roadBend[i] = bendZ;
        }

        /// <summary>Block of zombies in straight lines (cols across X, rows along Z), relative to the leader's Z.</summary>
        public void SpawnBlock(float z0, int rows, int cols, float xMin, float xMax, float rowGap, float speed, int health, bool isHarmless = false)
        {
            float lz = LeaderZ();
            for (int r = 0; r < rows; r++)
            {
                float jitterRow = (r % 2 == 1) ? 0.5f : 0f;
                for (int c = 0; c < cols; c++)
                {
                    float t = cols == 1 ? 0.5f : (c + jitterRow * 0.5f) / (cols - 1 + jitterRow * 0.5f);
                    float x = Mathf.Lerp(xMin, xMax, Mathf.Clamp01(t)) + Random.Range(-0.05f, 0.05f);
                    Spawn(new Vector3(x, 0f, lz + z0 + r * rowGap + Random.Range(-0.06f, 0.06f)), speed, health, isHarmless);
                }
            }
        }

        // ─────────────────────────── bullets ───────────────────────────

        /// <summary>
        /// Bullet moving +Z from <paramref name="p"/> by <paramref name="step"/> this frame. Kills the first zombie on
        /// its path; leftover damage pierces into the next ones (up to 6). True if the bullet was used up.
        /// </summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var c = Instance;
            if (c == null || !c.baked || c.aliveCount == 0) return false;
            if (c.buckets[0] == null) c.EnsureBuffers();
            return c.BulletHit(p, step, damage);
        }

        private bool BulletHit(Vector3 p, float step, int damage)
        {
            float hitR = HIT_RADIUS_X * DrawScale;
            int b0 = Bucket(p.x - hitR), b1 = Bucket(p.x + hitR);
            float zA = p.z - 0.35f, zB = p.z + step + 0.35f;
            bool hitAny = false;
            int remaining = Mathf.Max(1, damage);
            for (int pierce = 0; pierce < 6 && remaining > 0; pierce++)
            {
                int best = -1; float bestZ = float.MaxValue;
                for (int b = b0; b <= b1; b++)
                {
                    var list = buckets[b];
                    for (int k = 0; k < list.Count; k++)
                    {
                        int i = list[k];
                        if (!used[i] || dieT[i] >= 0f) continue;
                        float z = pos[i].z;
                        if (z < zA || z > zB || z >= bestZ) continue;
                        if (Mathf.Abs(pos[i].x - p.x) > hitR) continue;
                        best = i; bestZ = z;
                    }
                }
                if (best < 0) break;
                hitAny = true;
                int take = Mathf.Min(remaining, hp[best]);
                hp[best] -= take;
                remaining -= take;
                if (hp[best] <= 0) Kill(best);
            }
            return hitAny;
        }

        /// <summary>Nearest living hostile zombie to <paramref name="from"/> (XZ) within <paramref name="maxDist"/> (Level 9 guardian rockets).</summary>
        public bool TryGetNearestHostile(Vector3 from, float maxDist, out Vector3 at)
        {
            at = default;
            float best = maxDist * maxDist;
            bool found = false;
            for (int i = 0; i < highWater; i++)
            {
                if (!used[i] || harmless[i] || dieT[i] >= 0f || (rising[i] && riseT[i] < 0f)) continue;
                float dx = pos[i].x - from.x, dz = pos[i].z - from.z;
                float d2 = dx * dx + dz * dz;
                if (d2 >= best) continue;
                best = d2;
                at = pos[i];
                found = true;
            }
            return found;
        }

        /// <summary>Nearest living hostile zombie to <paramref name="from"/> that is at least at <paramref name="minZ"/>
        /// (in front of the squad: the rescue helicopter never fires back into its own team).</summary>
        public bool TryGetNearestHostileAhead(Vector3 from, float minZ, float maxDist, out Vector3 at)
        {
            at = default;
            float best = maxDist * maxDist;
            bool found = false;
            for (int i = 0; i < highWater; i++)
            {
                if (!used[i] || harmless[i] || dieT[i] >= 0f || (rising[i] && riseT[i] < 0f)) continue;
                if (pos[i].z < minZ) continue;
                float dx = pos[i].x - from.x, dz = pos[i].z - from.z;
                float d2 = dx * dx + dz * dz;
                if (d2 >= best) continue;
                best = d2;
                at = pos[i];
                found = true;
            }
            return found;
        }

        /// <summary>Level 2 blasts (TNT barrels, rockets): every zombie within <paramref name="r"/> (XZ) dies. Returns the count.</summary>
        public int KillInRadius(Vector3 c, float r)
        {
            if (!baked || count == 0) return 0;
            if (buckets[0] == null) EnsureBuffers();
            float r2 = r * r;
            int n = 0;
            // only the x-buckets the blast overlaps (spatial hash rebuilt every frame in Update)
            int b0 = Bucket(c.x - r), b1 = Bucket(c.x + r);
            for (int b = b0; b <= b1; b++)
            {
                var list = buckets[b];
                for (int k = 0; k < list.Count; k++)
                {
                    int i = list[k];
                    if (!used[i] || dieT[i] >= 0f) continue;
                    float dx = pos[i].x - c.x, dz = pos[i].z - c.z;
                    if (dx * dx + dz * dz > r2) continue;
                    Kill(i);
                    n++;
                }
            }
            return n;
        }

        /// <summary>Level 2: zombies parked in place (walk speed 0) start marching at <paramref name="speed"/>.</summary>
        public void StartMarch(float speed)
        {
            for (int i = 0; i < highWater; i++)
                if (used[i] && dieT[i] < 0f && walkSpeed[i] <= 0.001f) walkSpeed[i] = speed;
        }

        private void Kill(int i)
        {
            if (dieT[i] >= 0f) return;
            dieT[i] = 0f;
            if (!harmless[i]) aliveCount--;
            KilledThisRun++;
            // Mob-Control-style pop burst (capped per frame inside PopPuffFx)
            PopPuffFx.Emit(pos[i] + new Vector3(0f, brute[i] ? 1.3f : 0.9f, 0f),
                           brute[i] ? PopPuffFx.BruteGreen : PopPuffFx.ZombieGreen, brute[i] ? 1.6f : 1f);
            if (Time.time >= nextDieSound)
            {
                nextDieSound = Time.time + 0.09f;
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(false, pos[i], true);
            }
        }

        private void Free(int i)
        {
            if (!used[i]) return;
            if (dieT[i] < 0f && !harmless[i]) aliveCount--;
            used[i] = false;
            free.Push(i);
            count--;
        }

        private static int Bucket(float x) => Mathf.Clamp(Mathf.FloorToInt((x - BUCKET_MIN_X) / BUCKET_W), 0, BUCKETS - 1);

        private static float LeaderZ()
        {
            var p = PlayerRunnerController.Instance;
            return p != null ? p.transform.position.z : 0f;
        }

        // ─────────────────────────── simulation + drawing ───────────────────────────

        private void Update()
        {
            if (!baked || count == 0) return;
            if (buckets[0] == null || poseBuffers[0] == null || bruteBuffers[0] == null || farBuffers[0] == null) EnsureBuffers();
            var ui = ZombieRunnerUIManager.Instance;
            if (ui != null && ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay) return;   // not drawn off-gameplay

            var leader = PlayerRunnerController.Instance;
            bool moving = leader != null && !leader.IsDead &&
                          (ui == null || (ui.IsGameActive && !ui.IsModalOpen && !ui.IsWaitingForFirstSwipe));
            float dt = moving && !Frozen ? Time.deltaTime : 0f;
            float road = 0f;
            var rm = MobControl.Level.EndlessRoadManager.Instance;
            if (rm != null && rm.IsMoving) road = rm.RoadSpeed;
            Vector3 lp = leader != null ? leader.transform.position : Vector3.zero;
            // how wide the squad stands (leader + formation) for army-lane contact
            float squadHalfW = leader != null ? 0.55f + Mathf.Min(1.35f, leader.SquadAllyCount * 0.15f) : 0.55f;

            for (int b = 0; b < BUCKETS; b++) buckets[b].Clear();
            float farHostile = -1f;
            for (int k = 0; k < POSES; k++) poseCounts[k] = 0;
            for (int k = 0; k < POSES; k++) bruteCounts[k] = 0;
            for (int k = 0; k < FAR_POSES; k++) { farCounts[k] = 0; farBruteCounts[k] = 0; }
            // a very big horde switches to the light mesh sooner
            float lodZ = lp.z + (count > 170 ? LodDistance * 0.7f : LodDistance);

            int hw = highWater;
            for (int i = 0; i < hw; i++)
            {
                if (!used[i]) continue;

                if (dieT[i] >= 0f)
                {
                    dieT[i] += Time.deltaTime;
                    if (dieT[i] >= DIE_TIME) { Free(i); continue; }
                }
                else if (rising[i])
                {
                    // crawling out of the ground: stays put until it has climbed out
                    if (dt > 0f)
                    {
                        float before = riseT[i];
                        riseT[i] += dt;
                        if (before < 0f && riseT[i] >= 0f)
                            MobControl.Level.L5Fx.Puff(pos[i] + new Vector3(0f, 0.1f, 0f), 5, 0.45f, 1.3f, RiseDirt, 0.7f);
                        phase[i] += dt * ANIM_SPEED * 1.6f;   // arms clawing
                        if (riseT[i] >= RISE_TIME) rising[i] = false;
                    }
                    if (riseT[i] < 0f) continue;   // still buried: not drawn, can't be shot
                }
                else if (dt > 0f)
                {
                    Vector3 p = pos[i];
                    float far = p.z - lp.z > EntryRushZ ? EntryRushMul : 1f;   // jog in from the distance
                    p.z -= (walkSpeed[i] * far * WalkScale + road) * dt;
                    float dz = p.z - lp.z;
                    age[i] += dt;
                    if (harmless[i])
                    {
                        // army lane: marches straight down its lane. It only hurts the squad if the squad has
                        // crossed the divider and stands in its way; otherwise it walks past and leaves.
                        pos[i] = p;
                        phase[i] += dt * ANIM_SPEED;
                        if (dz <= 0.35f && dz > -0.6f && Mathf.Abs(p.x - lp.x) <= squadHalfW) { Leak(i, leader); continue; }
                        if (dz < -7f) { Free(i); continue; }
                    }
                    else
                    {
                        // straight down the road (user: no sideways/diagonal slide when they come past the divider)
                        // — except on a Level 7 side road, which they follow round its bend
                        if (onRoad[i])
                        {
                            roadBend[i] -= road * dt;
                            p.x = roadX0[i] + roadSlope[i] * Mathf.Max(0f, p.z - roadBend[i]);
                        }
                        else if (Squeeze && BandMax > BandMin)
                        {
                            // beside the block: squeeze into [SqueezeMinX..BandMax]; elsewhere walk at home X (fans back out)
                            float tx = divX[i];
                            if (dz > SqueezeNearZ && dz <= SqueezeFarZ)
                                tx = Mathf.Lerp(SqueezeMinX, BandMax, Mathf.InverseLerp(BandMin, BandMax, divX[i]));
                            if (Mathf.Abs(tx - p.x) > 0.01f)
                            {
                                float step = Mathf.Max(0.6f, walkSpeed[i] * far) * SqueezeRate * dt;
                                float nx = Mathf.MoveTowards(p.x, tx, step);
                                lastVx[i] = (nx - p.x) / dt;
                                p.x = nx;
                            }
                            else lastVx[i] = 0f;
                        }
                        else lastVx[i] = 0f;
                        pos[i] = p;
                        phase[i] += dt * ANIM_SPEED;
                    }

                    if (!harmless[i] && dz <= 0.35f)
                    {
                        Leak(i, leader);
                        continue;
                    }
                }

                if (!harmless[i] && dieT[i] < 0f && pos[i].z - lp.z > farHostile) farHostile = pos[i].z - lp.z;
                // bucket + draw
                if (dieT[i] < 0f) buckets[Bucket(pos[i].x)].Add(i);   // army-lane marchers can be shot too (cross over and mow them)
                int pose = (int)(Mathf.Repeat(phase[i], Mathf.PI * 2f) / (Mathf.PI * 2f) * POSES) % POSES;
                // death: quick cartoon swell (1 -> 1.3) then collapse to nothing = "pop"; spawn: smooth grow-in
                float s;
                if (dieT[i] >= 0f)
                {
                    float k = dieT[i] / DIE_TIME;
                    s = k < 0.35f ? Mathf.Lerp(1f, 1.3f, k / 0.35f) : Mathf.Lerp(1.3f, 0f, (k - 0.35f) / 0.65f);
                }
                else s = Mathf.SmoothStep(0f, 1f, age[i] / GROW_IN);
                Vector3 drawPos = pos[i];
                if (dieT[i] >= 0f) drawPos.y += dieT[i] * 1.5f;
                Quaternion drawRot = s_faceBack;
                if (onRoad[i] && dieT[i] < 0f && pos[i].z > roadBend[i] && roadSlope[i] != 0f)
                    drawRot = Quaternion.LookRotation(new Vector3(-roadSlope[i], 0f, -1f), Vector3.up);   // faces down its road
                else if (lastVx[i] != 0f && dieT[i] < 0f)
                    drawRot = Quaternion.LookRotation(new Vector3(lastVx[i], 0f, -Mathf.Max(0.6f, walkSpeed[i])), Vector3.up);   // turns into its fan path
                if (rising[i] && dieT[i] < 0f)
                {
                    // climbs up out of the earth bent forward, straightening as it comes free
                    float k = Mathf.Clamp01(riseT[i] / RISE_TIME);
                    float e = 1f - (1f - k) * (1f - k);
                    drawPos.y -= RISE_DEPTH * (brute[i] ? BRUTE_SCALE : 1f) * (1f - e);
                    drawRot = Quaternion.AngleAxis(-RISE_LEAN * (1f - e), Vector3.right) * s_faceBack;
                }
                bool isFar = farMeshes != null && drawPos.z > lodZ;
                bool green = brute[i] && bruteMats != null;
                Matrix4x4 m = Matrix4x4.TRS(drawPos, drawRot, modelScale * ((brute[i] ? s * BRUTE_SCALE : s) * DrawScale));
                if (isFar)
                {
                    int fp = pose * FAR_POSES / POSES;
                    if (green && farBruteCounts[fp] < 256) farBruteBuffers[fp][farBruteCounts[fp]++] = m;
                    else farBuffers[fp][farCounts[fp]++] = m;
                }
                else if (green && bruteCounts[pose] < 256) bruteBuffers[pose][bruteCounts[pose]++] = m;
                else poseBuffers[pose][poseCounts[pose]++] = m;
            }

            FarthestHostileZ = farHostile;
            while (highWater > 0 && !used[highWater - 1]) highWater--;   // shrink past freed slots at the top
            Draw();
        }

        private static readonly Quaternion s_faceBack = Quaternion.LookRotation(Vector3.back, Vector3.up);

        /// <summary>A zombie reached the squad line: it takes one soldier with it.</summary>
        private void Leak(int i, PlayerRunnerController leader)
        {
            Vector3 p = pos[i];
            int hit = brute[i] ? BRUTE_BREACH : 1;
            Free(i);
            LeakedThisRun++;
            OnLeak?.Invoke();
            if (leader == null || leader.IsDead) return;

            int left = hit;
            if (MobControl.Level.PowerStripManager.IsActive) left = MobControl.Level.PowerStripManager.Instance.AbsorbHits(hit);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            if (left > 0 && Time.time >= nextLeaderHit)
            {
                // no soldiers left: zombies are ON the player now. Each one that reaches him takes a quarter of his HP
                // (user: the player never died when zombies reached him — 1 HP per zombie with an 18-30 HP leader)
                nextLeaderHit = Time.time + 0.12f;
                leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.25f)));
            }
            leader.SpawnMemberLostEffect(new Vector3(p.x, 0.5f, leader.transform.position.z));
            BaseBreachFlash.Pulse(left > 0 ? 0.55f : 0.3f);   // red screen flash: an enemy got into the base
        }

        private void Draw()
        {
            if (bruteMats != null) DrawSet(poseMeshes, bruteBuffers, bruteCounts, bruteMats);
            DrawSet(poseMeshes, poseBuffers, poseCounts, mats);
            if (farMeshes == null) return;
            if (bruteMats != null) DrawSet(farMeshes, farBruteBuffers, farBruteCounts, bruteMats);
            DrawSet(farMeshes, farBuffers, farCounts, mats);
        }

        private void DrawSet(Mesh[] meshes, Matrix4x4[][] buffers, int[] counts, Material[] set)
        {
            for (int k = 0; k < meshes.Length; k++)
            {
                int n = counts[k];
                if (n == 0) continue;
                Mesh mesh = meshes[k];
                var buf = buffers[k];
                for (int start = 0; start < n; start += 1023)
                {
                    int len = Mathf.Min(1023, n - start);
                    // first (usually only) batch is drawn straight from the buffer: no copy
                    Matrix4x4[] src = buf;
                    if (start > 0) { System.Array.Copy(buf, start, chunk, 0, len); src = chunk; }
                    for (int sub = 0; sub < set.Length; sub++)
                        Graphics.DrawMeshInstanced(mesh, sub, set[sub], src, len, null,
                            ShadowCastingMode.Off, true, 0, null, LightProbeUsage.Off);
                }
            }
        }

        // ─────────────────────────── baking ───────────────────────────

        // ───────── rigged look (Level 9: the user's Meshy red zombie) ─────────
        private string bakedKey, rigFailedKey;
        private float chibiHeight = -1f;

        /// <summary>Draws the horde with a rigged FBX instead of the chibi: <paramref name="folder"/>/Walk.fbx (+ Body_Mat0
        /// texture) baked into the same 8 walk poses, scaled to the chibi's height × <paramref name="heightMul"/>.
        /// False (and the chibi stays) when the model is missing.</summary>
        public bool EnsureBakedRigged(string folder, float heightMul = 1f)
        {
            if (baked && bakedKey == folder) return true;
            if (rigFailedKey == folder) return baked;
            if (baked && bakedKey == null && poseMeshes != null && poseMeshes[0] != null)
                chibiHeight = poseMeshes[0].bounds.size.y * modelScale.y;
            bool ok = false;
            Mesh[] np = null; Material[] nm = null; Vector3 ns = Vector3.one;
            try { ok = BakeRigged(folder, heightMul, out np, out nm, out ns); }
            catch (System.Exception e) { Debug.LogWarning("[HordeCrowd] rigged bake failed: " + e.Message); ok = false; }
            if (!ok) { rigFailedKey = folder; Debug.LogWarning("[HordeCrowd] rigged horde NOT used (model/clip missing): " + folder); return baked; }
            ReleaseBake();
            poseMeshes = np;
            farMeshes = new Mesh[FAR_POSES];
            for (int k = 0; k < FAR_POSES; k++) farMeshes[k] = np[k * POSES / FAR_POSES];   // shared, not separate meshes
            mats = nm;
            bruteMats = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++) bruteMats[i] = new Material(mats[i]) { name = mats[i].name + "_Brute" };
            ApplyBruteLook();
            modelScale = ns;
            bakedKey = folder;
            baked = true;
            Debug.LogWarning("[HordeCrowd] rigged horde ready: " + folder + " verts " + np[0].vertexCount + " scale " + ns.x.ToString("F3"));
            bakeTried = true;
            return true;
        }

        private void ReleaseBake()
        {
            var gone = new HashSet<Object>();
            void Kill(Object o) { if (o != null && gone.Add(o)) Destroy(o); }
            if (poseMeshes != null) foreach (var m in poseMeshes) Kill(m);
            if (farMeshes != null) foreach (var m in farMeshes) Kill(m);
            if (mats != null) foreach (var m in mats) Kill(m);
            if (bruteMats != null) foreach (var m in bruteMats) Kill(m);
            poseMeshes = null; farMeshes = null; mats = null; bruteMats = null;
            baked = false;
            bakedKey = null;
            modelScale = Vector3.one;
        }

        private bool BakeRigged(string folder, float heightMul, out Mesh[] poses, out Material[] outMats, out Vector3 scale)
        {
            poses = null; outMats = null; scale = Vector3.one;
            var model = Resources.Load<GameObject>(folder + "/Walk");
            if (model == null) Debug.LogWarning("[HordeCrowd] no model at Resources/" + folder + "/Walk");
            AnimationClip walk = null;
            foreach (var c in Resources.LoadAll<AnimationClip>(folder + "/Walk"))
                if (c != null && !c.name.StartsWith("__preview__")) { walk = c; break; }
            if (model == null || walk == null) return false;
            var tmpl = Instantiate(model, new Vector3(0f, -500f, 0f), Quaternion.identity);
            tmpl.name = "HordeCrowd_RigTemplate";
            try
            {
                tmpl.transform.localScale = Vector3.one;
                var smrs = tmpl.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (smrs.Length == 0) return false;
                var mat = MobControl.Level.Level2Arena.Lit("M_HordeRigged", Color.white, 0.25f, 0f);
                mat.enableInstancing = true;
                var tex = Resources.Load<Texture2D>(folder + "/Body_Mat0");
                if (tex != null) mat.mainTexture = tex;
                outMats = new[] { mat };

                Matrix4x4 toRoot = tmpl.transform.worldToLocalMatrix;
                float len = Mathf.Max(0.05f, walk.length);
                poses = new Mesh[POSES];
                float minY = float.MaxValue, maxY = float.MinValue;
                var tmp = new Mesh();
                for (int f = 0; f < POSES; f++)
                {
                    walk.SampleAnimation(tmpl, len * f / POSES);
                    var ci = new CombineInstance[smrs.Length];
                    for (int r = 0; r < smrs.Length; r++)
                    {
                        var baked1 = new Mesh();
                        smrs[r].BakeMesh(baked1, true);
                        var t = smrs[r].transform;
                        ci[r] = new CombineInstance { mesh = baked1, transform = toRoot * Matrix4x4.TRS(t.position, t.rotation, Vector3.one) };
                    }
                    var pm = new Mesh { name = "HordeRigged_Pose" + f, indexFormat = IndexFormat.UInt32 };
                    pm.CombineMeshes(ci, true, true);
                    for (int r = 0; r < ci.Length; r++) Destroy(ci[r].mesh);
                    pm.RecalculateBounds();
                    minY = Mathf.Min(minY, pm.bounds.min.y);
                    maxY = Mathf.Max(maxY, pm.bounds.max.y);
                    poses[f] = pm;
                }
                Destroy(tmp);
                // feet on the ground (shared offset so the walk doesn't bob through the deck)
                for (int f = 0; f < POSES; f++)
                {
                    var v = poses[f].vertices;
                    for (int k = 0; k < v.Length; k++) v[k].y -= minY;
                    poses[f].vertices = v;
                    poses[f].RecalculateBounds();
                    poses[f].UploadMeshData(true);
                }
                float h = Mathf.Max(0.01f, maxY - minY);
                float target = (chibiHeight > 0.1f ? chibiHeight : 1.2f) * heightMul;
                scale = Vector3.one * (target / h);
                return true;
            }
            finally
            {
                Destroy(tmpl);
            }
        }

        private bool Bake(GameObject prefab)
        {
            if (prefab == null) return false;
            var tmpl = Instantiate(prefab, new Vector3(0f, -500f, 0f), Quaternion.identity);
            tmpl.name = "HordeCrowd_BakeTemplate";
            try
            {
                modelScale = prefab.transform.localScale;
                tmpl.transform.localScale = Vector3.one;     // bake in unit scale, apply the prefab scale when drawing
                foreach (var mb in tmpl.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) mb.enabled = false;
                var anim = tmpl.GetComponentInChildren<ChibiZombieAnimator>(true);

                // body parts to bake (no health bar / UI bits)
                var parts = new List<MeshRenderer>();
                foreach (var mr in tmpl.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                    if (IsUnderNamed(mr.transform, tmpl.transform, "Health")) continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (mr.GetComponent<TMPro.TMP_Text>() != null) continue;
                    parts.Add(mr);
                }
                if (parts.Count == 0) return false;

                // fixed material order (one sub-mesh each)
                var matList = new List<Material>();
                foreach (var mr in parts)
                {
                    var m = mr.sharedMaterial;
                    if (m != null && !matList.Contains(m)) matList.Add(m);
                }
                mats = new Material[matList.Count];
                for (int i = 0; i < mats.Length; i++)
                {
                    mats[i] = new Material(matList[i]) { name = matList[i].name + "_HordeInstanced", enableInstancing = true };
                }
                // green-skinned copies for the big brutes (same shader + instancing, only the colour changes)
                bruteMats = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++) bruteMats[i] = new Material(mats[i]) { name = mats[i].name + "_Brute" };
                ApplyBruteLook();

                // rest pose of the bones the chibi animator moves
                Vector3 bodyPos0 = anim != null && anim.bodyRoot != null ? anim.bodyRoot.localPosition : Vector3.zero;
                Quaternion lArm0 = anim != null && anim.leftArm != null ? anim.leftArm.localRotation : Quaternion.identity;
                Quaternion rArm0 = anim != null && anim.rightArm != null ? anim.rightArm.localRotation : Quaternion.identity;

                poseMeshes = new Mesh[POSES];
                Matrix4x4 toRoot = tmpl.transform.worldToLocalMatrix;
                for (int f = 0; f < POSES; f++)
                {
                    if (anim != null) ApplyWalkPose(anim, f / (float)POSES * Mathf.PI * 2f, bodyPos0, lArm0, rArm0);
                    poseMeshes[f] = CombinePose(parts, matList, toRoot, f, false);
                }
                // the light far-away set: coarser shapes, tiny details dropped
                farMeshes = new Mesh[FAR_POSES];
                for (int f = 0; f < FAR_POSES; f++)
                {
                    if (anim != null) ApplyWalkPose(anim, f / (float)FAR_POSES * Mathf.PI * 2f, bodyPos0, lArm0, rArm0);
                    farMeshes[f] = CombinePose(parts, matList, toRoot, f, true);
                }
                return true;
            }
            finally
            {
                Destroy(tmpl);
            }
        }

        private static bool IsUnderNamed(Transform t, Transform root, string token)
        {
            for (var c = t; c != null && c != root; c = c.parent)
                if (c.name.Contains(token)) return true;
            return false;
        }

        /// <summary>Exactly the pose ChibiZombieAnimator.Update produces at this walk phase.</summary>
        private static void ApplyWalkPose(ChibiZombieAnimator a, float walkPhase, Vector3 bodyPos0, Quaternion lArm0, Quaternion rArm0)
        {
            float sinP = Mathf.Sin(walkPhase), cosP = Mathf.Cos(walkPhase);
            if (a.leftLeg != null) a.leftLeg.localRotation = Quaternion.Euler(-sinP * a.legSwingAngle, 0f, 0f);
            if (a.rightLeg != null) a.rightLeg.localRotation = Quaternion.Euler(sinP * a.legSwingAngle, 0f, 0f);
            if (a.bodyRoot != null)
            {
                a.bodyRoot.localPosition = bodyPos0 + new Vector3(0f, Mathf.Abs(sinP) * a.headBobAmount, 0.02f);
                a.bodyRoot.localRotation = Quaternion.Euler(5.5f, sinP * 2.5f, sinP * a.bodyWobbleAngle);
            }
            if (a.head != null) a.head.localRotation = Quaternion.Euler(Mathf.Abs(cosP) * 5f - 2f, sinP * 4f, -sinP * 2.5f);
            if (a.leftArm != null) a.leftArm.localRotation = lArm0 * Quaternion.Euler(sinP * a.armSwayAngle, 0f, cosP * 3f);
            if (a.rightArm != null) a.rightArm.localRotation = rArm0 * Quaternion.Euler(-sinP * a.armSwayAngle, 0f, -cosP * 3f);
        }

        private static Mesh CombinePose(List<MeshRenderer> parts, List<Material> matList, Matrix4x4 toRoot, int frame, bool far)
        {
            var perMat = new Mesh[matList.Count];
            for (int m = 0; m < matList.Count; m++)
            {
                var ci = new List<CombineInstance>();
                foreach (var mr in parts)
                {
                    if (mr.sharedMaterial != matList[m]) continue;
                    // the chibi zombie is built from Unity's primitives (768-tri spheres, 832-tri capsules): ~12.7k tris
                    // per zombie, ~3.8M for a 300-strong horde — the main phone lag on levels 2-4. Same shapes at a
                    // fraction of the triangles; at horde size on screen they look identical.
                    // far set: skip specks (never the only part of a material, so the sub-mesh list stays the same)
                    Vector3 size = mr.bounds.size;
                    if (far && ci.Count > 0 && Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < 0.09f) continue;
                    var source = mr.GetComponent<MeshFilter>().sharedMesh;
                    var mesh = far ? LowPolyPrimitives.ReplaceFar(source) : LowPolyPrimitives.Replace(source);
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        ci.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = toRoot * mr.transform.localToWorldMatrix });
                }
                var sub = new Mesh { indexFormat = IndexFormat.UInt32 };
                sub.CombineMeshes(ci.ToArray(), true, true);
                perMat[m] = sub;
            }
            var all = new CombineInstance[perMat.Length];
            for (int m = 0; m < perMat.Length; m++) all[m] = new CombineInstance { mesh = perMat[m], transform = Matrix4x4.identity };
            int totalVerts = 0;
            for (int m = 0; m < perMat.Length; m++) totalVerts += perMat[m].vertexCount;
            var final = new Mesh { name = (far ? "HordeZombie_Far" : "HordeZombie_Pose") + frame, indexFormat = totalVerts < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
            final.CombineMeshes(all, false, true);
            final.RecalculateBounds();
            final.UploadMeshData(true);
            for (int m = 0; m < perMat.Length; m++) Destroy(perMat[m]);
            return final;
        }
    }

    /// <summary>
    /// Low-poly stand-ins for Unity's built-in primitives with the same size and pivot (sphere Ø1; capsule 2 tall,
    /// radius 0.5; cylinder 2 tall, radius 0.5, all along Y), used when baking the horde zombie.
    ///   Sphere 768 → 140 tris, Capsule 832 → 160 tris, Cylinder 80 → 40 tris.
    /// </summary>
    public static class LowPolyPrimitives
    {
        private static Mesh s_sphere, s_capsule, s_cylinder;
        private const int LON = 10, LAT = 7, HEMI = 3, CYL_SIDES = 10;
        // the far set (set just while it is being built)
        private static int s_lon = LON, s_lat = LAT, s_hemi = HEMI, s_sides = CYL_SIDES;
        private static Mesh s_farSphere, s_farCapsule, s_farCylinder;

        public static Mesh ReplaceFar(Mesh m)
        {
            if (m == null) return m;
            string n = m.name;
            bool sphere = n.StartsWith("Sphere") || n == "LowSphere";
            bool capsule = n.StartsWith("Capsule") || n == "LowCapsule";
            bool cylinder = n.StartsWith("Cylinder") || n == "LowCylinder";
            if (!sphere && !capsule && !cylinder) return m;
            s_lon = 6; s_lat = 4; s_hemi = 1; s_sides = 5;
            Mesh r = sphere ? (s_farSphere != null ? s_farSphere : (s_farSphere = BuildSphere()))
                   : capsule ? (s_farCapsule != null ? s_farCapsule : (s_farCapsule = BuildCapsule()))
                   : (s_farCylinder != null ? s_farCylinder : (s_farCylinder = BuildCylinder()));
            s_lon = LON; s_lat = LAT; s_hemi = HEMI; s_sides = CYL_SIDES;
            return r;
        }
        private static readonly HashSet<GameObject> s_done = new HashSet<GameObject>();

        /// <summary>Swaps the primitive meshes of a spawned (pooled) object for the low-poly ones, once per object.</summary>
        public static void ApplyOnce(GameObject go)
        {
            if (go == null || !s_done.Add(go)) return;
            if (s_done.Count > 512) s_done.RemoveWhere(g => g == null);   // forget destroyed ones
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf != null && mf.sharedMesh != null) mf.sharedMesh = Replace(mf.sharedMesh);
        }

        public static Mesh Replace(Mesh m)
        {
            if (m == null) return m;
            string n = m.name;
            if (n.StartsWith("Sphere")) return s_sphere != null ? s_sphere : (s_sphere = BuildSphere());
            if (n.StartsWith("Capsule")) return s_capsule != null ? s_capsule : (s_capsule = BuildCapsule());
            if (n.StartsWith("Cylinder")) return s_cylinder != null ? s_cylinder : (s_cylinder = BuildCylinder());
            return m;
        }

        private static Mesh BuildSphere()
        {
            var rings = new List<(float phi, float yOff)>();
            for (int i = 0; i <= s_lat; i++) rings.Add((Mathf.PI * i / s_lat, 0f));
            return BuildRings("LowSphere", rings);
        }

        private static Mesh BuildCapsule()
        {
            var rings = new List<(float phi, float yOff)>();
            for (int i = 0; i <= s_hemi; i++) rings.Add((Mathf.PI * 0.5f * i / s_hemi, 0.5f));                  // top cap
            for (int i = 0; i <= s_hemi; i++) rings.Add((Mathf.PI * 0.5f + Mathf.PI * 0.5f * i / s_hemi, -0.5f)); // bottom cap
            return BuildRings("LowCapsule", rings);
        }

        /// <summary>Rings of latitude angle phi (0 = top), each shifted by yOff; neighbouring rings are stitched.</summary>
        private static Mesh BuildRings(string name, List<(float phi, float yOff)> rings)
        {
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int r = 0; r < rings.Count; r++)
            {
                float phi = rings[r].phi, sy = Mathf.Cos(phi), sr = Mathf.Sin(phi);
                for (int j = 0; j <= s_lon; j++)
                {
                    float th = Mathf.PI * 2f * j / s_lon;
                    var dir = new Vector3(sr * Mathf.Cos(th), sy, sr * Mathf.Sin(th));
                    v.Add(dir * 0.5f + new Vector3(0f, rings[r].yOff, 0f));
                    nrm.Add(dir);
                    uv.Add(new Vector2(j / (float)s_lon, 1f - r / (float)(rings.Count - 1)));
                }
            }
            int w = s_lon + 1;
            for (int r = 0; r < rings.Count - 1; r++)
                for (int j = 0; j < s_lon; j++)
                {
                    int a = r * w + j, b = a + 1, c = a + w, d = c + 1;
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildCylinder()
        {
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // side
            for (int j = 0; j <= s_sides; j++)
            {
                float th = Mathf.PI * 2f * j / s_sides;
                var d = new Vector3(Mathf.Cos(th), 0f, Mathf.Sin(th));
                v.Add(d * 0.5f + Vector3.up); nrm.Add(d); uv.Add(new Vector2(j / (float)s_sides, 1f));
                v.Add(d * 0.5f + Vector3.down); nrm.Add(d); uv.Add(new Vector2(j / (float)s_sides, 0f));
            }
            for (int j = 0; j < s_sides; j++)
            {
                int a = j * 2, b = a + 1, c = a + 2, d = a + 3;
                tri.Add(a); tri.Add(c); tri.Add(b);
                tri.Add(c); tri.Add(d); tri.Add(b);
            }
            // caps
            for (int cap = 0; cap < 2; cap++)
            {
                float y = cap == 0 ? 1f : -1f;
                var n = cap == 0 ? Vector3.up : Vector3.down;
                int center = v.Count;
                v.Add(new Vector3(0f, y, 0f)); nrm.Add(n); uv.Add(new Vector2(0.5f, 0.5f));
                for (int j = 0; j <= s_sides; j++)
                {
                    float th = Mathf.PI * 2f * j / s_sides;
                    v.Add(new Vector3(Mathf.Cos(th) * 0.5f, y, Mathf.Sin(th) * 0.5f)); nrm.Add(n);
                    uv.Add(new Vector2(0.5f + Mathf.Cos(th) * 0.5f, 0.5f + Mathf.Sin(th) * 0.5f));
                }
                for (int j = 0; j < s_sides; j++)
                {
                    int a = center + 1 + j, b = a + 1;
                    if (cap == 0) { tri.Add(center); tri.Add(b); tri.Add(a); }
                    else { tri.Add(center); tri.Add(a); tri.Add(b); }
                }
            }
            var m = new Mesh { name = "LowCylinder" };
            m.SetVertices(v); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
