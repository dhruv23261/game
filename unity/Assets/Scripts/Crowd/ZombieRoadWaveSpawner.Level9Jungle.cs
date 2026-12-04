using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// World 2 — Level 9 "TEMPLE BRIDGE" (content level 10), built after the user's Mob Control ad short.
    ///   INTRO   the chopper flies in low over the jungle; the trees shake, a vine lashes out, grabs the skid and drags
    ///           the chopper down; the squad jumps out onto the bridge, the vine snaps. Swipe held meanwhile.
    ///   PLAY    the squad holds the near end of the temple bridge (world stands still, the squad side-steps):
    ///           LEFT   the gold guardian on its altar (HP number). Shoot it free and it fights for you.
    ///           MIDDLE Level 1's red army marching out of the temple gate.
    ///           RIGHT  a long "+1" column rolling in, gold "LV+1" gun pickups between the tiles.
    ///   BOSS    after ~24 s the JUNGLE BRUTE walks down the army lane (big HP bar). If it reaches the squad it punches
    ///           soldiers away (defeat when the squad is gone); the guardian wrestles it and holds it back.
    ///           Brute down → victory.
    /// Art + pieces: Level/Level9Temple.cs (bridge, altar, guardian, rockets, LV pickup), Level/Level9Jungle.cs (jungle).
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        // user (3 Dec): enemies further back, the squad WALKS up to them first; tougher; no LV pickups; minus tiles
        private const float L9_WALK_DIST = 10f;         // metres the squad walks up the bridge after the swipe
        private const float L9_WALK_SPEED = 2.6f;
        private const float L9_ALTAR_Z = 7.5f + L9_WALK_DIST;   // the "3" block, ends up ~7.5 m in front of the squad
        private const float L9_BRUTE_FROM = 12f;        // big red zombies join the army from here, every L9_BRUTE_EVERY s
        private const float L9_ARMY_WALK = 2.8f;        // red army march (Level 1 uses 3.2): a steady, never-ending flow
        // user (4 Dec screenshot): the red army fills BOTH lanes — its own AND the block's lane behind the "3" block;
        // beside the block it squeezes right to get past, in front of it it fans back out over both lanes
        private const float L9_BAND_MIN = -3.0f, L9_BAND_MAX = Level9Temple.ARMY_MAX_X;
        private const int L9_BAND_COLS = 8;
        private const float L9_SQUEEZE_X = -1.2f;      // just right of the block
        private const float L9_SQUEEZE_FAR = 12f, L9_SQUEEZE_NEAR = 6f;   // m ahead of the squad (block spans ~6.2..8.8)
        private const float L9_ARMY_FROM = 30f;         // first row of the red army, before the squad walks up
        private const float L9_BRUTE_EVERY = 4.5f;
        private const int L9_ARMY_CAP = 820;             // high cap: the red stream never skips a row (user: flow must not break)
        private const float L9_ARMY_AHEAD = 100f;       // deep in the sea haze: they walk in out of it, never pop in
        private const float L9_BRIDGE_END = 150f;      // long enough to vanish into the sea haze
        private const float L9_OPEN_UNTIL = 10.5f + L9_WALK_DIST;   // open deck with dashed lines up to here, a lane curb beyond
        // user (4 Dec): the green mutant is not one boss — it comes 2-3 at a time, again and again, down the MIDDLE
        // lane at the army's steady pace (no faster stride far out). All groups down = level cleared.
        private const float L9_BOSS_AT = 6f;            // first group, s after the walk-up
        private const float L9_MUTANT_EVERY = 13f;      // next group this long after the last one (or sooner if all are down)
        private static readonly int[] L9_MUTANT_GROUPS = { 2, 3, 3 };
        private const float L9_MUTANT_WALK = 2.4f;      // one steady pace from the haze to the squad
        private const float L9_MUTANT_HP = 4.5f;        // x L1Dps each
        private const float L9_MID_X = (Level9Temple.ARMY_MIN_X + Level9Temple.ARMY_MAX_X) * 0.5f;   // middle of the red lane
        // the "3" block breaks later (user)
        private const float L9_BLOCK_HP = 13f;          // x L1Dps (was 8)
        // user: like Level 2's zombie woman, now and then one walks down the "+1" lane and holds the tiles back
        private const float L9_WOMAN_FIRST = 8f, L9_WOMAN_EVERY = 16f;
        private const float L9_WOMAN_HP = 5f;           // x L1Dps
        private const float L9_TILE_DRIFT = 1.3f;       // the "+1" column rolls in at this speed (the woman walks with it)
        private const float L9_LATERAL = 0.8f;

        /// <summary>The Jungle Brute while it lives (the guardian and its rockets aim at it).</summary>
        public static L3ZombieBrute Level9Boss { get; private set; }
        public static void ClearLevel9Boss() => Level9Boss = null;

        private IEnumerator Level9JungleRoutine()
        {
            LoadPrefabsIfMissing();
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;
            Level9Boss = null;

            MobControl.Audio.ZombieSoundManager.Instance?.SetGameplayCombatMode(true);
            var hCrowd = HordeCrowd.Ensure();
            hCrowd.Clear();
            hCrowd.EnsureBaked(smallZombiePrefab);
            hCrowd.EnsureBakedRigged("Level9/RedEnemy", 1f);   // the user's Meshy red zombie (chibi stays if it is missing)
            Level9Jungle.ResetRun();

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = L9_LATERAL;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null)
            {
                crowd.ClampMinX = -3.8f; crowd.ClampMaxX = 3.8f; crowd.EntryRushZ = 52f;
                // user: the red army walks down BOTH lanes; it squeezes past the concrete "3" block and fans out again
                crowd.Squeeze = true;
                crowd.BandMin = L9_BAND_MIN; crowd.BandMax = L9_BAND_MAX;
                crowd.SqueezeMinX = L9_SQUEEZE_X;
                crowd.SqueezeFarZ = L9_SQUEEZE_FAR; crowd.SqueezeNearZ = L9_SQUEEZE_NEAR;
                crowd.SqueezeRate = 0.95f;
            }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = J9Course.Build(courseStartZ).transform;
            float dps = L1Dps();

            // ── the arena, laid out before the swipe ──
            Level9Ocean.BuildBridge(course, -16f, L9_BRIDGE_END, L9_OPEN_UNTIL);
            int altarHp = Mathf.Clamp(Mathf.RoundToInt(dps * L9_BLOCK_HP), 320, 10500);
            J9Altar.Build(course, new Vector3(Level9Temple.ALTAR_X, 0f, L9_ALTAR_Z), altarHp, 3.0f, Mathf.Max(6f, dps * 0.4f));

            // right lane: a long "+1" column; after the first stretch red minus tiles are mixed in (step aside!)
            // Each stretch rolls on its own (Level 2's L2Drift), so a zombie woman walking down the lane holds back the
            // stretches behind her until she is shot down. More stretches are added far up the lane as it runs.
            var drifts = new System.Collections.Generic.List<L2Drift>();
            var driftLens = new System.Collections.Generic.List<float>();
            L2ZombieWoman woman = null;
            void AddStretch(float worldZ, float len, bool mixMinus)
            {
                var d = L2Drift.Create(course, worldZ, L9_TILE_DRIFT);
                PowerStripManager.Instance.AddColumn(d.transform, Level9Temple.LANE_X, 0f, len, 1, mixMinus);
                d.enabled = false;           // still during the walk-up (it slides back with the course); woken after it
                drifts.Add(d);
                driftLens.Add(len);
            }
            // world Z where the lane's last thing (a stretch or the woman) ends
            float LaneTail()
            {
                float tail = float.MinValue;
                for (int i = drifts.Count - 1; i >= 0; i--)
                {
                    if (drifts[i] == null) { drifts.RemoveAt(i); driftLens.RemoveAt(i); continue; }
                    tail = Mathf.Max(tail, drifts[i].transform.position.z + driftLens[i]);
                }
                if (woman != null && !woman.IsDead) tail = Mathf.Max(tail, woman.transform.position.z);
                return tail;
            }
            if (PowerStripManager.Instance != null)
            {
                float[] segs = { 6f, 18f, 21f, 36f, 39f, 60f, 63f, 100f };
                for (int i = 0; i < segs.Length; i += 2)
                    AddStretch(courseStartZ + segs[i], segs[i + 1] - segs[i], i > 0);
            }

            // the red army already fills its lane down the bridge (it marches on the swipe)
            if (crowd != null)
                // filled up to ARMY_AHEAD + WALK_DIST: after the walk-up the stream joins on without a gap
                // rows out in the jog-in zone are spaced like the moving stream there (gap x rush): no bunching up
                for (float z = L9_ARMY_FROM; z <= L9_ARMY_AHEAD + L9_WALK_DIST;
                     z += z - L9_WALK_DIST > crowd.EntryRushZ ? L1_ARMY_MIN_GAP * crowd.EntryRushMul : L1_ARMY_MIN_GAP)
                    crowd.SpawnBlock(z, 1, L9_BAND_COLS, L9_BAND_MIN, L9_BAND_MAX, L1_ARMY_MIN_GAP, 0f, ArmyHp(1), false);

            // no intro (like the reference): the squad stands at the near end of the bridge, play starts on the swipe
            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("BREAK THE BLOCK!\n<size=55%>FREE THE MONSTERS</size>");

            // the squad walks up the bridge toward the enemies (the course slides back), then holds
            L1SetRoadSpeed(L9_WALK_SPEED);
            PlayerMobVisualController.HoldStill = false;
            bool walking = true;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            // the army STANDS while the squad walks up (like the ad); it starts marching once the squad stops

            var feed = new ArmyFeed();
            float elapsed = 0f, shown = 0f, brutesT = 0f;
            var mutants = new System.Collections.Generic.List<L3ZombieBrute>();
            int group = 0, mutantsTotal = 0, mutantsDown = 0;
            foreach (int n in L9_MUTANT_GROUPS) mutantsTotal += n;
            float nextGroupAt = L9_BOSS_AT, nextWomanAt = L9_WOMAN_FIRST;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();
                if (!walking) ArmyTick(feed, crowd, dt, L9_ARMY_AHEAD, L9_BAND_MIN, L9_BAND_MAX, L9_ARMY_WALK, L9_ARMY_CAP, L9_BAND_COLS);   // never-breaking red flow

                if (walking)
                {
                    float left = L9_WALK_DIST - (courseStartZ - course.position.z);
                    if (left <= 0.05f)
                    {
                        walking = false;
                        L1SetRoadSpeed(0f);
                        PlayerMobVisualController.HoldStill = true;
                        crowd?.StartMarch(L9_ARMY_WALK);
                        elapsed = Mathf.Min(elapsed, 1f);   // brute / boss timers count from here
                        foreach (var d in drifts) if (d != null) d.enabled = true;   // the "+1" lane starts rolling
                    }
                    else L1SetRoadSpeed(Mathf.Min(L9_WALK_SPEED, Mathf.Max(1.0f, left * 1.4f)));   // eases to a stop
                }

                // tougher: big red zombies (1.5x, more HP) march in with the army, in pairs
                if (crowd != null && elapsed >= L9_BRUTE_FROM && (brutesT -= dt) <= 0f)
                {
                    brutesT = L9_BRUTE_EVERY;
                    int bHp = ArmyHp(6);
                    crowd.SpawnBrute(new Vector3(L9_BAND_MIN + 0.5f, 0f, Level2Arena.LeaderZ + L9_ARMY_AHEAD), L9_ARMY_WALK, bHp);
                    crowd.SpawnBrute(new Vector3(L9_BAND_MAX - 0.5f, 0f, Level2Arena.LeaderZ + L9_ARMY_AHEAD + 0.8f), L9_ARMY_WALK, bHp);
                }

                if (!walking)
                {
                    // ── green mutants: 2-3 at a time down the MIDDLE lane, one steady pace, group after group ──
                    int alive = 0;
                    L3ZombieBrute nearest = null;
                    for (int i = mutants.Count - 1; i >= 0; i--)
                    {
                        var m = mutants[i];
                        if (m == null || m.IsDead) { mutants.RemoveAt(i); mutantsDown++; continue; }
                        alive++;
                        if (nearest == null || m.transform.position.z < nearest.transform.position.z) nearest = m;
                    }
                    Level9Boss = nearest;   // the freed monsters charge the nearest one
                    if (group < L9_MUTANT_GROUPS.Length && (elapsed >= nextGroupAt || (alive == 0 && group > 0 && elapsed >= nextGroupAt - L9_MUTANT_EVERY * 0.6f)))
                    {
                        int n = L9_MUTANT_GROUPS[group++];
                        nextGroupAt = elapsed + L9_MUTANT_EVERY;
                        int hpEach = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * L9_MUTANT_HP), 250, 6000);
                        L3ZombieBrute.ModelFolder = "Level9/BossMutantGreen";   // the user's Meshy mutant (reset in Level9Jungle.ResetRun)
                        for (int k = 0; k < n; k++)
                        {
                            float side = n == 1 ? 0f : Mathf.Lerp(-1.25f, 1.25f, k / (float)(n - 1));
                            // spawned deep in the haze, a little staggered, the middle one leading
                            var m = L3ZombieBrute.Spawn(course, new Vector3(L9_MID_X + side, 0f,
                                Level2Arena.LeaderZ + 80f + Mathf.Abs(side) * 1.2f), hpEach, L9_MUTANT_WALK, 3.4f);
                            m.FarSpeedMul = 1f;               // the same pace all the way (user)
                            m.SpotOffset = new Vector2(side * 1.3f, Mathf.Abs(side) * 0.6f);
                            m.MinSpotX = -3.0f; m.MaxSpotX = 3.0f;
                            m.FinalBoss = false;
                            mutants.Add(m);
                        }
                        ui?.ShowMultiplierPop(n + " MUTANTS!");
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                    }
                    if (group >= L9_MUTANT_GROUPS.Length && mutants.Count == 0) break;   // every group down = cleared

                    // ── "+1" lane: a zombie woman now and then; she walks with the tiles and holds back the ones behind ──
                    float tail = LaneTail();
                    if (PowerStripManager.Instance != null && elapsed >= nextWomanAt && (woman == null || woman.IsDead))
                    {
                        float wz = Mathf.Max(Level2Arena.LeaderZ + 76f, tail + 9f);
                        if (wz < Level2Arena.LeaderZ + 96f)
                        {
                            int whp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * L9_WOMAN_HP), 200, 6000);
                            woman = L2ZombieWoman.Spawn(course, new Vector3(Level9Temple.LANE_X - 0.15f, 0f, wz), whp, L9_TILE_DRIFT,
                                                        HeroHeight() * 2.5f, Vector2.zero);
                            nextWomanAt = elapsed + L9_WOMAN_EVERY;
                            tail = wz;
                        }
                    }
                    // keep the lane fed: a new stretch far up it whenever the last one has rolled in
                    if (PowerStripManager.Instance != null && tail < Level2Arena.LeaderZ + 70f)
                    {
                        float len = Random.Range(10f, 18f);
                        AddStretch(Mathf.Max(Level2Arena.LeaderZ + 72f, tail + 3f), len, true);
                        drifts[drifts.Count - 1].enabled = true;
                    }
                }

                float killed = mutantsDown / (float)Mathf.Max(1, mutantsTotal);
                shown = Mathf.Max(shown, group == 0 ? 0.2f * Mathf.Clamp01(elapsed / L9_BOSS_AT) : 0.2f + 0.78f * killed);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING ──
            Level9Boss = null;
            J9Rocket.ClearAll();
            yield return L6SweepHorde(crowd, 0.8f);
            ui?.ShowMultiplierPop("OCEAN BRIDGE CLEARED!");
            yield return L5HoldFor(1.4f);
            L1SetRoadSpeed(0f);
            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = false;
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = 1f;
            if (!isSpawningActive || !Level2Arena.Running) yield break;

            ui?.UpdateWaveProgress(1f);
            if (leader != null) leader.enabled = false;
            yield return new WaitForSeconds(0.6f);
            ui?.TriggerVictory();
        }

        /// <summary>
        /// The chopper comes in over the trees (they shake: the horde is in there); a vine lashes out of the left
        /// tree, grabs the skid and yanks the chopper down and sideways; the squad jumps out (Level 4's drop); the vine
        /// snaps as the chopper pulls away.
        /// </summary>
        private IEnumerator L9VineIntro(L3Helicopter heli, PlayerRunnerController leader, Transform[] trees)
        {
            if (leader == null || heli == null) { Level4Graveyard.RestoreSquad(); yield break; }
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            var cam = Camera.main != null ? Camera.main.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            var baseRot = new Quaternion[trees.Length];
            for (int i = 0; i < trees.Length; i++) if (trees[i] != null) baseRot[i] = trees[i].localRotation;

            void ShakeTrees(float amp, float time)
            {
                for (int i = 0; i < trees.Length; i++)
                {
                    var tr = trees[i];
                    if (tr == null) continue;
                    float w = Mathf.Sin(time * (13f + i * 2.3f) + i) * amp;
                    tr.localRotation = baseRot[i] * Quaternion.Euler(w * 3.2f, 0f, w * 4.2f);
                    if (amp > 0.3f && (Time.frameCount + i * 3) % 9 == 0)
                        L5Fx.Grains(tr.position + new Vector3(0f, 6.8f * tr.localScale.y, 0f), 3, 2f, J9Art.LeafBit, 0.12f);
                }
            }

            // 1. fly-in: the trees start to shake as it comes close (groans from inside)
            float t = 0f;
            bool groaned = false;
            while (isSpawningActive && !heli.Arrived && t < 6f)
            {
                L1SetRoadSpeed(0f);
                if (!L1Paused()) t += Time.deltaTime;
                ShakeTrees(Mathf.Clamp01(t / 2.4f) * 0.9f, t);
                if (!groaned && t > 1f) { groaned = true; sm?.PlayZombieGroan(); }
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // 2. the vine lashes out of the left tree and grabs the skid
            Transform anchorTree = trees[0];
            Vector3 anchor = anchorTree != null ? anchorTree.position + new Vector3(0.7f, 6.4f * anchorTree.localScale.y, 0f) : new Vector3(-5f, 6.5f, heli.transform.position.z);
            var vine = J9Vine.Spawn(anchorTree, anchor, () => heli != null ? heli.RopeTopWorld + Vector3.down * 0.6f : anchor);
            sm?.PlayRoar(anchor, 0.5f);
            float w8 = 0f;
            while (isSpawningActive && vine != null && vine.State == J9Vine.Phase.Lash && w8 < 1f)
            {
                if (!L1Paused()) { w8 += Time.deltaTime; t += Time.deltaTime; }
                ShakeTrees(0.9f, t);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // 3. YANK: the chopper is dragged down and tilts toward the tree
            cam?.TriggerShake(0.35f);
            sm?.PlayLand(0.9f);
            Vector3 drag = new Vector3(-1.0f, -1.5f, 0f);
            for (float k = 0f; k < 0.75f && isSpawningActive;)
            {
                if (!L1Paused()) { k += Time.deltaTime; t += Time.deltaTime; }
                float e = 1f - (1f - Mathf.Clamp01(k / 0.45f)) * (1f - Mathf.Clamp01(k / 0.45f));
                Vector3 jitter = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * 0.08f * (1f - k / 0.75f);
                heli.Nudge = drag * e + jitter;
                heli.NudgeRoll = 18f * e + Mathf.Sin(k * 40f) * 3f * (1f - k / 0.75f);
                ShakeTrees(0.9f - 0.6f * e, t);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // 4. the squad jumps out while it's held down; the vine snaps as it pulls away
            StartCoroutine(L9VineRelease(heli, vine));
            yield return L4GHeliDrop(heli, leader);
            for (int i = 0; i < trees.Length; i++) if (trees[i] != null) trees[i].localRotation = baseRot[i];
            if (!isSpawningActive) yield break;
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("LOST JUNGLE CITY\n<size=55%>WORLD 2</size>");
        }

        /// <summary>Waits until the chopper leaves, snaps the vine and lets the chopper level out.</summary>
        private IEnumerator L9VineRelease(L3Helicopter heli, J9Vine vine)
        {
            while (heli != null && heli.State != L3Helicopter.Phase.Leave) yield return null;
            if (heli == null) yield break;
            // it strains against the vine for a moment, then the vine gives
            Vector3 n0 = heli.Nudge;
            float r0 = heli.NudgeRoll;
            for (float k = 0f; k < 0.35f && heli != null; k += Time.deltaTime)
            {
                heli.Nudge = n0 + new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * 0.12f;
                yield return null;
            }
            if (vine != null) vine.Snap();
            MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.6f);
            for (float k = 0f; k < 0.8f && heli != null; k += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0f, 1f, k / 0.8f);
                heli.Nudge = Vector3.Lerp(n0, Vector3.zero, e);
                heli.NudgeRoll = Mathf.Lerp(r0, -6f, e);
                yield return null;
            }
        }
    }
}
