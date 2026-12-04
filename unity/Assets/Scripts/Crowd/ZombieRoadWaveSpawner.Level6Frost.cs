using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 6 "FROZEN PASS" (content level 7), on the Level 7 frozen-lake ice road. Art + hazards live in Level6Frost.cs / Level6Giant.cs.
    ///   ACT 1  ice run (0 → 105 m): gates, snowballs, slippery ice, frozen
    ///          soldiers.
    ///   ACT 2  frozen gate hold: parked horde marches out of the ice arch, "+1" lane left, rescue lane right,
    ///          snowballs that roll through the horde.
    ///   ACT 3  the FROST GIANT. It shatters → the snow stops → victory.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L6_RUN_SPEED = 4.4f;
        private const float L6_ARENA_Z = 105f;         // course distance of the hold line
        private const float L6_ARCH = 34f;             // the ice arch, ahead of the hold line
        private const float L6_WALK = 2.3f;
        private const float L6_GAP = 0.6f;
        private const float L6_HORDE_HALF = 1.5f;
        private const float L6_LANE_X = 2.45f;
        private const float L6_HOLD_DURATION = 18f;     // user: stronger horde (was 14 s, 5 wide)
        private const int L6_HORDE_COLS = 6;

        private IEnumerator Level6FrostRoutine()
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
            Level6Frost.ResetRun();
            ZombieRunnerUIManager.IntroPlaying = true;   // the jet ski cinematic plays first: hold the swipe prompt

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level6Frost.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -2.5f; crowd.ClampMaxX = 2.5f; }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = L6Course.Build(courseStartZ).transform;
            float dps = L1Dps();
            int iceHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.9f), 8, 55);
            int ballHp = Mathf.Clamp(Mathf.RoundToInt(dps * 1.2f), 10, 75);

            // ── ACT 1: the snow run ──
            L2MathGatePair.Build(course, 8f, L2GateOp.Add, 10, L2GateOp.Mul, 2);
            L5SpawnBlock(crowd, 15f, 2, 5, L6_GAP, 0.7f, false, -1.6f, 1.6f);
            L6Snowball.Spawn(course, new Vector3(0f, 0f, 23f), ballHp, 1.8f, false);
            L6FrozenSoldier.Spawn(course, new Vector3(1.8f, 0f, 25f), iceHp, 8);
            L2MathGatePair.Build(course, 31f, L2GateOp.Gun, 1, L2GateOp.Sub, 8);
            L6IcePatch.Build(course, new Vector3(-1.2f, 0f, 38f), 3.2f, 6f, 2.4f);     // throws you right
            L6FrozenSoldier.Spawn(course, new Vector3(-1.8f, 0f, 46f), iceHp, 10);
            L5SpawnBlock(crowd, 53f, 3, 6, L6_GAP, 0.8f, true, -2.2f, 2.2f);
            L6FrozenSoldier.Spawn(course, new Vector3(1.8f, 0f, 58f), iceHp, 10);
            L2MathGatePair.Build(course, 63f, L2GateOp.Mul, 2, L2GateOp.Add, 25);
            L6Snowball.Spawn(course, new Vector3(-1.7f, 0f, 71f), ballHp, 2.2f, false);
            L6Snowball.Spawn(course, new Vector3(1.7f, 0f, 76f), ballHp, 2.2f, false);
            L6FrozenSoldier.Spawn(course, new Vector3(0f, 0f, 83f), iceHp, 12);
            L6IcePatch.Build(course, new Vector3(1.2f, 0f, 89f), 3.2f, 5f, -2.4f);
            L2MathGatePair.Build(course, 95f, L2GateOp.Add, 30, L2GateOp.Sub, 15);
            L6FrozenSoldier.Spawn(course, new Vector3(1.8f, 0f, 100f), iceHp, 12);

            // ── ACT 2 set: the ice arch, "+1" lane, rescue lane (they ride in with the road) ──
            L6Pass.Build(course, L6_ARENA_Z, L6_ARCH);
            Transform power = new GameObject("L6_Power").transform;
            power.SetParent(course, false);
            if (PowerStripManager.Instance != null)
                PowerStripManager.Instance.AddColumn(power, -L6_LANE_X, L6_ARENA_Z + 2.4f, L6_ARENA_Z + 19f, 1, true);   // user: several red minus tiles in the "+1" lane
            L5Drift powerDrift = L5Drift.Attach(power, 1.3f, false);
            Transform bonus = new GameObject("L6_Bonus").transform;
            bonus.SetParent(course, false);
            int arenaIceHp = Mathf.Clamp(Mathf.RoundToInt(dps * 1.3f), 12, 75);
            L6FrozenSoldier.Spawn(bonus, new Vector3(L6_LANE_X, 0f, L6_ARENA_Z + 8f), arenaIceHp, 15);
            if (PowerStripManager.Instance != null)
            {
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L6_LANE_X, 0f, L6_ARENA_Z + 12.5f), 20);
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L6_LANE_X, 0f, L6_ARENA_Z + 22f), 30);
            }
            L6FrozenSoldier.Spawn(bonus, new Vector3(L6_LANE_X, 0f, L6_ARENA_Z + 17f), arenaIceHp, 15);
            L5Drift bonusDrift = L5Drift.Attach(bonus, 1.6f, false);

            // ── INTRO: the squad races in on snowmobiles, flips off at the ramp; the sleds crash into the banks ──
            int squadN = 1;
            float rear = 0f;
            if (leader != null) foreach (var a in leader.SquadAllies) if (a != null) { squadN++; rear = Mathf.Min(rear, a.transform.position.z - courseStartZ); }
            l6LipOffset = Mathf.Min(L6I_RAMP_LIP, rear - 1.2f);
            Vector3[] sledCrash = L6PlaceSledSet(course, courseStartZ, Mathf.Clamp(Mathf.CeilToInt(squadN / 2f), 1, 4));
            yield return L6SnowmobileDrop(leader, sledCrash, course);
            if (!isSpawningActive) yield break;

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("AVALANCHE!\n<size=55%>RUN!</size>");   // (the title showed in the intro)
            L1SetRoadSpeed(L6_RUN_SPEED);
            L6Avalanche.Begin();                     // the crash set it off: it rolls in from behind
            Level6Frost.Shake(0.35f);
            float shown = 0f;
            bool hintIce = false, hordeParked = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;

                if (!hintIce && traveled >= 16f)
                {
                    hintIce = true;
                    ui?.ShowMultiplierPop("SHOOT THE ICE!\n<size=55%>SAVE YOUR SOLDIERS</size>");
                }
                if (!hordeParked && traveled >= 55f && crowd != null)
                {
                    hordeParked = true;
                    float arenaAhead = L6_ARENA_Z - traveled;
                    int row = 0;
                    for (float z = 12f; z <= 30f; z += L6_GAP, row++)
                        L5SpawnBlock(crowd, arenaAhead + z, 1, L6_HORDE_COLS, L6_GAP, 0f, row % 5 == 4, -L6_HORDE_HALF, L6_HORDE_HALF);
                }

                float left = L6_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.35f * Mathf.Clamp01(traveled / L6_ARENA_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L6_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 2: THE FROZEN GATE — hold the line ──
            L1SetRoadSpeed(0f);
            L6Avalanche.Retreat();                   // safe at the pass: the snow wall falls away behind
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level6Frost.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            powerDrift.armed = true;
            bonusDrift.armed = true;
            if (crowd != null) { crowd.ClampMinX = -L6_HORDE_HALF - 0.2f; crowd.ClampMaxX = L6_HORDE_HALF + 0.2f; }
            ui?.ShowMultiplierPop("THE FROZEN GATE\n<size=55%>HOLD THE LINE!</size>");
            crowd?.StartMarch(L6_WALK);

            Transform arena = new GameObject("L6_Arena").transform;
            arena.SetParent(course, false);
            arena.localPosition = new Vector3(0f, 0f, L6_ARENA_Z);

            float elapsed = 0f, acc = 0f;
            int rows = 0;
            bool ball1 = false, ball2 = false;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();

                if (elapsed < L6_HOLD_DURATION)
                {
                    acc += L6_WALK * dt;
                    if (acc >= L6_GAP)
                    {
                        acc = 0f;
                        rows++;
                        L5SpawnBlock(crowd, L6_ARCH + 1f, 1, L6_HORDE_COLS, L6_GAP, L6_WALK, rows % 4 == 0, -L6_HORDE_HALF, L6_HORDE_HALF);
                    }
                    // snowballs plough down through the horde — then the squad has to shoot or dodge them
                    if (!ball1 && elapsed >= 4f) { ball1 = true; L6Snowball.Spawn(arena, new Vector3(-0.9f, 0f, 26f), arenaIceHp, 3.6f, true); }
                    if (!ball2 && elapsed >= 9.5f) { ball2 = true; L6Snowball.Spawn(arena, new Vector3(0.9f, 0f, 26f), arenaIceHp, 4f, true); }
                }

                shown = Mathf.Max(shown, 0.35f + 0.33f * Mathf.Clamp01(elapsed / L6_HOLD_DURATION));
                ui?.UpdateWaveProgress(shown);

                int alive = crowd != null ? crowd.AliveCount : 0;
                if (elapsed >= L6_HOLD_DURATION) break;   // no clearing pause: the stream goes on with the yetis
                if (elapsed >= L6_HOLD_DURATION + 20f) { yield return L6SweepHorde(crowd, 0.6f); break; }
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ACT 2b: three YETIS stride out of the arch before the boss (user: 3 extra monsters) ──
            {
                ui?.ShowMultiplierPop("3 YETIS!\n<size=55%>TAKE THEM DOWN!</size>");
                MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                Level6Frost.Shake(0.25f);
                int yetiHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 4f), 250, 3600);
                float ylz = Level2Arena.LeaderZ;
                L7Yeti.Spawn(arena, new Vector3(-1.5f, 0f, ylz + 21f), yetiHp, 1.1f, 2.5f);
                L7Yeti.Spawn(arena, new Vector3(0f, 0f, ylz + 25f), yetiHp, 1.1f, 4f);
                L7Yeti.Spawn(arena, new Vector3(1.5f, 0f, ylz + 29f), yetiHp, 1.1f, 5.5f);
                float ye = 0f;
                var yetiFeed = new ArmyFeed();
                while (isSpawningActive && L7Yeti.AliveCount > 0)
                {
                    if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                    ye += Time.deltaTime;
                    L1UpdateMercy();
                    // user: red zombies march in with the yetis — Level 1's non-stop army
                    ArmyTick(yetiFeed, crowd, Time.deltaTime, L6_ARCH - 3f, -L6_HORDE_HALF, L6_HORDE_HALF);
                    shown = Mathf.Max(shown, 0.68f + 0.04f * Mathf.Clamp01(ye / 20f));
                    ui?.UpdateWaveProgress(shown);
                    if (ye > 45f) { L7Yeti.ClearAll(); break; }   // safety: never stall the level
                    yield return null;
                }
                if (!isSpawningActive) yield break;
            }

            // ── ACT 3: THE FROST GIANT ──
            if (crowd != null) { crowd.ClampMinX = -2.4f; crowd.ClampMaxX = 2.4f; }
            ui?.ShowMultiplierPop("SOMETHING HUGE...");
            for (int i = 0; i < 3 && isSpawningActive; i++)
            {
                Level6Frost.Shake(0.15f + 0.08f * i);
                yield return L5HoldFor(0.5f);
            }
            if (!isSpawningActive) yield break;

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 18f), 1300, 14000);
            var giant = L6Giant.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + 19f), bossHp, 1.0f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            ui?.ShowMultiplierPop("BOSS\n<size=55%>FROST GIANT</size>");

            float rescueT = 6f, ballT = 11f;
            var bossFeed = new ArmyFeed();
            int side = 1;
            while (L6Giant.BossAlive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                L1UpdateMercy();

                // user: a steady stream of red zombies marches with the boss (was 2 rows only when < 15 were left)
                ArmyTick(bossFeed, crowd, dt, 30f, -1.8f, 1.8f);   // Level 1's non-stop army

                // reinforcements: a frozen comrade drifts down a side lane now and then
                rescueT -= dt;
                if (rescueT <= 0f)
                {
                    rescueT = 8.5f;
                    side = -side;
                    var holder = new GameObject("L6_RescueDrift").transform;
                    holder.SetParent(arena, true);
                    holder.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + 22f);
                    L6FrozenSoldier.Spawn(holder, new Vector3(side * L6_LANE_X, 0f, 0f), arenaIceHp, 10);
                    L5Drift.Attach(holder, 1.7f, true);
                }

                ballT -= dt;
                if (ballT <= 0f)
                {
                    ballT = Random.Range(10f, 13f);
                    L6Snowball.Spawn(arena, new Vector3(-side * 1.9f, 0f, Level2Arena.LeaderZ + 24f - arena.position.z), arenaIceHp, 4.2f, true);
                }

                shown = Mathf.Max(shown, 0.7f + 0.25f * (giant != null ? 1f - giant.HpRatio : 1f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING: it shatters, the snow stops ──
            ui?.ShowMultiplierPop("FROST GIANT SHATTERED!");
            L6IceFall.ClearAll();
            L6SpikeWave.ClearAll();
            L6Snowball.ClearAll();
            yield return L6SweepHorde(crowd, 0.8f);
            L6Snowfall.Clearing();
            yield return L5HoldFor(1.6f);
            ui?.ShowMultiplierPop("YOU SURVIVED THE PASS!");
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

        /// <summary>Whatever is left of the horde freezes and breaks apart.</summary>
        private IEnumerator L6SweepHorde(HordeCrowd crowd, float dur)
        {
            if (crowd == null || crowd.AliveCount == 0) yield break;
            float e = 0f;
            while (crowd.AliveCount > 0 && e < dur && Level2Arena.Running)
            {
                e += Time.deltaTime;
                Vector3 at = new Vector3(Random.Range(-2.0f, 2.0f), 0.2f, Level2Arena.LeaderZ + Random.Range(4f, 20f));
                if (crowd.KillInRadius(at, 4.5f) > 0) L5Fx.Puff(at, 4, 1.2f, 1.4f, L6Art.SnowPuff, 1.2f);
                yield return null;
            }
            crowd.Clear();
        }
    }
}
