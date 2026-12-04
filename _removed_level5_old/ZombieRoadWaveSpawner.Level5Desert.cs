using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 5 ("Sandstorm / Dune Titan"):
    /// Part 1 (Run): Math gates + Quicksand patches + intermittent Sandstorm fog gusts + Rolling Dune Boulders
    ///               + Sand Hand boss teasers + Water Tank Drums filling the Water Power meter + Desert Horde.
    /// Part 2 (Boss): Dune Titan (whirlwind Teleport, Sand Wave slams, Quicksand Heal, half-HP Sand Clones),
    ///                weakened 2x by Water Power -> Mud Twist, crumbling into sand as clear sunshine breaks out.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L5_RUN_SPEED = 4.9f;
        private const float L5_ARENA_Z = 112f;
        private const float L5_HORDE_WALK = 2.0f;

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
            Level5Desert.RefreshHud();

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

            // ── PART 1 PROPS: Gates, Quicksand, Rolling Boulders, Sand Hands, Water Drums ──
            // Wave section 1 (0 -> 40m)
            L2MathGatePair.Build(course, 13.0f, L2GateOp.Add, 14, L2GateOp.Mul, 2);
            L5Quicksand.Build(course, new Vector3(-1.35f, 0f, 20.5f), 1.15f);
            L5WaterDrum.Spawn(course, new Vector3(1.65f, 0f, 22.0f), 5);
            L5RollingBoulder.Build(course, 28.0f, -1, -1.2f);
            L5SpawnBlock(crowd, 23.0f, 3, 5, 0.6f, 0.8f, false);

            // Wave section 2 (34 -> 78m)
            L2MathGatePair.Build(course, 36.0f, L2GateOp.Gun, 1, L2GateOp.Add, 22);
            L5SandHand.Build(course, new Vector3(0.25f, 0f, 45.0f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.7f), 10, 48));
            L5WaterDrum.Spawn(course, new Vector3(-1.60f, 0f, 50.0f), 6);
            L5Quicksand.Build(course, new Vector3(1.45f, 0f, 56.5f), 1.25f);
            L2MathGatePair.Build(course, 64.0f, L2GateOp.Mul, 2, L2GateOp.Add, 28);
            L5RollingBoulder.Build(course, 72.0f, 1, 1.1f);
            L5SpawnBlock(crowd, 53.0f, 4, 6, 0.6f, 0.8f, true);

            // Wave section 3 (78 -> 112m)
            L5WaterDrum.Spawn(course, new Vector3(0f, 0f, 80.5f), 6);
            L5SandHand.Build(course, new Vector3(-1.1f, 0f, 87.5f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.8f), 12, 55));
            L5Quicksand.Build(course, new Vector3(0f, 0f, 94.0f), 1.20f);
            L2MathGatePair.Build(course, 100.0f, L2GateOp.Add, 35, L2GateOp.Mul, 2);
            L5WaterDrum.Spawn(course, new Vector3(1.6f, 0f, 105.0f), 6);
            L5SpawnBlock(crowd, 84.0f, 4, 6, 0.6f, 0.9f, true);

            // ── PART 1: RUN PHASE (with dynamic Sandstorm fog gusts!) ──
            ui?.ShowMultiplierPop("SURVIVE THE SANDSTORM!");
            L1SetRoadSpeed(L5_RUN_SPEED);
            float shown = 0f, runTime = 0f;
            bool teasedOnce = false;

            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                runTime += Time.deltaTime;

                // Intermittent blinding sandstorm gusts so math gates emerge out of dust late
                float gust = Mathf.SmoothStep(0.32f, 0.94f, Mathf.Sin(runTime * 0.55f - 0.6f) * 0.5f + 0.5f);
                Level5Desert.SetStorm(gust);

                float traveled = courseStartZ - course.position.z;
                if (!teasedOnce && traveled >= 35f)
                {
                    teasedOnce = true;
                    ui?.ShowMultiplierPop("SHOOT BLUE WATER DRUMS!");
                }

                float left = L5_ARENA_Z - traveled;
                shown = Mathf.Max(shown, 0.48f * Mathf.Clamp01(traveled / L5_ARENA_Z));
                ui?.UpdateWaveProgress(shown);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L5_RUN_SPEED, Mathf.Max(1.4f, left * 1.4f)));
                yield return null;
            }
            if (!isSpawningActive) { L1SetRoadSpeed(0f); yield break; }

            // ── PART 2: BOSS ARENA — DUNE TITAN ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level5Desert.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            Level5Desert.SetStorm(0.65f);
            Level5Desert.InBossFight = true;

            Transform arenaRoot = new GameObject("L5_DuneArena").transform;
            arenaRoot.SetParent(course, false);
            // Arena quicksand patches (Boss tries to stand here to Heal!)
            L5Quicksand.Build(arenaRoot, new Vector3(-1.70f, 0f, L5_ARENA_Z + 11.5f), 1.30f);
            L5Quicksand.Build(arenaRoot, new Vector3(1.75f, 0f, L5_ARENA_Z + 13.5f), 1.30f);
            // Emergency water tank midway if player missed earlier drums
            L5WaterDrum.Spawn(arenaRoot, new Vector3(-2.1f, 0f, L5_ARENA_Z + 7.5f), 6);

            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.42f);
            ui?.ShowMultiplierPop("BOSS: DUNE TITAN!");

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 19f), 1200, 14000);
            L5DuneBoss.Spawn(arenaRoot, new Vector3(0f, 0f, Level2Arena.LeaderZ + 19.5f), bossHp, 0.62f);

            float hordeCd = 1.6f, drumCd = 11f;
            while (L5DuneBoss.Alive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1UpdateMercy();
                float dt = Time.deltaTime;

                hordeCd -= dt;
                if (hordeCd <= 0f)
                {
                    hordeCd = 2.4f;
                    if (crowd != null && crowd.AliveCount < 22)
                        L5SpawnBlock(crowd, 22.0f, 2, 5, 0.60f, L5_HORDE_WALK, true);
                }

                drumCd -= dt;
                if (drumCd <= 0f)
                {
                    drumCd = 13f;
                    L5WaterDrum.Spawn(arenaRoot, new Vector3(Random.Range(-1.8f, 1.8f), 0f, Level2Arena.LeaderZ + 12.0f), 6);
                }

                shown = Mathf.Max(shown, 0.88f);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING: Sandstorm clears, sunlight breaks through ──
            Level5Desert.InBossFight = false;
            ui?.ShowMultiplierPop("DUNE TITAN CRUMBLED!");
            yield return L5SweepHorde(crowd, 0.75f);

            float startStorm = Level5Desert.StormIntensity;
            float clearT = 0f;
            const float CLEAR_DUR = 1.85f;
            while (clearT < CLEAR_DUR && Level2Arena.Running)
            {
                clearT += Time.deltaTime;
                Level5Desert.SetStorm(Mathf.Lerp(startStorm, 0f, clearT / CLEAR_DUR));
                yield return null;
            }
            Level5Desert.SetStorm(0f);
            ui?.ShowMultiplierPop("SUNLIGHT RETURNS!");
            yield return L5HoldFor(0.85f);

            L1SetRoadSpeed(0f);
            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = false;
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = 1f;
            if (!isSpawningActive || !Level2Arena.Running) yield break;

            ui?.UpdateWaveProgress(1f);
            if (leader != null) leader.enabled = false;
            yield return new WaitForSeconds(0.8f);
            ui?.TriggerVictory();
        }

        private void L5SpawnBlock(HordeCrowd crowd, float aheadOffset, int rows, int cols, float rowGap, float walk, bool withBrutes)
        {
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.14f), 2, 18);
            if (crowd == null)
            {
                SpawnHordePack(rows * cols, aheadOffset);
                return;
            }
            crowd.SpawnBlock(aheadOffset, rows, cols, -2.35f, 2.35f, rowGap, walk, hp, false);
            if (withBrutes)
            {
                float lz = Level2Arena.LeaderZ;
                int bruteHp = Mathf.Clamp(hp * 4, 12, 85);
                crowd.SpawnBrute(new Vector3(-1.1f, 0f, lz + aheadOffset + 0.5f), walk, bruteHp);
                crowd.SpawnBrute(new Vector3(1.1f, 0f, lz + aheadOffset + 0.5f), walk, bruteHp);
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

        private IEnumerator L5SweepHorde(HordeCrowd crowd, float dur)
        {
            if (crowd == null || crowd.AliveCount == 0) yield break;
            float e = 0f;
            while (crowd.AliveCount > 0 && e < dur && Level2Arena.Running)
            {
                e += Time.deltaTime;
                Vector3 at = new Vector3(Random.Range(-2.0f, 2.0f), 0.2f, Level2Arena.LeaderZ + Random.Range(4f, 18f));
                crowd.KillInRadius(at, 4.5f);
                L2Debris.Spawn(at, new Color(0.86f, 0.68f, 0.36f), 0.15f, 4.5f);
                yield return null;
            }
            crowd.Clear();
        }
    }
}
