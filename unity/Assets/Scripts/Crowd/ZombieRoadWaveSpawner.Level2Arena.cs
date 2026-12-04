using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// LEVEL 2 (content level 3) — built from the user's sketch. Level 1 never runs any of this.
    ///
    ///  RUN (~15 s): the team walks up the road picking one gate of each pair:
    ///        "x5 | /25"  →  zombies (right)  →  "/8 | /2"  →  zombies (left)  →  "GUN++ | +5"  →  dotted STOP LINE
    ///  HOLD (Level 1 style, ~35 s): the squad STANDS STILL at the line and shoots. A concrete divider splits the road:
    ///        LEFT lane  = the red army pouring in non-stop exactly like Level 1 (packed rows of 5, green brutes), with
    ///                     red EXPLOSIVE DRUMS inside it — shoot one among them and the blast wipes a chunk of the army;
    ///                     let it reach the team and it blows up on the team.
    ///        RIGHT lane = "+1" gate columns (as in Level 1) and the ZOMBIE WOMAN (user's Meshy model) waddling in slowly.
    ///        After ~26 s the Red Devil walks in with the army. Kill it = victory.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L2A_ENTRY_RUSH_Z = 34f;    // same jog-in as Level 1's army (drums / barrels follow it too)
        private const float L2A_RUN_SPEED = 4.0f;      // road speed while the team walks up the road
        private const float L2A_STOP_Z = 62f;           // dotted stop line on the course
        private const float L2A_ROW_GAP = 0.55f;
        private const int   L2A_PACK_COLS = 5;
        private const float L2A_DRUM_FIRST = 5f, L2A_DRUM_EVERY = 7f;
        private const float L2A_COLUMN_FIRST = 3.5f, L2A_COLUMN_EVERY = 9f;     // right lane: "+1" gate columns (as in Level 1)
        private const int   L2A_WOMEN_TOTAL = 3;                              // user: a PAIR together, the 3rd right behind; then the final boss
        private const float L2A_THIRD_WOMAN_AT = 3.5f;                       // hold time the 3rd woman follows the pair (sooner if the pair is down)
        private const float L2A_BOSS_GAP = 2.5f;                             // short breather after the last woman, then the Red Devil
        private static readonly Vector2 L2A_PAIR_A = new Vector2(-0.6f, 0f), L2A_PAIR_B = new Vector2(0.6f, 1.6f);   // lane x / z offsets
        private const float L2A_WOMAN_SPEED = 2.4f;                          // user: 1.3 was too slow
        private const float L2A_COLUMN_SPEED = 2.4f;                         // Level 1 conveyor pace
        private const float L2A_STOP_GAP = 2.6f;                             // the team stops this far BEFORE the dotted line
        private const float L2A_ARMY_PREFILL_FROM = 20f;   // parked army starts a little farther up, past the divider's end
        private const float L2A_ARMY_EARLY = 14f;          // the left army starts walking this far before the team stops
        private const float L2A_BARREL_Z = 7f;             // right lane: the wooden barrel already standing near the start
        private const float L2A_WOMAN_PARK_Z = 34f;   // nearer: a steady walk-in instead of a long jog        // right lane: the first zombie woman waits at the far end
        private const float L2A_WOMAN_SPAWN_Z = 38f;

        // left-lane army stream state (it starts during the run, a little before the stop)
        private float l2ArmyT, l2Acc, l2NextDrum;
        private int l2Rows, l2SkipRows;

        private IEnumerator Level2ArenaRoutine()
        {
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;
            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = false;
            PlayerMobVisualController.HoldStill = false;
            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            float walk = L1_CROWD_WALK;   // Level 1's army pace
            l2ArmyT = 0f; l2Acc = 0f; l2Rows = 0; l2SkipRows = 0; l2NextDrum = L2A_DRUM_FIRST;

            // ── the course: gates, zombie groups, stop line, divider; the army already standing past the line ──
            var course = L2Course.Build(L2A_STOP_Z);
            L2MathGatePair.Build(course.transform, 14f, L2GateOp.Mul, 5, L2GateOp.Div, 25);
            L2MathGatePair.Build(course.transform, 32f, L2GateOp.Div, 8, L2GateOp.Div, 2);
            L2MathGatePair.Build(course.transform, 50f, L2GateOp.Gun, 0, L2GateOp.Add, 5);
            if (crowd != null)
            {
                crowd.SpawnBlock(23f, 2, 4, 0.3f, 2.3f, 0.7f, 0.8f, 1);      // group between gates 1 and 2 (right-centre)
                crowd.SpawnBlock(41f, 1, 4, -2.6f, -0.8f, 0.7f, 0.8f, 1);    // row of 4 on the left
                L2PrefillArmy(crowd);
            }
            float lz0 = Level2Arena.LeaderZ;
            // left lane: the first drum inside the parked army
            L2ExplosiveDrum.Spawn(course.transform, new Vector3(Level2Arena.LANE_L_CENTER, 0f, lz0 + L2A_STOP_Z + 28f), walk);
            // right lane: a wooden barrel already standing near the start, a "+1" column waiting behind it,
            // and the zombie woman far up at the end of the lane
            var barrel = Level1Barrel.Build(course.transform, new Vector3(Level2Arena.LANE_R_CENTER, 0f, L2A_STOP_Z + L2A_BARREL_Z),
                                            L2BarrelBullets(), 1, false, false, 2.2f);
            if (barrel != null) Level2Arena.RightLaneBlockers.Add(barrel.transform);
            int columnStep = 0;
            L2PlusColumn(course.transform, lz0 + L2A_STOP_Z + L2A_BARREL_Z + 1.8f, columnStep++);
            // the PAIR of zombie women waits together at the far end (side by side, B a step behind A)
            L2SpawnWoman(course.transform, lz0 + L2A_STOP_Z + L2A_WOMAN_PARK_Z, L2A_PAIR_A);
            L2SpawnWoman(course.transform, lz0 + L2A_STOP_Z + L2A_WOMAN_PARK_Z, L2A_PAIR_B);

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            // ── RUN: the road rolls, the team walks up to the stop line ──
            PlayerRunnerController.LateralSpeedScale = Level2Arena.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(L2A_RUN_SPEED);
            ui?.ShowMultiplierPop("PICK THE BEST GATE!");
            while (isSpawningActive)
            {
                if (L1Paused()) { yield return null; continue; }
                float left = course.StopLineZ - L2A_STOP_GAP - Level2Arena.LeaderZ;
                ui?.UpdateWaveProgress(Mathf.Lerp(0f, 0.4f, 1f - Mathf.Clamp01(left / (L2A_STOP_Z - L2A_STOP_GAP))));
                // a little before the team gets there, the left army starts walking in
                if (!Level2Arena.ArmyMarching && left <= L2A_ARMY_EARLY)
                {
                    Level2Arena.ArmyMarching = true;
                    crowd?.StartMarch(walk);
                }
                if (Level2Arena.ArmyMarching) L2ArmyTick(crowd, walk, Time.deltaTime);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L2A_RUN_SPEED, Mathf.Max(1.2f, left * 1.4f)));   // eases to a stop just before the line
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── STOP: the squad stands still and holds the line, Level 1 style ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level2Arena.HOLD_LATERAL_SPEED;
            if (!Level2Arena.ArmyMarching) { Level2Arena.ArmyMarching = true; crowd?.StartMarch(walk); }
            ui?.ShowMultiplierPop("HOLD THE LINE!");
            // the right lane comes alive only now that the team is at the line (zombie woman + "+1" columns)
            Level2Arena.Marching = true;

            float t = 0f;
            float nextColumn = L2A_COLUMN_FIRST, bossAt = -1f;
            int women = 2;   // the pair is already parked at the far end
            GameObject boss = null;
            bool bossSpawned = false;
            while (isSpawningActive)
            {
                if (L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                t += dt;

                L2ArmyTick(crowd, walk, dt);   // LEFT lane: the endless army + drums

                // RIGHT lane (user): the zombie women come FAST — the pair together, the 3rd right behind them (or at once
                // if the pair is already down). While a woman is in the lane no new "+1" column comes. After the last one
                // a short breather (a "+1" column), then the Red Devil.
                int alive = L2ZombieWoman.AliveCount;
                if (women < L2A_WOMEN_TOTAL && (t >= L2A_THIRD_WOMAN_AT || alive == 0))
                {
                    women++;
                    L2SpawnWoman(Level2Arena.Root, Level2Arena.LeaderZ + L2A_WOMAN_SPAWN_Z, Vector2.zero);
                    alive++;
                }
                bool womanOut = alive > 0;
                if (!womanOut && !bossSpawned && women >= L2A_WOMEN_TOTAL)
                {
                    if (bossAt < 0f)
                    {
                        bossAt = t + L2A_BOSS_GAP;
                        nextColumn = Mathf.Min(nextColumn, t + 0.4f);   // the breather column comes right away
                    }
                    else if (t >= bossAt)
                    {
                        // finale: all women are down → the Red Devil walks in with the army
                        bossSpawned = true;
                        ui?.ShowMultiplierPop("FINAL BOSS!");
                        boss = L2SpawnBoss();
                    }
                }
                if (!womanOut && t >= nextColumn)
                {
                    float cz = Level2Arena.LeaderZ + 30f;
                    if (L2ColumnRoomAt(cz))
                    {
                        nextColumn = t + L2A_COLUMN_EVERY * Random.Range(0.9f, 1.1f);
                        L2PlusColumn(Level2Arena.Root, cz, columnStep++);
                    }
                    else nextColumn = t + 1f;
                }

                if (bossSpawned)
                {
                    MobUnit bm = boss != null ? boss.GetComponent<MobUnit>() : null;
                    bool bossAlive = boss != null && boss.activeInHierarchy && bm != null && !bm.IsDead;
                    if (!bossAlive) break;
                    ui?.UpdateWaveProgress(0.9f);
                }
                else ui?.UpdateWaveProgress(0.4f + 0.5f * Mathf.Clamp01((women - alive) / (float)L2A_WOMEN_TOTAL));
                yield return null;
            }
            if (!isSpawningActive) yield break;

            ui?.UpdateWaveProgress(1f);
            // let the final boss's whole death animation play before the victory screen covers it (user)
            var bossSkin = boss != null ? boss.GetComponent<MonsterSkin>() : null;
            float deathSecs = bossSkin != null ? bossSkin.LastDeathSeconds : 0f;
            yield return L2WaitActive(Mathf.Max(1.0f, deathSecs + 0.6f));
            var leader = PlayerRunnerController.Instance;
            if (isSpawningActive && leader != null && !leader.IsDead)
                ui?.TriggerVictory();
        }

        private IEnumerator L2WaitActive(float seconds) => L1WaitActive(seconds);

        /// <summary>
        /// The left lane past the stop line is already full of the red army (standing, walk 0) while the team walks
        /// up — same spacing as Level 1's prefill, measured from the stop line. It marches when the team stops.
        /// </summary>
        private void L2PrefillArmy(HordeCrowd crowd)
        {
            float z = L2A_ARMY_PREFILL_FROM;
            while (z < L1_ARMY_SPAWN_Z + L2A_STOP_GAP - L2A_ARMY_EARLY)
            {
                crowd.SpawnBlock(L2A_STOP_Z + z, 1, L1_ARMY_COLS, Level2Arena.LANE_L_MIN + 0.05f, Level2Arena.LANE_L_MAX - 0.05f,
                                 L1_ARMY_MIN_GAP, 0f, ArmyHp(1));
                z += z > L2A_ENTRY_RUSH_Z ? L1_ARMY_MIN_GAP * crowd.EntryRushMul : L1_ARMY_MIN_GAP;
            }
        }

        /// <summary>Right lane: a column of Level 1's "+N" gates (6-9 tiles) that slides toward the team.</summary>
        private static void L2PlusColumn(Transform parent, float worldZ, int step)
        {
            var psm = PowerStripManager.Instance;
            if (psm == null) return;
            var drift = L2Drift.Create(parent, worldZ, L2A_COLUMN_SPEED);
            int tiles = Random.Range(6, 10);
            psm.AddColumn(drift.transform, Level2Arena.LANE_R_CENTER, 0f, (tiles - 1) * 1.6f, step);
        }

        /// <summary>Right lane: the zombie woman (user's Meshy model), big HP, slow waddle at the team.</summary>
        private void L2SpawnWoman(Transform parent, float worldZ, Vector2 slot)
        {
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 7f), 150, 6000);
            // slot: x = side offset inside the lane (also her spot in front of the player), z = a step behind
            L2ZombieWoman.Spawn(parent, new Vector3(Level2Arena.LANE_R_CENTER + slot.x, 0f, worldZ + slot.y), hp, L2A_WOMAN_SPEED,
                                HeroHeight() * 2.7f, slot);
        }

        /// <summary>LEFT lane, one frame: the endless packed army (a row each time it advances one row gap, as in
        /// Level 1), green brutes after the opening, and a red drum inside it every ~7 s.</summary>
        private void L2ArmyTick(HordeCrowd crowd, float walk, float dt)
        {
            l2ArmyT += dt;
            if (crowd != null)
            {
                l2Acc += walk * dt;
                if (l2Acc >= L1_ARMY_MIN_GAP)
                {
                    l2Acc = 0f;
                    L1UpdateMercy();
                    if (l2SkipRows > 0) l2SkipRows--;   // a pocket for the drum that just rolled in
                    else
                    {
                        crowd.SpawnBlock(L1_ARMY_SPAWN_Z, 1, L1_ARMY_COLS, Level2Arena.LANE_L_MIN + 0.05f, Level2Arena.LANE_L_MAX - 0.05f,
                                         L1_ARMY_MIN_GAP, walk, ArmyHp(1));
                        if (++l2Rows % 10 == 0 && l2ArmyT > 10f)
                        {
                            float lz = Level2Arena.LeaderZ;
                            int n = l2ArmyT > 28f ? 3 : 2;
                            for (int g = 0; g < n; g++)
                                crowd.SpawnBrute(new Vector3(Mathf.Lerp(Level2Arena.LANE_L_MIN + 0.45f, Level2Arena.LANE_L_MAX - 0.45f,
                                                                        n == 1 ? 0.5f : g / (float)(n - 1)), 0f, lz + L1_ARMY_SPAWN_Z + 0.5f),
                                                 walk, ArmyHp(L1_BRUTE_HP));
                        }
                    }
                }
            }
            else if (l2Rows++ % 90 == 0) SpawnHordePack(10);

            if (l2ArmyT >= l2NextDrum)
            {
                l2NextDrum = l2ArmyT + L2A_DRUM_EVERY * Random.Range(0.85f, 1.15f);
                L2ExplosiveDrum.Spawn(Level2Arena.Root, new Vector3(Level2Arena.LANE_L_CENTER + Random.Range(-0.5f, 0.5f), 0f,
                                                                     Level2Arena.LeaderZ + L1_ARMY_SPAWN_Z - 0.6f), walk);
                l2SkipRows = 2;
            }
        }

        /// <summary>True if a new "+1" column laid at <paramref name="z"/> would not overlap a zombie woman.</summary>
        private static bool L2ColumnRoomAt(float z)
        {
            float w = L2ZombieWoman.NearestAheadZ(z + 16f, float.MinValue);   // nearest woman below the column's far end
            return w < z - 2f;
        }

        /// <summary>Wooden barrel HP (bullets) = about 3.5 s of the squad's bullet stream.</summary>
        private static int L2BarrelBullets()
        {
            var p = PlayerRunnerController.Instance;
            int shooters = 1 + Mathf.Min(p != null ? p.SquadAllyCount : 0, 6);
            float delay = p != null ? Mathf.Max(0.06f, p.FireRate * PlayerRunnerController.FireRateScale) : 0.12f;
            return Mathf.Clamp(Mathf.RoundToInt(shooters / delay * 0.5f * 3.5f), 15, 90);
        }

        private GameObject L2SpawnBoss()
        {
            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 10f), 800, 12000);
            GameObject boss = SpawnBigMonster(MonsterKind.Tyrant, bossHp, L2LaneBossHitDamage, L1_GIANT_SPEED, Level2Arena.LANE_L_CENTER);
            if (boss == null) return null;
            Vector3 bp = boss.transform.position;
            bp.z = Level2Arena.LeaderZ + 46f;
            boss.transform.position = bp;
            var skin = boss.GetComponent<MonsterSkin>();
            if (skin != null) skin.EnableCharge(1.7f, L2LaneBossHitDamage);
            var bu = boss.GetComponent<MobUnit>();
            if (bu != null) BossHpCounter.Attach(bu, bossHp);
            // a drum right in front of it: blow it as the boss walks past for a big chunk of its HP
            L2ExplosiveDrum.Spawn(Level2Arena.Root, new Vector3(Level2Arena.LANE_L_CENTER, 0f, bp.z - 3f), L1_CROWD_WALK * 0.55f);
            return boss;
        }
    }
}
