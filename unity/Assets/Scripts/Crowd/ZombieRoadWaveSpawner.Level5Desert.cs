using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 5 "SANDSTORM / DUNE TITAN" (content level 6). Art + hazards live in Level5Desert.cs.
    ///   ACT 1  desert run (0 → 98 m): gate pairs, quicksand, sand hands, a sand worm, dust devils, ancient urns
    ///          (shoot = soldiers), a sandstorm gust.
    ///   ACT 2  oasis ruins hold: parked horde marches out of the ruined arch, "+1" lane left, urn/bonus lane right,
    ///          dust devils that whip through the horde.
    ///   ACT 3  the DUNE TITAN rises: teleports, slams sand waves, heals on quicksand, clones at half HP; sand worms
    ///          keep hunting the squad. It crumbles → storm clears → victory.
    /// (2nd pass 25 Nov 2026, user: no water system, no rolling boulders.)
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L5_RUN_SPEED = 4.3f;
        private const float L5_ARENA_Z = 86f;          // course distance of the hold line
        private const float L5_ARCH = 34f;             // the enemy camp, ahead of the hold line (where the horde pours out)
        // user: the horde comes all together, NO gaps — every zombie of it killed counts against the camp's number
        private const float L5_THROWER_Z = 24f;        // the three sand golems burst up this far ahead
        private const float L5_WALK = 2.3f;
        private const float L5_GAP = 0.6f;
        private const float L5_HORDE_HALF = 1.5f;      // the horde's channel in the middle of the road
        private const float L5_LANE_X = 2.45f;         // "+1" lane (left) and urn/bonus lane (right)
        private const float L5_HOLD_DURATION = 13f;

        private IEnumerator Level5DesertRoutine()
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
            Level5Desert.ResetRun();
            Level5Desert.SetStorm(Level5Desert.STORM_RUN, 99f);

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level5Desert.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -2.5f; crowd.ClampMaxX = 2.5f; }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = L5Course.Build(courseStartZ).transform;
            float dps = L1Dps();
            int urnHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.9f), 8, 50);
            int handHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.8f), 8, 45);

            // ── ACT 1 (28 Nov 2026, user's references): bright desert run, Mob-Control placement ──
            //   start in a gateway with blue banners + torches; x gates at the end of rock-walled lanes; a red squad
            //   behind "+10 | -5"; a supply cart + sandbags on the track to steer round; urns (no sand worm: user).
            L5EntranceGate.Build(course, 0.6f);
            L5Props.RockWall(course, 0f, 8f, 15.5f);                                     // the divider: two lanes, pick one
            L5Obstacle.Spawn(course, "RockWall", new Vector3(0f, 0f, 8f), 1.1f, 90f, 2);    // its nose: walk into it = soldiers lost
            L5Props.RockWall(course, -3.05f, 4f, 15.5f, 1.0f);
            L5Props.RockWall(course, 3.05f, 4f, 15.5f, 1.0f);
            L2MathGatePair.Build(course, 16f, L2GateOp.Mul, 3, L2GateOp.Add, 10);
            L5SpawnBlock(crowd, 24f, 1, 4, L5_GAP, 0.6f, false, -1.2f, 1.2f);            // the little red squad (ref image 1)
            L5SpawnBlock(crowd, 25.2f, 1, 4, L5_GAP, 0.6f, false, -1.2f, 1.2f);
            L2MathGatePair.Build(course, 31f, L2GateOp.Add, 10, L2GateOp.Sub, 5);
            L5Obstacle.Spawn(course, "SupplyCart", new Vector3(-1.75f, 0f, 39f), 2.3f, 90f, 3);   // steer right
            L5Obstacle.Spawn(course, "Sandbags", new Vector3(0.35f, 0f, 39.6f), 1.9f, 0f, 2);
            L5Urn.Spawn(course, new Vector3(2.2f, 0f, 42f), urnHp, 8);                    // the open side pays
            L5Props.RockWall(course, 0f, 47f, 57f);
            L5Obstacle.Spawn(course, "RockWall", new Vector3(0f, 0f, 47f), 1.1f, 90f, 2);
            L2MathGatePair.Build(course, 58f, L2GateOp.Mul, 2, L2GateOp.Gun, 1);
            L5SpawnBlock(crowd, 64f, 3, 6, L5_GAP, 0.8f, true, -2.2f, 2.2f);
            L5Quicksand.Build(course, new Vector3(-1.9f, 0f, 68f), 1.0f);
            L5SandHand.Build(course, new Vector3(1.6f, 0f, 69f), handHp);
            L5Obstacle.Spawn(course, "Sandbags", new Vector3(0f, 0f, 73.5f), 1.9f, 0f, 2);
            L2MathGatePair.Build(course, 78f, L2GateOp.Add, 30, L2GateOp.Sub, 15);
            L5Urn.Spawn(course, new Vector3(-1.7f, 0f, 81.5f), urnHp, 12);

            // ── ACT 2 set: the ENEMY CAMP at the end (ref image 2), rock walls framing the horde's path,
            //    "+1" lane left, urn/bonus lane right (they ride in with the road) ──
            var enemyBase = L5Base.Build(course, new Vector3(0f, 0f, L5_ARENA_Z + L5_ARCH + 1.5f));
            L5Props.RockWall(course, -1.95f, L5_ARENA_Z + 7f, L5_ARENA_Z + L5_ARCH - 3f, 1.2f);
            L5Props.RockWall(course, 1.95f, L5_ARENA_Z + 7f, L5_ARENA_Z + L5_ARCH - 3f, 1.2f);
            for (int s = -1; s <= 1; s += 2)
            {
                L5Art.Palm(course, new Vector3(s * 3.6f, 0f, L5_ARENA_Z + L5_ARCH + 3f), 5f, s * 40f);
                L5Art.PlaceRock(course, new Vector3(s * 3.9f, 0f, L5_ARENA_Z + L5_ARCH - 1f), 2.4f, s * 70f);
            }
            Transform power = new GameObject("L5_Power").transform;
            power.SetParent(course, false);
            if (PowerStripManager.Instance != null)
                PowerStripManager.Instance.AddColumn(power, -L5_LANE_X, L5_ARENA_Z + 2.4f, L5_ARENA_Z + 19f, 1, false);
            L5Drift powerDrift = L5Drift.Attach(power, 1.3f, false);
            Transform bonus = new GameObject("L5_Bonus").transform;
            bonus.SetParent(course, false);
            int arenaUrnHp = Mathf.Clamp(Mathf.RoundToInt(dps * 1.3f), 12, 70);
            L5Urn.Spawn(bonus, new Vector3(L5_LANE_X, 0f, L5_ARENA_Z + 8f), arenaUrnHp, 15);
            if (PowerStripManager.Instance != null)
            {
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L5_LANE_X, 0f, L5_ARENA_Z + 12.5f), 20);
                PowerStripManager.Instance.AddTile(bonus, new Vector3(L5_LANE_X, 0f, L5_ARENA_Z + 22f), 30);
            }
            L5Urn.Spawn(bonus, new Vector3(L5_LANE_X, 0f, L5_ARENA_Z + 17f), arenaUrnHp, 15);
            L5Drift bonusDrift = L5Drift.Attach(bonus, 1.6f, false);

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("LEVEL 5\n<size=55%>SANDSTORM</size>");
            L1SetRoadSpeed(L5_RUN_SPEED);
            float shown = 0f;
            bool hintUrn = false, gust = false, gustOver = false, hordeParked = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;

                if (!hintUrn && traveled >= 10f)
                {
                    hintUrn = true;
                    ui?.ShowMultiplierPop("SHOOT THE URNS!\n<size=55%>FREE SOLDIERS INSIDE</size>");
                }
                // (user, 28 Nov 2026: no sand worm in this level)
                if (!gust && traveled >= 46f)
                {
                    gust = true;
                    Level5Desert.SetStorm(Level5Desert.STORM_GUST, 0.7f);   // a light dust gust, the sun stays out
                }
                if (gust && !gustOver && traveled >= 58f)
                {
                    gustOver = true;
                    Level5Desert.SetStorm(Level5Desert.STORM_RUN, 0.3f);
                }
                // the arena's horde is already standing between the ruins, waiting (seen through the haze)
                if (!hordeParked && traveled >= 44f && crowd != null)
                {
                    hordeParked = true;
                    float arenaAhead = L5_ARENA_Z - traveled;
                    int row = 0;
                    for (float z = 9f; z <= L5_ARCH - 3f; z += L5_GAP, row++)
                        L5SpawnBlock(crowd, arenaAhead + z, 1, 5, L5_GAP, 0f, row % 7 == 6, -L5_HORDE_HALF, L5_HORDE_HALF);
                }

                float left = L5_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.35f * Mathf.Clamp01(traveled / L5_ARENA_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L5_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 2: OASIS RUINS — hold the line ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level5Desert.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            powerDrift.armed = true;
            bonusDrift.armed = true;
            if (crowd != null) { crowd.ClampMinX = -L5_HORDE_HALF - 0.2f; crowd.ClampMaxX = L5_HORDE_HALF + 0.2f; }
            ui?.ShowMultiplierPop("ENEMY CAMP!\n<size=55%>DESTROY IT!</size>");
            // the camp's number = its horde: ~25 s of the squad's killing (each kill = 1, bullets that reach it count too)
            int zHpL5 = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.14f), 2, 18);
            enemyBase.Arm(Mathf.Clamp(Mathf.RoundToInt(25f * L1Dps() / zHpL5), 120, 420));
            int killsSeen = crowd != null ? crowd.KilledThisRun : 0;
            crowd?.StartMarch(L5_WALK);

            Transform arena = new GameObject("L5_Arena").transform;
            arena.SetParent(course, false);
            arena.localPosition = new Vector3(0f, 0f, L5_ARENA_Z);

            // the camp pours out the horde as ONE continuous packed flood (Level 1's: 5 abreast, 0.6 m rows) until
            // it is blown up
            float elapsed = 0f, acc = 0f;
            int rows = 0;
            bool devil1 = false;
            while (isSpawningActive && !enemyBase.IsDestroyed)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();
                if (crowd != null)
                {
                    int k = crowd.KilledThisRun - killsSeen;
                    killsSeen = crowd.KilledThisRun;
                    if (k > 0) enemyBase.Damage(k);
                }
                if (crowd == null || crowd.AliveCount < 260)
                {
                    acc += L1_CROWD_WALK * dt;
                    if (acc >= L1_ARMY_MIN_GAP)
                    {
                        acc = 0f;
                        rows++;
                        float z = enemyBase.FrontZ - Level2Arena.LeaderZ - 0.5f;
                        L5SpawnBlock(crowd, z, 1, L1_ARMY_COLS, L1_ARMY_MIN_GAP, L1_CROWD_WALK, rows % 10 == 0, -L5_HORDE_HALF, L5_HORDE_HALF);
                    }
                }
                // a twister spins down through the horde, swallowing zombies — then the squad has to dodge it
                if (!devil1 && elapsed >= 7f)
                {
                    devil1 = true;
                    L5DustDevil.Spawn(arena, new Vector3(-1.2f, 0f, L5_ARCH - 4f), -1.5f, 1.5f, 3.0f, 2.8f, true, 60f);
                }
                shown = Mathf.Max(shown, 0.35f + 0.33f * (1f - enemyBase.HpRatio));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;
            ui?.ShowMultiplierPop("CAMP DESTROYED!");
            yield return L5HoldFor(1.2f);
            yield return L5SweepHorde(crowd, 0.8f);
            if (!isSpawningActive) yield break;

            // ── THE THROWERS: three sand golems burst out of the dunes and hurl sand balls (user) ──
            ui?.ShowMultiplierPop("SAND GOLEMS!\n<size=55%>DODGE THE SAND BALLS!</size>");
            {
                int golemHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 3.5f), 300, 7000);
                float gh = HeroHeight() * 2.1f;
                float lzT = Level2Arena.LeaderZ;
                L5Thrower.Spawn(arena, new Vector3(-1.4f, 0f, lzT + L5_THROWER_Z), golemHp, gh, 0f);
                L5Thrower.Spawn(arena, new Vector3(1.4f, 0f, lzT + L5_THROWER_Z + 2f), golemHp, gh, 1.2f);
                L5Thrower.Spawn(arena, new Vector3(0f, 0f, lzT + L5_THROWER_Z + 4.5f), golemHp, gh, 2.4f);
                float gT = 0f;
                var golemFeed = new ArmyFeed();
                while (isSpawningActive && (gT < 3f || L5Thrower.AliveCount > 0))
                {
                    if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                    float dt = Time.deltaTime;
                    gT += dt;
                    L1UpdateMercy();
                    // Level 1's non-stop army marches in with them
                    ArmyTick(golemFeed, crowd, dt, L5_ARCH - 3f, -L5_HORDE_HALF, L5_HORDE_HALF);
                    shown = Mathf.Max(shown, 0.68f + 0.04f * (3 - Mathf.Min(3, L5Thrower.AliveCount)) / 3f);
                    ui?.UpdateWaveProgress(shown);
                    yield return null;
                }
                if (!isSpawningActive) yield break;
                L5SandBall.ClearAll();
                yield return L5HoldFor(1.2f);
                if (!isSpawningActive) yield break;
            }

            // ── ACT 3: THE DUNE TITAN ──
            Level5Desert.SetStorm(Level5Desert.STORM_BOSS, 0.4f);
            if (crowd != null) { crowd.ClampMinX = -2.4f; crowd.ClampMaxX = 2.4f; }
            ui?.ShowMultiplierPop("THE GROUND IS SHAKING...");
            var cam = Camera.main != null ? Camera.main.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            for (int i = 0; i < 3 && isSpawningActive; i++)
            {
                cam?.TriggerShake(0.15f + 0.08f * i);
                yield return L5HoldFor(0.5f);
            }
            if (!isSpawningActive) yield break;

            float lz = Level2Arena.LeaderZ;
            float arenaWorldZ = arena.position.z;
            L5Quicksand.Build(arena, new Vector3(-2.0f, 0f, lz + 12f - arenaWorldZ), 1.05f, true);
            L5Quicksand.Build(arena, new Vector3(2.0f, 0f, lz + 15f - arenaWorldZ), 1.05f, true);

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 16f), 1100, 12000);
            var titan = L5Titan.Spawn(arena, new Vector3(0f, 0f, lz + 18f), bossHp, 1.05f, 3.4f, false);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            cam?.TriggerShake(0.45f);
            ui?.ShowMultiplierPop("BOSS\n<size=55%>DUNE TITAN</size>");

            float urnT = 6f;
            var bossFeed = new ArmyFeed();
            int urnSide = 1;
            while (L5Titan.BossAlive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                L1UpdateMercy();

                // Level 1's non-stop army marches in with the boss
                ArmyTick(bossFeed, crowd, dt, 30f, -1.6f, 1.6f);

                // reinforcements: an urn drifts down a side lane now and then
                urnT -= dt;
                if (urnT <= 0f)
                {
                    urnT = 9f;
                    urnSide = -urnSide;
                    var holder = new GameObject("L5_UrnDrift").transform;
                    holder.SetParent(arena, true);
                    holder.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + 22f);
                    L5Urn.Spawn(holder, new Vector3(urnSide * L5_LANE_X, 0f, 0f), arenaUrnHp, 10);
                    L5Drift.Attach(holder, 1.7f, true);
                }


                shown = Mathf.Max(shown, 0.7f + 0.25f * (titan != null ? 1f - titan.HpRatio : 1f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING: it crumbles, the storm clears, the sun comes out ──
            ui?.ShowMultiplierPop("DUNE TITAN CRUMBLED!");
            L5SandWorm.ClearAll();
            L5DustDevil.ClearAll();
            yield return L5SweepHorde(crowd, 0.8f);
            Level5Desert.SetStorm(0f, 0.55f);
            yield return L5HoldFor(1.4f);
            ui?.ShowMultiplierPop("THE STORM IS OVER!");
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

        private void L5SpawnBlock(HordeCrowd crowd, float aheadOffset, int rows, int cols, float rowGap, float walk, bool withBrutes, float xMin, float xMax)
        {
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.14f), 2, 18);
            if (crowd == null)
            {
                SpawnHordePack(rows * cols, aheadOffset);
                return;
            }
            crowd.SpawnBlock(aheadOffset, rows, cols, xMin, xMax, rowGap, walk, hp, false);
            if (withBrutes)
            {
                float lz = Level2Arena.LeaderZ;
                int bruteHp = Mathf.Clamp(hp * 4, 12, 85);
                crowd.SpawnBrute(new Vector3(Mathf.Lerp(xMin, xMax, 0.25f), 0f, lz + aheadOffset + 0.5f), walk, bruteHp);
                crowd.SpawnBrute(new Vector3(Mathf.Lerp(xMin, xMax, 0.75f), 0f, lz + aheadOffset + 0.5f), walk, bruteHp);
            }
            Level2Arena.ArmyMarching = true;
        }

        private static IEnumerator L5HoldFor(float seconds)
        {
            float e = 0f;
            while (e < seconds && Level2Arena.Running)
            {
                if (!L1Paused()) e += Time.deltaTime;
                yield return null;
            }
        }

        /// <summary>Whatever is left of the horde collapses into sand.</summary>
        private IEnumerator L5SweepHorde(HordeCrowd crowd, float dur)
        {
            if (crowd == null || crowd.AliveCount == 0) yield break;
            float e = 0f;
            while (crowd.AliveCount > 0 && e < dur && Level2Arena.Running)
            {
                e += Time.deltaTime;
                Vector3 at = new Vector3(Random.Range(-2.0f, 2.0f), 0.2f, Level2Arena.LeaderZ + Random.Range(4f, 20f));
                if (crowd.KillInRadius(at, 4.5f) > 0) L5Fx.Puff(at, 4, 1.2f, 1.4f, L5Art.SandPuffColor, 1.2f);
                yield return null;
            }
            crowd.Clear();
        }
    }
}
