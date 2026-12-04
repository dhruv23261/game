using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 8 — FINAL BOSS "THE OVERLORD" (content level 9). Art/hazards: Level8Citadel.cs, boss: Level8Overlord.cs.
    ///   ACT 1  run to the citadel (0 → 80 m): big gates, drums among the dead, hellhounds.
    ///   ACT 2  champions: the Level 3 brute, then the Level 6 Frost Giant, with the red column walking in.
    ///   ACT 3  the Overlord (two forms).
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L8_RUN_SPEED = 4.5f;
        private const float L8_ARENA_Z = 80f;
        private const float L8_GATE = 42f;             // the citadel gate, ahead of the hold line
        private const float L8_WALK = L1_CROWD_WALK;   // Level 1 army pace (was 2.4)
        private const float L8_FAR = 40f;              // the column walks out of the gate
        private const int L8_COLUMN_MAX = ARMY_ALIVE_CAP;   // was 160
        private const float L8_LANE_X = 2.45f;

        private void L8Row(HordeCrowd crowd, float aheadOffset, float walk)
        {
            if (crowd == null || crowd.AliveCount >= L8_COLUMN_MAX) return;
            int hp = Mathf.Max(Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.018f), 1, 5), ArmyHp(1));
            crowd.SpawnBlock(aheadOffset, 1, 5, -1.5f, 1.5f, L1_ARMY_MIN_GAP, walk, hp, false);
            Level2Arena.ArmyMarching = true;
        }

        private ArmyFeed l8Feed;

        /// <summary>The column out of the citadel gate: Level 1's non-stop army in every fight (user). The old
        /// per-fight gaps (1 / 1.4 / 2.6 m, thinner after losses) are no longer used.</summary>
        private void L8Stream(HordeCrowd crowd, ref float walked, float dt, float gap)
        {
            if (l8Feed == null) l8Feed = new ArmyFeed();
            ArmyTick(l8Feed, crowd, dt, L8_FAR, -1.5f, 1.5f, L8_WALK);
        }

        /// <summary>A "+N" tile drifting down a side lane: the squad's way back after losses.</summary>
        private static void L8Supply(Transform arena, float x, int value)
        {
            if (PowerStripManager.Instance == null) return;
            var holder = new GameObject("L8_Supply").transform;
            holder.SetParent(arena, true);
            holder.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + 20f);
            PowerStripManager.Instance.AddTile(holder, new Vector3(x, 0f, 0f), value);
            L5Drift.Attach(holder, 2.1f, true);
        }

        private IEnumerator Level8FinalRoutine()
        {
            l8Feed = null;
            LoadPrefabsIfMissing();
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;

            MobControl.Audio.ZombieSoundManager.Instance?.SetGameplayCombatMode(true);
            var hCrowd = HordeCrowd.Ensure();
            hCrowd.Clear();
            hCrowd.EnsureBaked(smallZombiePrefab);
            Level8Citadel.ResetRun();
            ZombieRunnerUIManager.IntroPlaying = true;   // the court-of-the-Overlord intro plays first: hold the swipe

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level8Citadel.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -2.5f; crowd.ClampMaxX = 2.5f; crowd.EntryRushZ = 200f; }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = L8Course.Build(courseStartZ).transform;
            float dps = L1Dps();
            int houndHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.28f), 3, 22);

            // ── ACT 1: the road to the citadel ──
            L2MathGatePair.Build(course, 8f, L2GateOp.Mul, 3, L2GateOp.Add, 20);
            L2ExplosiveDrum.Spawn(course, new Vector3(-1.4f, 0f, courseStartZ + 20f), 0f, 3, 3.4f);
            L5SpawnBlock(crowd, 21f, 3, 5, 0.6f, 0.5f, false, -2.3f, 0f);
            L2MathGatePair.Build(course, 32f, L2GateOp.Gun, 1, L2GateOp.Add, 30);
            L2ExplosiveDrum.Spawn(course, new Vector3(1.4f, 0f, courseStartZ + 43f), 0f, 3, 3.4f);
            L5SpawnBlock(crowd, 44f, 3, 5, 0.6f, 0.6f, true, 0f, 2.3f);
            L2MathGatePair.Build(course, 55f, L2GateOp.Mul, 2, L2GateOp.Sub, 20);
            L2MathGatePair.Build(course, 70f, L2GateOp.Gun, 1, L2GateOp.Add, 40);

            // ── the arena: citadel gate, "+1" lane on the left, supply tiles on the right ──
            Level8Citadel.BuildCitadel(course, L8_ARENA_Z, L8_GATE);
            Transform power = new GameObject("L8_Power").transform;
            power.SetParent(course, false);
            if (PowerStripManager.Instance != null)
                PowerStripManager.Instance.AddColumn(power, -L8_LANE_X, L8_ARENA_Z + 2.4f, L8_ARENA_Z + 24f, 1, false);
            L5Drift powerDrift = L5Drift.Attach(power, 1.3f, false);
            Transform bonus = new GameObject("L8_Bonus").transform;
            bonus.SetParent(course, false);
            if (PowerStripManager.Instance != null)
            {
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L8_LANE_X, 0f, L8_ARENA_Z + 9f), 25);
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L8_LANE_X, 0f, L8_ARENA_Z + 18f), 35);
            }
            L5Drift bonusDrift = L5Drift.Attach(bonus, 1.6f, false);

            // ── INTRO (user): at the citadel, the old bosses bow to the Overlord — nothing from the road in the shot ──
            yield return L8CourtIntro(courseStartZ + L8_ARENA_Z + L8_GATE, new[] { power.gameObject, bonus.gameObject });
            if (!isSpawningActive) yield break;

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("THE OVERLORD AWAITS!");   // (the title showed in the intro)
            L1SetRoadSpeed(L8_RUN_SPEED);
            float shown = 0f;
            bool hounds1 = false, hounds2 = false, parked = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;
                if (!hounds1 && traveled >= 24f) { hounds1 = true; L7Wolf.Pack(3, 22f, houndHp, 4f); ui?.ShowMultiplierPop("HELLHOUNDS!"); }
                if (!hounds2 && traveled >= 57f) { hounds2 = true; L7Wolf.Pack(4, 22f, houndHp, 4.4f); }
                if (!parked && traveled >= 45f && crowd != null)
                {
                    parked = true;
                    float arenaAhead = L8_ARENA_Z - traveled;
                    for (float z = 13f; z <= L8_FAR; z += L1_ARMY_MIN_GAP) L8Row(crowd, arenaAhead + z, 0f);
                }
                float left = L8_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.2f * Mathf.Clamp01(traveled / L8_ARENA_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L8_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 2: HIS CHAMPIONS ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level8Citadel.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            powerDrift.armed = true;
            bonusDrift.armed = true;
            if (crowd != null) { crowd.ClampMinX = -2.3f; crowd.ClampMaxX = 2.3f; }
            crowd?.StartMarch(L8_WALK);

            Transform arena = new GameObject("L8_Arena").transform;
            arena.SetParent(course, false);
            arena.localPosition = new Vector3(0f, 0f, L8_ARENA_Z);

            float walked = 0f, supplyT = 8f;
            int side = 1;

            // champion 1: the brute from the bridge
            ui?.ShowMultiplierPop("FIRST CHAMPION\n<size=55%>THE BRUTE</size>");
            int bruteHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 6f), 350, 5000);
            var brute = L3ZombieBrute.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + 24f), bruteHp, 1.35f, 3.3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            float fight = 0f;
            bool hounds = false;
            while (isSpawningActive && brute != null && !brute.IsDead)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                fight += dt;
                L1UpdateMercy();
                L8Stream(crowd, ref walked, dt, 1f);
                if (!hounds && fight >= 7f) { hounds = true; L7Wolf.Pack(3, 20f, houndHp, 4.6f); }
                supplyT -= dt;
                if (supplyT <= 0f) { supplyT = 9f; side = -side; L8Supply(arena, side * L8_LANE_X, 20); }
                shown = Mathf.Max(shown, 0.2f + 0.14f * Mathf.Clamp01(fight / 16f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // champion 2: the frost giant
            yield return L5HoldFor(1.2f);
            ui?.ShowMultiplierPop("SECOND CHAMPION\n<size=55%>THE FROST GIANT</size>");
            int giantHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 9f), 600, 8000);
            var giant = L6Giant.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + 18f), giantHp, 1.1f);
            fight = 0f;
            while (isSpawningActive && L6Giant.BossAlive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                fight += dt;
                L1UpdateMercy();
                L8Stream(crowd, ref walked, dt, 1.4f);
                supplyT -= dt;
                if (supplyT <= 0f) { supplyT = 8f; side = -side; L8Supply(arena, side * L8_LANE_X, 25); }
                shown = Mathf.Max(shown, 0.34f + 0.16f * (giant != null ? 1f - giant.HpRatio : 1f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ACT 3: THE OVERLORD ──
            L6IceFall.ClearAll();
            L6SpikeWave.ClearAll();
            yield return L6SweepHorde(crowd, 0.8f);
            ui?.ShowMultiplierPop("HE IS COMING...");
            for (int i = 0; i < 5 && isSpawningActive; i++)
            {
                Level8Citadel.Shake(0.12f + 0.08f * i);
                L8Meteor.Spawn(new Vector3(i % 2 == 0 ? -4.6f : 4.6f, 0f, Level2Arena.LeaderZ + 8f + i * 3f), 1.4f, 0, 0f);   // off the road: a warning show
                yield return L5HoldFor(0.45f);
            }
            if (!isSpawningActive) yield break;
            L8Supply(arena, -L8_LANE_X, 40);
            L8Supply(arena, L8_LANE_X, 40);

            float d = L1Dps();
            int hp1 = Mathf.Clamp(Mathf.RoundToInt(d * 14f), 1500, 16000);
            int hp2 = Mathf.Clamp(Mathf.RoundToInt(d * 18f), 2000, 22000);
            int totemHp = Mathf.Clamp(Mathf.RoundToInt(d * 1.5f), 40, 900);
            L8Overlord.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + 16f), hp1, hp2, houndHp, totemHp);
            ui?.ShowMultiplierPop("THE OVERLORD");
            supplyT = 9f;
            while (L8Overlord.BossAlive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                L1UpdateMercy();
                L8Stream(crowd, ref walked, dt, 2.6f);   // the dead keep coming (Level 1 army)
                supplyT -= dt;
                if (supplyT <= 0f) { supplyT = 7.5f; side = -side; L8Supply(arena, side * L8_LANE_X, 30); }
                shown = Mathf.Max(shown, 0.5f + 0.48f * L8Overlord.Progress);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING: he bursts apart and the sun comes up ──
            L8Meteor.ClearAll();
            L8Rift.ClearAll();
            L8Judgement.ClearAll();
            L8Totem.ClearAll();
            L7Wolf.ClearAll();
            yield return L6SweepHorde(crowd, 0.8f);
            yield return L5HoldFor(3.6f);
            ui?.ShowMultiplierPop("THE OVERLORD IS DEAD!");
            // user: at the very end a helicopter comes for the squad (flies in while the sun comes up)
            float hlz = Level2Arena.LeaderZ;
            var heli = L3Helicopter.Spawn(new Vector3(2.8f, 6.5f, hlz + 7f), new Vector3(28f, 16f, hlz + 40f));
            heli.FlyInSeconds = 3.2f;
            float e = 0f;
            while (e < 2.6f && Level2Arena.Running)
            {
                e += Time.deltaTime;
                NewRoadBuilder.SetCitadelDawn(Mathf.Clamp01(e / 2.4f));
                yield return null;
            }
            ui?.ShowMultiplierPop("YOU SAVED THE CITY!");
            yield return L5HoldFor(1.1f);

            // ── EXTRACTION: the chopper comes in low over the squad, drops the rope, they climb in, it lifts off ──
            if (heli != null && isSpawningActive)
            {
                float wait = 0f;
                while (isSpawningActive && heli != null && !heli.Arrived && wait < 4f) { if (!L1Paused()) wait += Time.deltaTime; yield return null; }
                if (heli != null) heli.BeginRescue(leader != null ? leader.transform.position : new Vector3(0f, 0f, Level2Arena.LeaderZ));
                wait = 0f;
                while (isSpawningActive && heli != null && !heli.RescueDone && wait < 4f) { if (!L1Paused()) wait += Time.deltaTime; yield return null; }
                if (!isSpawningActive) yield break;
                ui?.ShowMultiplierPop("EXTRACTION!");
                yield return L3LiftSquad(heli);
                ui?.ShowMultiplierPop("MISSION COMPLETE!");
                yield return L5HoldFor(0.4f);
                if (heli != null) heli.Leave();
                yield return L5HoldFor(1.6f);
            }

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
