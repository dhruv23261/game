using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 4 ("Factory Conveyor") — completely non-repetitive 4-Act structure matching Level 1–3's dense enemy flow:
    /// Act 1 (0 -> 46m): Gate Run packed with 75+ horde zombies, explosive drums, laser sweeper &amp; vanguard mutant.
    /// Act 2 (46m): Press Line Assembly Conveyor with continuous dense zombie flood (6 cols), ONE single-use Crusher
    ///              machine (never repeats!), Armory Shutter, and sculpted Cyber Mutant.
    /// Act 3 (46 -> 92m): Reactor Sprint gauntlet (laser sweepers + dense zombie/barrel walls + gate pairs — zero repeat!).
    /// Act 4 (92m): Full-width Open Reactor Boss Arena (NO belt, NO crusher, NO exit gate!) — full-width horde surge,
    ///              dual Cyber Mutants, rolling fuel drums, Wide Supply Banners, and Molten Titan Boss showdown
    ///              with direct victory on Boss kill!
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L4_CH = 1.25f;
        private const float L4_LANE_X = 2.25f;
        private const float L4_FAR = 21.5f;
        private const float L4_PRESS_Z = 46f;
        private const float L4_ARENA_Z = 94f;

        private const float L4_HORDE_WALK = 2.15f;
        private const float L4_HORDE_GAP = 0.65f;
        private const float L4_RUN_SPEED = 4.2f;        // same pace as Level 3 (L3_RUN_SPEED2) — user: Level 4 ran too fast

        private IEnumerator Level4FactoryRoutine()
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
            Level4Factory.ResetRun();

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level4Factory.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -L4_CH; crowd.ClampMaxX = L4_CH; }

            float courseStartZ = Level2Arena.LeaderZ;
            Transform course = L4Course.Build(courseStartZ).transform;

            // ── ACT 1: Entrance Gate Run (0 -> 46m) — a light warm-up (user: not many enemies at the start)
            //    with MINUS gates to dodge: every pair is a real choice ──
            L2MathGatePair.Build(course, 9.0f, L2GateOp.Add, 12, L2GateOp.Sub, 5);       // easy first pick
            L4SpawnBlock(crowd, 15.5f, 2, 4, 0.62f, 0.7f, false, -1.2f, 1.2f);           // 8 zombies
            L2ExplosiveDrum.Spawn(course, new Vector3(0f, 0f, courseStartZ + 18.5f), 0f, 3, 3.5f);
            L2MathGatePair.Build(course, 22.0f, L2GateOp.Sub, 10, L2GateOp.Mul, 2);      // minus on the left, x2 on the right
            L4SpawnBlock(crowd, 27.5f, 2, 5, 0.62f, 0.7f, false, -1.4f, 1.4f);           // 10 zombies
            L2MathGatePair.Build(course, 32.5f, L2GateOp.Gun, 1, L2GateOp.Sub, 8);
            L4LaserSweeper.Build(course, 37.0f, 1.35f, 1.75f, 0f);
            L2MathGatePair.Build(course, 41.5f, L2GateOp.Add, 25, L2GateOp.Sub, 15);    // last one before the belt

            // ── ACT 2 PROPS: Single Press Line Station (46m) — Crusher appears ONCE here ──
            Transform pressRoot = new GameObject("L4_PressStation").transform;
            pressRoot.SetParent(course, false);
            Transform pressGround = new GameObject("Ground").transform; pressGround.SetParent(pressRoot, false);
            Transform pressMachines = new GameObject("Machines").transform; pressMachines.SetParent(pressRoot, false);
            Transform pressPower = new GameObject("Power").transform; pressPower.SetParent(pressGround, false);
            Transform pressBonus = new GameObject("Bonus").transform; pressBonus.SetParent(pressGround, false);

            float dps = L1Dps();
            int crusherHits = Mathf.Clamp(Mathf.RoundToInt(dps * 1.35f), 22, 68);
            int shutterHp = Mathf.Clamp(Mathf.RoundToInt(dps * 2.7f), 30, 150);

            L4Belt.Build(pressGround, L4_PRESS_Z + 2.2f, L4_PRESS_Z + L4_FAR + 1.5f, L4_CH, L4_HORDE_WALK);
            // Pass null label on Portal so it doesn't overlap with Gantry's "PRESS LINE · CRUSHER" header!
            L4FoundryPortal pressPortal = L4FoundryPortal.Build(pressGround, L4_PRESS_Z + L4_FAR, null);
            Level4Factory.BuildGantryBridge(pressMachines, L4_PRESS_Z + 11.2f, "PRESS LINE");
            // locked until the squad stands at the press line (it can't be wasted from far away during the approach)
            L4Crusher pressCrusher = L4Crusher.Build(pressMachines, L4_PRESS_Z + 11.2f, 0f, L4_CH * 2.1f, true, crusherHits, 0f, 0f, false);

            // the belt's horde is ALREADY standing on it, row by row, far up the road: it rides in with the
            // approach and starts walking when the squad arrives (no zombies popping up in front of the team)
            if (crowd != null)
            {
                int row = 0;
                for (float z = 6.5f; z <= L4_FAR + 0.3f; z += L4_HORDE_GAP, row++)
                    L4SpawnBlock(crowd, L4_PRESS_Z + z, 1, 6, L4_HORDE_GAP, 0f, row % 6 == 5, -(L4_CH - 0.15f), L4_CH - 0.15f);
            }

            if (PowerStripManager.Instance != null)
                PowerStripManager.Instance.AddColumn(pressPower, -L4_LANE_X, L4_PRESS_Z + 2.4f, L4_PRESS_Z + 16.0f, 1, false);
            L4TileDrift pressPowerDrift = L4TileDrift.Attach(pressPower, 1.30f, false);

            L4TileDrift pressBonusDrift = L4TileDrift.Attach(pressBonus, 1.65f, false);
            L4SecurityShutter.Build(pressGround, L4_PRESS_Z + 4.0f, L4_LANE_X - 0.88f, L4_LANE_X + 0.88f, shutterHp, () =>
            {
                pressBonus.SetParent(course, true);
                pressBonusDrift.armed = true;
                PowerStripManager.Instance?.AddReserve(12);
                ZombieRunnerUIManager.Instance?.ShowMultiplierPop("ARMORY OPEN! +12");
            });
            if (PowerStripManager.Instance != null)
            {
                PowerStripManager.Instance.AddTile(pressBonus, new Vector3(L4_LANE_X, 0f, L4_PRESS_Z + 7.2f), 50);
                PowerStripManager.Instance.AddTile(pressBonus, new Vector3(L4_LANE_X, 0f, L4_PRESS_Z + 11.4f), 20);
            }

            // ── ACT 3 PROPS: Reactor Corridor Sprint (46m -> 94m) — completely different! ──
            L4LaserSweeper.Build(course, 62.0f, 1.40f, 1.80f, 0.2f);
            L2ExplosiveDrum.Spawn(course, new Vector3(0f, 0f, courseStartZ + 69.0f), 0f, 3, 3.6f);
            L2MathGatePair.Build(course, 77.5f, L2GateOp.Gun, 1, L2GateOp.Mul, 2);
            L4LaserSweeper.Build(course, 85.0f, 1.45f, 2.05f, 1.5f);
            L2MathGatePair.Build(course, 90.0f, L2GateOp.Add, 35, L2GateOp.Mul, 2);

            // ── Approach March (0 -> 46m) ──
            ui?.ShowMultiplierPop("LEVEL 4\n<size=55%>AVOID THE RED GATES!</size>");
            L1SetRoadSpeed(L4_RUN_SPEED);
            float shown = 0f;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;
                float left = L4_PRESS_Z - traveled;
                shown = Mathf.Max(shown, 0.20f * Mathf.Clamp01(traveled / L4_PRESS_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L4_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 2 FIGHT: Press Line Conveyor Horde Flood + Single Crusher Trap (14s continuous flood!) ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level4Factory.HOLD_LATERAL_SPEED;
            pressPowerDrift.armed = true;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;

            ui?.ShowMultiplierPop("PRESS LINE\n<size=55%>SHOOT THE CRUSHER!</size>");
            if (pressCrusher != null) pressCrusher.Arm();
            crowd?.StartMarch(L4_HORDE_WALK);   // the parked rows on the belt start walking, front row first

            const float PRESS_DURATION = 16f;
            float elapsed = 0f, acc = 0f;
            int rowCounter = 0;
            bool mutantOut = false, drumOut = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();

                if (elapsed < PRESS_DURATION)
                {
                    acc += L4_HORDE_WALK * dt;
                    if (acc >= L4_HORDE_GAP)
                    {
                        acc = 0f;
                        rowCounter++;
                        // the next row steps out from BEHIND the furnace wall (hidden there), so the belt fills
                        // line after line instead of zombies appearing on it
                        float behindPortal = (pressPortal != null ? pressPortal.transform.position.z - Level2Arena.LeaderZ : L4_FAR) + 2.4f;
                        L4SpawnBlock(crowd, behindPortal, 1, 6, L4_HORDE_GAP, L4_HORDE_WALK, rowCounter % 5 == 0, -(L4_CH - 0.15f), L4_CH - 0.15f);
                    }

                    if (!drumOut && elapsed >= 4.0f)
                    {
                        drumOut = true;
                        float pz = pressPortal != null ? pressPortal.transform.position.z : Level2Arena.LeaderZ + L4_FAR;
                        L2ExplosiveDrum.Spawn(pressGround, new Vector3(0f, 0f, pz + 2.0f), L4_HORDE_WALK, 3, 3.6f);
                    }

                    if (!mutantOut && elapsed >= 6.5f)
                    {
                        mutantOut = true;
                        int mHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 3.0f), 55, 360);
                        ui?.ShowMultiplierPop("CYBER MUTANT!");
                        L4MutantWalker.Spawn(pressMachines, new Vector3(0f, 0f, L4_PRESS_Z + L4_FAR + 2.4f), mHp, 1.15f, 2.25f);
                    }
                }

                shown = Mathf.Max(shown, 0.20f + 0.30f * Mathf.Clamp01(elapsed / PRESS_DURATION));
                ui?.UpdateWaveProgress(shown);

                int aliveC = crowd != null ? crowd.AliveCount : 0;
                if (elapsed >= PRESS_DURATION && aliveC == 0 && L4MutantWalker.AliveCount == 0) break;
                // a straggler stuck somewhere never holds the level up
                if (elapsed >= PRESS_DURATION + 22f && L4MutantWalker.AliveCount == 0) { yield return L4SweepHorde(crowd, 0.6f); break; }
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // Retire Crusher + Press Belt permanently -> never appears again!
            ui?.ShowMultiplierPop("PRESS LINE CLEARED!");
            yield return L4HoldFor(0.4f);
            Level2Arena.Marching = false;
            foreach (var c in pressMachines.GetComponentsInChildren<L4Crusher>(true)) c.Retire();
            L4Sink.Add(pressMachines, new Vector3(0f, 10f, 0f), 0f, 1.4f);
            Destroy(pressPower.gameObject);
            L4Sink.Add(pressGround, new Vector3(0f, -2.8f, 0f), 0.25f, 1.2f);

            // ── ACT 3 SPRINT: Reactor Corridor (46m -> 94m) with big enemy clusters! ──
            ui?.ShowMultiplierPop("MOVE UP!\n<size=55%>BREACH THE REACTOR</size>");
            if (crowd != null) { crowd.ClampMinX = -2.6f; crowd.ClampMaxX = 2.6f; }   // no belt from here on: full floor
            // groups far up the corridor (past the sinking press line, in the haze), not right in front of the team
            L4SpawnBlock(crowd, 32.0f, 3, 6, 0.6f, 0.9f, false, -2.3f, 2.3f);
            L4SpawnBlock(crowd, 44.0f, 4, 6, 0.6f, 0.9f, true, -2.3f, 2.3f);
            // the reactor arena's first wall of zombies already stands there; it rides in and walks when we arrive
            {
                float arenaAhead = L4_ARENA_Z - (courseStartZ - course.position.z);
                for (int r = 0; r < 6; r++)
                    L4SpawnBlock(crowd, arenaAhead + 11f + r * 0.62f, 1, 7, 0.62f, 0f, r == 3, -2.4f, 2.4f);
            }

            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level4Factory.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(L4_RUN_SPEED);

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float traveled = courseStartZ - course.position.z;
                float left = L4_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.50f + 0.14f * Mathf.Clamp01((traveled - L4_PRESS_Z) / (L4_ARENA_Z - L4_PRESS_Z)));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L4_RUN_SPEED, Mathf.Max(1.2f, left * 1.3f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── ACT 4: OPEN REACTOR BOSS SHOWDOWN (NO Belt, NO Crusher, NO Exit Gate!) ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level4Factory.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;

            // Wide full-floor combat zone
            if (crowd != null) { crowd.ClampMinX = -2.6f; crowd.ClampMaxX = 2.6f; }

            ui?.ShowMultiplierPop("REACTOR CORE\n<size=55%>HOLD THE LINE!</size>");
            crowd?.StartMarch(L4_HORDE_WALK);   // the wall that rode in with the sprint starts walking

            Transform arenaProps = new GameObject("L4_ReactorArena").transform;
            arenaProps.SetParent(course, false);

            const float ARENA_WAVE_DUR = 11.5f;
            elapsed = 0f;
            acc = 0f;
            rowCounter = 0;
            bool eliteSpawned = false;
            float nextBannerAt = 3.5f, nextDrumAt = 2.0f;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();

                if (elapsed < ARENA_WAVE_DUR)
                {
                    acc += L4_HORDE_WALK * dt;
                    if (acc >= L4_HORDE_GAP)
                    {
                        acc = 0f;
                        rowCounter++;
                        // rows march in out of the haze far up the hall, one line after another
                        L4SpawnBlock(crowd, 34f, 1, 7, 0.55f, L4_HORDE_WALK, rowCounter % 4 == 0, -2.45f, 2.45f);
                    }

                    if (elapsed >= nextDrumAt)
                    {
                        nextDrumAt += 4.5f;
                        float dx = Random.Range(-1.7f, 1.7f);
                        L2ExplosiveDrum.Spawn(arenaProps, new Vector3(dx, 0f, Level2Arena.LeaderZ + 32.0f), L4_HORDE_WALK, 3, 3.8f);
                    }

                    if (elapsed >= nextBannerAt && PowerStripManager.Instance != null)
                    {
                        nextBannerAt += 5.5f;
                        float gx = (rowCounter % 2 == 0) ? -1.4f : 1.4f;
                        var gateHold = new GameObject("L4_WideSupply").transform;
                        gateHold.SetParent(arenaProps, false);
                        gateHold.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + 17.5f);
                        PowerStripManager.Instance.AddWideGate(gateHold, new Vector3(gx, 0f, 0f), 2.1f, 15);
                        L4TileDrift.Attach(gateHold, 1.85f, true);
                    }

                    if (!eliteSpawned && elapsed >= 4.0f)
                    {
                        eliteSpawned = true;
                        int mHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 3.5f), 70, 420);
                        ui?.ShowMultiplierPop("CYBER MUTANTS!");
                        L4MutantWalker.Spawn(arenaProps, new Vector3(-1.35f, 0f, L4_ARENA_Z + 32.0f), mHp, 1.15f, 2.30f);
                        L4MutantWalker.Spawn(arenaProps, new Vector3(1.35f, 0f, L4_ARENA_Z + 34.0f), mHp, 1.15f, 2.30f);
                    }
                }

                shown = Mathf.Max(shown, 0.64f + 0.16f * Mathf.Clamp01(elapsed / ARENA_WAVE_DUR));
                ui?.UpdateWaveProgress(shown);

                int aliveC = crowd != null ? crowd.AliveCount : 0;
                if (elapsed >= ARENA_WAVE_DUR && aliveC <= 4 && L4MutantWalker.AliveCount == 0) break;
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── FINAL BOSS: MOLTEN TITAN + DIRECT BOSS-KILL VICTORY (NO EXIT GATE!) ──
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.42f);
            ui?.ShowMultiplierPop("FINAL BOSS\n<size=55%>MOLTEN TITAN</size>");

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 17f), 1100, 12000);
            L4FactoryBoss.Spawn(arenaProps, new Vector3(0f, 0f, Level2Arena.LeaderZ + 30.0f), bossHp, 0.85f);

            float escortT = 1.0f, bossDrumT = 3.5f;
            while (L4FactoryBoss.Alive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1UpdateMercy();
                float dt = Time.deltaTime;

                escortT -= dt;
                if (escortT <= 0f)
                {
                    escortT = 1.9f;
                    if (crowd != null && crowd.AliveCount < 24)
                        L4SpawnBlock(crowd, 34f, 2, 5, 0.58f, L4_HORDE_WALK, true, -2.35f, 2.35f);
                }

                bossDrumT -= dt;
                if (bossDrumT <= 0f)
                {
                    bossDrumT = 5.5f;
                    L2ExplosiveDrum.Spawn(arenaProps, new Vector3(Random.Range(-1.4f, 1.4f), 0f, Level2Arena.LeaderZ + 32.0f), L4_HORDE_WALK, 3, 3.9f);
                }

                shown = Mathf.Max(shown, 0.92f);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // Direct victory celebration right when Boss falls!
            ui?.ShowMultiplierPop("BOSS DESTROYED!");
            yield return L4SweepHorde(crowd, 0.85f);
            yield return L4HoldFor(0.85f);

            L1SetRoadSpeed(0f);
            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = false;
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = 1f;
            if (!isSpawningActive || !Level2Arena.Running) yield break;

            ui?.UpdateWaveProgress(1f);
            ui?.ShowMultiplierPop("FACTORY CLEARED!");
            if (leader != null) leader.enabled = false;
            yield return new WaitForSeconds(0.9f);
            ui?.TriggerVictory();
        }

        private void L4SpawnBlock(HordeCrowd crowd, float aheadOffset, int rows, int cols, float rowGap, float walk, bool withBrutes, float xMin, float xMax)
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

        private static IEnumerator L4HoldFor(float seconds)
        {
            float e = 0f;
            while (e < seconds && Level2Arena.Running)
            {
                if (!L1Paused()) e += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator L4SweepHorde(HordeCrowd crowd, float dur)
        {
            if (crowd == null || crowd.AliveCount == 0) yield break;
            float e = 0f;
            while (crowd.AliveCount > 0 && e < dur && Level2Arena.Running)
            {
                e += Time.deltaTime;
                Vector3 at = new Vector3(Random.Range(-2.0f, 2.0f), 0.2f, Level2Arena.LeaderZ + Random.Range(4f, 18f));
                crowd.KillInRadius(at, 4.5f);
                L2Explosion.Spawn(at, 1.2f, true);
                yield return null;
            }
            crowd.Clear();
        }
    }
}
