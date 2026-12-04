using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 7 "FROZEN LAKE" (content level 8). Art + hazards: Level7Lake.cs, monsters: Level7Monsters.cs.
    ///   ACT 1  run over the lake (0 → 110 m): gates, thin ice, wolf packs, freeze crystals, frozen soldiers.
    ///   ACT 2  shipwreck hold: horde + wolves, then two yetis.
    ///   ACT 3  the ICE BEHEMOTH and its two small dragons. No fire gate anywhere in this level.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L7_RUN_SPEED = 4.4f;
        private const float L7_ARENA_Z = 110f;         // course distance of the hold line
        private const float L7_SHIP = 34f;             // the wreck, ahead of the hold line
        private const float L7_WALK = L1_CROWD_WALK;   // Level 1 army pace (user: same non-stop pressure as Level 1; was 2.3)
        private const float L7_GAP = 0.6f;
        private const float L7_HORDE_HALF = 1.5f;
        private const float L7_LANE_X = 2.45f;
        private const float L7_HORDE_TIME = 10f;       // horde pours out, then the yetis arrive
        private const float L7_FAR = 56f;              // the far end of the road: where the red column walks in
        private const float L7_ROW_GAP = L1_ARMY_MIN_GAP;   // Level 1 army rows (was 0.75)
        private const int L7_COLUMN_MAX = ARMY_ALIVE_CAP;   // red zombies alive at once (phone budget; was 230)

        /// <summary>One row of the red column. Weak one by one, dangerous by number.</summary>
        private void L7Row(HordeCrowd crowd, float aheadOffset, float walk)
        {
            if (crowd == null || crowd.AliveCount >= L7_COLUMN_MAX) return;
            int hp = Mathf.Max(Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.03f), 1, 6), ArmyHp(1));
            crowd.SpawnBlock(aheadOffset, 1, 5, -L7_HORDE_HALF, L7_HORDE_HALF, L7_ROW_GAP, walk, hp, false);
            Level2Arena.ArmyMarching = true;
        }

        /// <summary>Feeds the column: every time it has walked one row's length, a new row steps in at the far end,
        /// so it never has a hole (Level 1 army: never thins out).</summary>
        private void L7Stream(HordeCrowd crowd, ref float walked, float dt)
        {
            walked += L7_WALK * dt;
            float gap = L7_ROW_GAP;
            if (walked < gap) return;
            walked = 0f;
            L7Row(crowd, L7_FAR, L7_WALK);
        }

        // ── THE JUNCTION (final scene): small zombies down the left road, big ones down the middle ──
        private const float L7J_FAR = 56f;              // where the roads' columns start (distance up the road)
        private const float L7J_BIG_GAP = 2.0f;         // metres between pairs of big zombies

        /// <summary>Three small red zombies abreast on the LEFT road, <paramref name="d"/> metres up it.</summary>
        private void L7LeftRow(HordeCrowd crowd, Transform junction, float d, float walk)
        {
            if (crowd == null || junction == null || crowd.AliveCount >= L7_COLUMN_MAX) return;
            int hp = Mathf.Max(Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.03f), 1, 6), ArmyHp(1));
            float j = junction.position.z, bend = j + L7Junction.STRAIGHT;
            float x0 = L7Junction.X0[L7Junction.LEFT];
            for (int c = -1; c <= 1; c++)
                crowd.SpawnOnRoad(j + d + Random.Range(-0.06f, 0.06f), x0 + c * 0.55f + Random.Range(-0.05f, 0.05f), L7Junction.SLOPE[L7Junction.LEFT], bend, walk, hp, false);
            Level2Arena.ArmyMarching = true;
        }

        /// <summary>Two BIG zombies side by side on the MIDDLE road.</summary>
        private void L7MidPair(HordeCrowd crowd, Transform junction, float d, float walk)
        {
            if (crowd == null || junction == null || crowd.AliveCount >= L7_COLUMN_MAX) return;
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.22f), 8, 55);
            float j = junction.position.z;
            for (int c = -1; c <= 1; c += 2)
                crowd.SpawnOnRoad(j + d, c * 0.42f, 0f, j, walk * 0.85f, hp, true);
            Level2Arena.ArmyMarching = true;
        }

        /// <summary>Keeps both zombie roads fed from their far ends, non-stop like Level 1's army.</summary>
        private void L7JunctionStream(HordeCrowd crowd, Transform junction, ref float walkedL, ref float walkedM, float dt)
        {
            const float thin = 1f;   // never thins out, like Level 1's army
            walkedL += L7_WALK * dt;
            if (walkedL >= L7_ROW_GAP * thin) { walkedL = 0f; L7LeftRow(crowd, junction, L7J_FAR, L7_WALK); }
            walkedM += L7_WALK * 0.85f * dt;
            if (walkedM >= L7J_BIG_GAP * thin) { walkedM = 0f; L7MidPair(crowd, junction, L7J_FAR, L7_WALK); }
        }

        private IEnumerator Level7LakeRoutine()
        {
            LoadPrefabsIfMissing();
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;

            MobControl.Audio.ZombieSoundManager.Instance?.SetGameplayCombatMode(true);
            var hCrowd = HordeCrowd.Ensure();
            hCrowd.Clear();
            hCrowd.EnsureBaked(smallZombiePrefab);
            HordeCrowd.BruteFrost = true;               // the big zombies (middle road) are white frost zombies here
            Level7Lake.ResetRun();
            ZombieRunnerUIManager.IntroPlaying = true;   // the boss teaser + submarine intro plays first: hold the swipe

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level7Lake.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -2.5f; crowd.ClampMaxX = 2.5f; crowd.EntryRushZ = 200f; }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = L7Course.Build(courseStartZ).transform;
            float dps = L1Dps();
            int iceHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.9f), 8, 55);
            int crystalHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.55f), 6, 35);
            int wolfHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.28f), 3, 20);

            // ── ACT 1: across the lake ──
            L2MathGatePair.Build(course, 8f, L2GateOp.Mul, 2, L2GateOp.Add, 12);
            L7ThinIce.Build(course, new Vector3(-1.6f, 0f, 20f), 1.25f);
            L6FrozenSoldier.Spawn(course, new Vector3(1.8f, 0f, 23f), iceHp, 8);
            L2MathGatePair.Build(course, 30f, L2GateOp.Add, 20, L2GateOp.Gun, 1);
            L7FreezeCrystal.Spawn(course, new Vector3(0f, 0f, 44f), crystalHp);
            L5SpawnBlock(crowd, 45f, 4, 6, L7_GAP, 0.6f, true, -2.2f, 2.2f);            // packed around the crystal
            L7ThinIce.Build(course, new Vector3(1.7f, 0f, 55f), 1.2f);
            L7ThinIce.Build(course, new Vector3(-0.5f, 0f, 61f), 1.2f);
            L2MathGatePair.Build(course, 68f, L2GateOp.Sub, 12, L2GateOp.Mul, 2);
            L6FrozenSoldier.Spawn(course, new Vector3(-1.8f, 0f, 75f), iceHp, 10);
            L7ThinIce.Build(course, new Vector3(-2.0f, 0f, 83f), 1.15f);
            L7ThinIce.Build(course, new Vector3(2.0f, 0f, 83f), 1.15f);                  // through the middle
            L7FreezeCrystal.Spawn(course, new Vector3(1.6f, 0f, 91f), crystalHp);
            L2MathGatePair.Build(course, 98f, L2GateOp.Add, 30, L2GateOp.Sub, 15);
            L6FrozenSoldier.Spawn(course, new Vector3(0f, 0f, 104f), iceHp, 12);

            // ── ACT 2 set: THE JUNCTION (user): three roads join at the hold line.
            //    left = small zombies, middle = big zombies, right = "+1" tiles + powers behind a DRUM ──
            Transform junction = L7Junction.Build(course, L7_ARENA_Z);
            int arenaIceHp = Mathf.Clamp(Mathf.RoundToInt(dps * 1.3f), 12, 75);
            var rightRoad = new System.Collections.Generic.List<L7PathDrift>();
            Transform drumHolder = new GameObject("L7_Drum").transform;
            drumHolder.SetParent(course, false);
            L7PathDrift.Place(drumHolder, L7Junction.RIGHT, 2.8f, L7_ARENA_Z, 0f, false);
            var drum = Level1Barrel.Build(drumHolder, Vector3.zero, Mathf.Max(40, L2BarrelBullets()), 3, false, false, 1.8f, false);
            int[] powerVals = { 1, 1, 2, 1, 1, 3, 1, 1, 2, 1, 20, 1, 1, 2, 1, 30 };
            for (int i = 0; i < powerVals.Length; i++)
            {
                Transform h = new GameObject("L7_PowerTile").transform;
                h.SetParent(course, false);
                rightRoad.Add(L7PathDrift.Place(h, L7Junction.RIGHT, 4.6f + i * 1.6f, L7_ARENA_Z, 1.5f, false));
                PowerStripManager.Instance?.AddTile(h, Vector3.zero, powerVals[i]);
            }
            for (int i = 0; i < 2; i++)
            {
                // powers: frozen comrades further up the right road
                Transform h = new GameObject("L7_PowerSoldier").transform;
                h.SetParent(course, false);
                rightRoad.Add(L7PathDrift.Place(h, L7Junction.RIGHT, 31f + i * 6f, L7_ARENA_Z, 1.5f, false));
                L6FrozenSoldier.Spawn(h, Vector3.zero, arenaIceHp, 15);
            }
            bool rightOpen = false;
            void RightRoadTick()
            {
                // (a broken drum destroys itself: null counts as broken — that bug kept the tiles from ever moving)
                if (rightOpen || (drum != null && !drum.IsBroken)) return;
                rightOpen = true;
                for (int i = 0; i < rightRoad.Count; i++) if (rightRoad[i] != null) rightRoad[i].armed = true;
                ui?.ShowMultiplierPop("POWER ROAD OPEN!");
            }

            // ── INTRO: dragons fly over, the Behemoth roars far away ──
            yield return L7BossTeaser(leader);
            if (!isSpawningActive) yield break;

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("CROSS THE LAKE!");   // (the title showed in the intro)
            L1SetRoadSpeed(L7_RUN_SPEED);
            float shown = 0f;
            bool wolves1 = false, wolves2 = false, wolves3 = false, hintCrystal = false, hordeParked = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;

                if (!wolves1 && traveled >= 22f) { wolves1 = true; L7Wolf.Pack(3, 22f, wolfHp, 3.8f); ui?.ShowMultiplierPop("SNOW WOLVES!\n<size=55%>SHOOT THEM</size>"); }
                if (!hintCrystal && traveled >= 33f) { hintCrystal = true; ui?.ShowMultiplierPop("SHOOT THE CRYSTAL!"); }
                if (!wolves2 && traveled >= 60f) { wolves2 = true; L7Wolf.Pack(4, 22f, wolfHp, 4f); }
                if (!wolves3 && traveled >= 88f) { wolves3 = true; L7Wolf.Pack(5, 22f, wolfHp, 4.2f); ui?.ShowMultiplierPop("THE PACK!"); }
                if (!hordeParked && traveled >= 62f && crowd != null)
                {
                    hordeParked = true;
                    // already standing on their roads: small ones on the left, big ones in the middle
                    for (float d = 12f; d <= L7J_FAR; d += L7_ROW_GAP) L7LeftRow(crowd, junction, d, 0f);
                    for (float d = 15f; d <= L7J_FAR; d += L7J_BIG_GAP) L7MidPair(crowd, junction, d, 0f);
                }

                float left = L7_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.35f * Mathf.Clamp01(traveled / L7_ARENA_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L7_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 2: THE SHIPWRECK — hold the line, then the yetis ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level7Lake.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            ui?.ShowMultiplierPop("THREE ROADS\n<size=55%>HOLD THE LINE!</size>");
            crowd?.StartMarch(L7_WALK);
            bool drumHint = false;

            Transform arena = new GameObject("L7_Arena").transform;
            arena.SetParent(course, false);
            arena.localPosition = new Vector3(0f, 0f, L7_ARENA_Z);
            // one crystal drifts down the middle of the first wave
            Transform crystalHolder = new GameObject("L7_CrystalDrift").transform;
            crystalHolder.SetParent(arena, false);
            L7FreezeCrystal.Spawn(crystalHolder, new Vector3(0f, 0f, 24f), arenaIceHp);
            L5Drift.Attach(crystalHolder, 2.3f, true);

            float elapsed = 0f, walkedL = 0f, walkedM = 0f;
            bool pack = false, yetis = false;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();

                L7JunctionStream(crowd, junction, ref walkedL, ref walkedM, dt);
                RightRoadTick();
                if (!drumHint && elapsed >= 3.5f && !rightOpen) { drumHint = true; ui?.ShowMultiplierPop("SHOOT THE DRUM!\n<size=55%>POWER ROAD →</size>"); }
                if (!pack && elapsed >= 6f) { pack = true; L7Wolf.Pack(4, 22f, wolfHp, 4.6f); }
                if (!yetis && elapsed >= L7_HORDE_TIME + 2f)
                {
                    yetis = true;
                    int yetiHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 6.5f), 400, 5500);
                    float lz = Level2Arena.LeaderZ;
                    // they come down the middle road with the big ones
                    L7Yeti.Spawn(arena, new Vector3(-0.5f, 0f, lz + 22f), yetiHp, 1.15f, 2.5f);
                    L7Yeti.Spawn(arena, new Vector3(0.5f, 0f, lz + 28f), yetiHp, 1.15f, 5f);
                    L7Yeti.Spawn(arena, new Vector3(0f, 0f, lz + 34f), yetiHp, 1.15f, 7f);   // tougher: a third one
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                    Level6Frost.Shake(0.35f);
                    ui?.ShowMultiplierPop("YETIS!");
                    if (crowd != null) { crowd.ClampMinX = -2.4f; crowd.ClampMaxX = 2.4f; }
                }

                shown = Mathf.Max(shown, 0.35f + 0.33f * Mathf.Clamp01(elapsed / (L7_HORDE_TIME + 16f)));
                ui?.UpdateWaveProgress(shown);

                if (yetis && L7Yeti.AliveCount == 0) break;
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ACT 3: THE ICE BEHEMOTH ──
            if (crowd != null) { crowd.ClampMinX = -2.4f; crowd.ClampMaxX = 2.4f; }
            ui?.ShowMultiplierPop("SOMETHING IS COMING...");
            for (int i = 0; i < 4 && isSpawningActive; i++)
            {
                Level6Frost.Shake(0.12f + 0.08f * i);
                yield return L5HoldFor(0.45f);
            }
            if (!isSpawningActive) yield break;

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 24f), 2000, 22000)   /* tougher (was *16) */;
            int whelpHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 1.3f), 20, 800);
            // user: it walks in from the very far end of the road
            var beast = L7Behemoth.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + L7J_FAR - 2f), bossHp, wolfHp, whelpHp, true);
            ui?.ShowMultiplierPop("BOSS\n<size=55%>ICE BEHEMOTH</size>");

            float rescueT = 6f, crystalT = 11f;
            while (L7Behemoth.BossAlive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                L1UpdateMercy();

                L7JunctionStream(crowd, junction, ref walkedL, ref walkedM, dt);
                RightRoadTick();

                // powers keep coming down the right road: a frozen comrade now and then
                rescueT -= dt;
                if (rescueT <= 0f)
                {
                    rescueT = 8.5f;
                    var holder = new GameObject("L7_RescueDrift").transform;
                    holder.SetParent(course, false);
                    L7PathDrift.Place(holder, L7Junction.RIGHT, 24f, L7_ARENA_Z, 1.7f, true);
                    L6FrozenSoldier.Spawn(holder, Vector3.zero, arenaIceHp, 10);
                }

                // a freeze crystal now and then down the left road: clears wolves and dragons, bites the beast
                crystalT -= dt;
                if (crystalT <= 0f)
                {
                    crystalT = 15f;
                    var holder = new GameObject("L7_CrystalDrift").transform;
                    holder.SetParent(course, false);
                    L7PathDrift.Place(holder, L7Junction.LEFT, 20f, L7_ARENA_Z, 1.9f, true);
                    L7FreezeCrystal.Spawn(holder, Vector3.zero, arenaIceHp);
                }

                shown = Mathf.Max(shown, 0.7f + 0.25f * (beast != null ? 1f - beast.HpRatio : 1f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING ──
            ui?.ShowMultiplierPop("ICE BEHEMOTH SLAIN!");
            L6IceFall.ClearAll();
            L7FrostBreath.ClearAll();
            L6Snowball.ClearAll();
            L7Wolf.ClearAll();
            L6SpikeWave.ClearAll();
            yield return L6SweepHorde(crowd, 0.8f);
            L6Snowfall.Clearing();
            yield return L5HoldFor(3.2f);
            ui?.ShowMultiplierPop("THE LAKE IS SAFE!");
            yield return L5HoldFor(0.9f);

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
    }
}
