using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// LEVEL 3 (content level 4) — "BRIDGE COLLAPSE". Levels 1 and 2 never run any of this.
    ///
    ///  RUN (~40 s, road never stops): the bridge falls apart behind the team. Dodge HOLES in the deck and red
    ///       FALLING-GIRDER zones, shoot the zombie blocks (and the explosive drums standing among them), pick gates.
    ///  FINALE: the deck ends at a broken gap. The Red Devil leaps across, zombies climb up the edge, and a
    ///       countdown runs while the bridge collapses toward the team: kill the boss in time = victory,
    ///       otherwise the whole squad falls with the bridge.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L3_RUN_SPEED = 4.5f;
        private const float L3_EDGE_Z = 200f;          // course distance of the broken end
        private const float L3_STOP_BEFORE = 9f;       // the team stops this far before the broken edge
        private const float L3_BLOCK_SPAWN_AHEAD = 48f;
        private const float L3_CROWD_WALK = 0.35f;     // zombies on the deck shuffle; the road brings them in
        private const float L3_CLIMB_WALK = 1.7f;      // finale: zombies climbing out of the gap walk at the team
        private const float L3_COLLAPSE_TIME = 32f;    // finale countdown

        private enum L3Beat { Gate, Hole, Beam, Block, Drum, Bags }

        private struct L3Step
        {
            public L3Beat kind; public float z, x0, x1, depth; public int rows, cols, brutes;
            public L2GateOp lOp, rOp; public int lN, rN;
            public bool hide;   // Block: zombies crouched behind a sandbag wall (they stand still until it is gone)
            public bool done;
        }

        private List<L3Step> L3Plan()
        {
            var p = new List<L3Step>();
            void Gate(float z, L2GateOp lo, int ln, L2GateOp ro, int rn) => p.Add(new L3Step { kind = L3Beat.Gate, z = z, lOp = lo, lN = ln, rOp = ro, rN = rn });
            void Hole(float z, float x0, float x1, float d = 3f) => p.Add(new L3Step { kind = L3Beat.Hole, z = z, x0 = x0, x1 = x1, depth = d });
            void Beam(float z, float x0, float x1) => p.Add(new L3Step { kind = L3Beat.Beam, z = z, x0 = x0, x1 = x1 });
            void Block(float z, int rows, int cols, float x0, float x1, int brutes = 0, bool hide = false) => p.Add(new L3Step { kind = L3Beat.Block, z = z, rows = rows, cols = cols, x0 = x0, x1 = x1, brutes = brutes, hide = hide });
            void Bags(float z, float x0, float x1) => p.Add(new L3Step { kind = L3Beat.Bags, z = z, x0 = x0, x1 = x1 });
            void Drum(float z, float x) => p.Add(new L3Step { kind = L3Beat.Drum, z = z, x0 = x });

            const float L = -3.4f, R = 3.4f;
            Gate(14f, L2GateOp.Add, 10, L2GateOp.Mul, 2);
            Bags(21f, 0.4f, R - 0.1f);                             // right away: a sandbag wall on the right (first new thing seen)
            Block(23.5f, 2, 4, 0.7f, 2.9f, 0, true);
            Hole(27f, L, -0.25f);                                  // first hole: left half → step right
            Bags(35.5f, -1.9f, 1.9f);                              // sandbag wall in the middle: shoot through or go round
            Block(38f, 3, 5, -1.6f, 1.6f, 0, true);
            Hole(49f, 0.25f, R);                                   // right half → step left
            Beam(58f, -3.0f, -0.2f);                               // girder on the left
            Gate(68f, L2GateOp.Mul, 3, L2GateOp.Div, 2);
            Bags(76.5f, L + 0.1f, -0.3f);                          // left half walled off
            Block(80f, 4, 7, -2.6f, 2.6f, 0, true);
            Drum(79f, 0f);                                         // shoot it among them
            Hole(92f, L, -1.0f, 2.6f); Hole(92f, 1.0f, R, 2.6f);   // twin holes: squeeze through the middle
            Gate(103f, L2GateOp.Gun, 0, L2GateOp.Add, 15);
            Beam(113f, 0.2f, 3.0f);                                // zig-zag girders
            Beam(121f, -3.0f, -0.2f);
            Bags(128f, 0.3f, R - 0.1f);                            // right half walled off (a drum waits behind it)
            Block(133f, 6, 7, -2.7f, 2.7f, 2, true);
            Drum(131f, -1.4f); Drum(131.5f, 1.4f);
            Hole(146f, -1.35f, 1.35f, 3.2f);                       // centre hole: go round it
            Gate(156f, L2GateOp.Mul, 2, L2GateOp.Add, 25);
            Hole(167f, L, -0.3f, 2.6f);                            // zig-zag holes
            Hole(175f, 0.3f, R, 2.6f);
            Bags(182.5f, L + 0.1f, R - 0.1f);                      // last stand: a full-width wall, shoot it down
            Block(186f, 5, 7, -2.7f, 2.7f, 2, true);
            return p;
        }

        // ── LEVEL 3 layout (user's ad refs "BREAK THE HORDE" / "BLAST THE BOSS"; the team holds one spot from the start) ──
        //   left lane  x -1.95..-3.05 : endless blue "+1" columns rolling to the team (Level 1 tiles)
        //   centre     x ±1.15        : the red horde pouring down a red runway between two armored walls (Meshy blocks)
        //   right lane x 1.95..3.05   : an armored HP gate across the lane ("504"); shot down it swings open to the left
        //                               and the golden "+99" tiles parked behind it roll to the team
        //   after ~24 s the giant zombie BRUTE (Meshy + Mixamo) walks out of the horde: blast it → chopper rescue → win
        private const float L3_GATE_Z = 15f;        // walls / HP gate start this far ahead of the team
        private const float L3_CH = 1.15f;          // half-width of the horde channel
        private const float L3_LANE_X = 2.5f;       // centre of the side lanes
        // user: the horde = the same force as Level 1 / Level 2's army (5 abreast, 0.6 m rows, Level 1's walk),
        // walking in from far up the road (beyond the haze) between walls that run all the way up there
        private const float L3_HORDE_WALK = L1_CROWD_WALK;
        private const float L3_HORDE_GAP = L1_ARMY_MIN_GAP;
        private const float L3_HORDE_SPAWN_Z = L1_ARMY_SPAWN_Z;
        private const int   L3_HORDE_COLS = 5;
        private const float L3_GREENS_AT = 5f;      // three big green monsters first (Level 1's, bigger and tougher): they WALK in
                                                    // from the far end of the road (user), so they are sent early
        private const float L3_GREEN_HEIGHT = 2.1f; // × hero height (Level 1 greens are 1.55)
        private const float L3_BRUTE_GAP = 2.5f;    // after the greens are down, then the brute
        private const float L3_REVEAL = 2.5f;       // the packed horde / tile lane fill in over this long at the start
        private bool l3Marching;
        private const float L3_MARCH_DELAY = 1.5f;  // (unused now: the horde starts walking during the run, see L3_MARCH_EARLY)
        private const float L3_MARCH_EARLY = 14f;   // user: no standing wall at the gate — the horde starts walking this far
                                                    // before the team stops (like Level 2's army), so it is already coming
        private const float L3_TILE_SPEED = 2.4f;
        private const float L3_FAR = 42f;           // horde rows and "+1" columns enter this far up the road (in the haze), never pop in near the team

        private const float L3_RUN_STOP = 58f;      // user: like Level 2 — run up the road through gate pairs, stop, then the arena
        private const float L3_RUN_SPEED2 = 4.2f;

        private IEnumerator Level3BridgeRoutine()
        {
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;
            Level2Arena.ArmyMarching = true;
            Level2Arena.Marching = false;                // tile columns wait until the team stops
            PlayerMobVisualController.HoldStill = false; // walks up the road first
            PlayerRunnerController.LateralSpeedScale = Level3Bridge.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);
            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            var psm = PowerStripManager.Instance;

            // the bridge course rolls with the road during the run; the whole arena is laid ON it, past the stop line,
            // so it rides in with the road (like Level 2's parked army) and is right in front of the team when it stops
            var course = L3Course.Build(L3_EDGE_Z);
            Transform cT = course.transform;
            float lz = Level2Arena.LeaderZ;
            float A = L3_RUN_STOP;   // arena origin = where the team will stand (course-local == metres ahead now)

            // ── RUN: tricky gate pairs (user: different values, a little tricky) + small groups to shoot ──
            //   "+15 | x3"   : x3 only pays once the squad is bigger than 7
            //   "x2 | +25"   : +25 beats x2 until the squad is over 25
            //   "GUN++ | x3" : firepower or numbers?
            L2MathGatePair.Build(cT, 14f, L2GateOp.Add, 15, L2GateOp.Mul, 3);
            L2MathGatePair.Build(cT, 30f, L2GateOp.Mul, 2, L2GateOp.Add, 25);
            L2MathGatePair.Build(cT, 46f, L2GateOp.Gun, 0, L2GateOp.Mul, 3);
            if (crowd != null)
            {
                crowd.SpawnBlock(22f, 2, 4, 0.4f, 2.4f, 0.7f, 0f, 1);     // right group between gates 1 and 2
                crowd.SpawnBlock(38f, 2, 4, -2.4f, -0.4f, 0.7f, 0f, 1);   // left group between gates 2 and 3
            }

            // ── the arena, laid past the stop line ──
            L3GateBlocks.Build(cT, lz + A + L3_GATE_Z, L3_CH, L3_HORDE_SPAWN_Z + 4f - L3_GATE_Z);
            l3Marching = false;
            if (crowd != null)
                // parked from the gate to the far end, spaced like Level 1's prefilled army (wider where it jogs in)
                for (float z = L3_GATE_Z + 0.5f; z < L3_HORDE_SPAWN_Z; z += z > crowd.EntryRushZ ? L3_HORDE_GAP * crowd.EntryRushMul : L3_HORDE_GAP)
                    crowd.SpawnBlock(A + z, 1, L3_HORDE_COLS, -L3_CH + 0.1f, L3_CH - 0.1f, L3_HORDE_GAP, 0f, ArmyHp(1));

            // right lane: HP gate, golden "+99" tiles waiting behind it
            int gateHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 5f), 120, 4000);
            var hpGate = L3HpGate.Build(cT, lz + A + L3_GATE_Z, L3_CH + L3GateBlocks.BLOCK_W, 3.05f, gateHp, L3GateBlocks.Metal, L3GateBlocks.Hazard);
            var bonus = new GameObject("L3_GoldTiles").transform;
            bonus.SetParent(cT, true);
            bonus.position = new Vector3(0f, 0f, lz + A + L3_GATE_Z + 1.6f);
            if (psm != null) for (int i = 0; i < 4; i++) psm.AddTile(bonus, new Vector3(L3_LANE_X, 0f, i * 1.6f), 99);
            bool bonusRolling = false;

            // left lane: blue "+1" columns from mid-arena back into the haze (they roll once the team stops)
            int columnStep = 0;
            Transform lastColumn = null;
            float lastColumnLen = 0f;
            void NextColumn(float worldZ)
            {
                if (psm == null) return;
                int tiles = Random.Range(7, 11);
                var drift = L2Drift.Create(cT, worldZ, L3_TILE_SPEED);
                psm.AddColumn(drift.transform, -L3_LANE_X, 0f, (tiles - 1) * 1.6f, columnStep++);
                L3GrowIn.AddToChildren(drift.transform, Level2Arena.LeaderZ + L3_FAR, L3_REVEAL / (L3_FAR - 14f));
                lastColumn = drift.transform;
                lastColumnLen = (tiles - 1) * 1.6f;
            }
            while (lastColumn == null || lastColumn.position.z + lastColumnLen < lz + A + L3_FAR)
                NextColumn(lastColumn != null ? lastColumn.position.z + lastColumnLen + 1.6f : lz + A + 14f);

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            // the horde: a full row out of the far end each time the last one has moved a row gap
            // (Level 1's army: same rows, squad-scaled HP, green brute pairs every 10th row)
            var hordeFeed = new ArmyFeed();
            void HordeTick(float hdt)
            {
                if (crowd == null) return;
                ArmyTick(hordeFeed, crowd, hdt, L3_HORDE_SPAWN_Z, -L3_CH + 0.1f, L3_CH - 0.1f, L3_HORDE_WALK, int.MaxValue);
            }

            // ── RUN loop ──
            L1SetRoadSpeed(L3_RUN_SPEED2);
            ui?.ShowMultiplierPop("PICK THE BEST GATE!");
            while (isSpawningActive)
            {
                if (L1Paused()) { yield return null; continue; }
                float left = cT.position.z + A - Level2Arena.LeaderZ;
                ui?.UpdateWaveProgress(Mathf.Lerp(0f, 0.3f, 1f - Mathf.Clamp01(left / A)));
                // a little before the team gets there, the horde starts walking out of the gate
                if (!l3Marching && left <= L3_MARCH_EARLY) { l3Marching = true; crowd?.StartMarch(L3_HORDE_WALK); }
                if (l3Marching) HordeTick(Time.deltaTime);
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(L3_RUN_SPEED2, Mathf.Max(1.2f, left * 1.3f)));   // eases to a stop
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── STOP: hold the spot, the arena starts ──
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level3Bridge.HOLD_LATERAL_SPEED;
            Level2Arena.Marching = true;
            lz = Level2Arena.LeaderZ;
            Transform root = Level2Arena.Root;
            ui?.ShowMultiplierPop("BREAK THE HORDE!");
            bool marching = false, bruteOut = false, won = false;
            float t = 0f;
            L3ZombieBrute brute = null;
            L3Helicopter heli = null;
            int stage = 0;
            float greensAt = 0f, bruteAt = 0f;
            List<GameObject> greens = null;
            while (isSpawningActive)
            {
                if (L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                if (!Level2Arena.Running) { yield return null; continue; }   // waits for the swipe
                t += dt;
                if (!marching)
                {
                    // normally already walking since the run (L3_MARCH_EARLY); otherwise start right away
                    marching = true;
                    if (!l3Marching) { l3Marching = true; crowd?.StartMarch(L3_HORDE_WALK); }
                }
                lz = Level2Arena.LeaderZ;

                // horde: a full row out of the far end of the channel each time the last one has moved a row gap
                if (marching) HordeTick(dt);

                // left lane: next "+1" column queued right behind the last one
                if (lastColumn == null || lastColumn.position.z + lastColumnLen < lz + L3_FAR)
                    NextColumn(lastColumn != null ? lastColumn.position.z + lastColumnLen + 1.6f : lz + L3_FAR);

                // right lane: the gate is down → the gold tiles roll in
                if (!bonusRolling && hpGate != null && hpGate.IsOpen)
                {
                    bonusRolling = true;
                    bonus.gameObject.AddComponent<L2Drift>().speed = L3_TILE_SPEED * 1.3f;
                }

                // first three big green monsters, then (when they are down) the brute
                if (stage == 0 && t >= L3_GREENS_AT)
                {
                    stage = 1;
                    greensAt = t;
                    ui?.ShowMultiplierPop("MONSTERS COMING!");
                    greens = L3SpawnGreens(lz);
                }
                else if (stage == 1 && (L3AllDown(greens) || t >= greensAt + 60f))   // they need ~30 s to walk in
                {
                    stage = 2;
                    bruteAt = t + L3_BRUTE_GAP;
                }
                else if (stage == 2 && !bruteOut && t >= bruteAt)
                {
                    stage = 3;
                    bruteOut = true;
                    ui?.ShowMultiplierPop("BLAST THE BOSS!");
                    // the last monster is MUCH stronger: ~25 s of the squad's whole fire, heavier punches
                    int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 25f), 3000, 40000);
                    // walks in all the way from the far end of the road
                    brute = L3ZombieBrute.Spawn(root, new Vector3(0f, 0f, lz + L3_FAR), bossHp, 1.8f, HeroHeight() * 3.2f);
                    heli = L3Helicopter.Spawn(new Vector3(3.8f, 6.5f, lz + L3_GATE_Z + 12f), new Vector3(30f, 16f, lz + L3_GATE_Z + 45f));
                }
                ui?.UpdateWaveProgress(bruteOut ? 0.85f : stage >= 1 ? 0.7f : 0.7f * Mathf.Clamp01(t / L3_GREENS_AT));
                if (bruteOut && (brute == null || brute.IsDead))
                {
                    won = true;
                    crowd?.KillInRadius(new Vector3(0f, 0f, lz + 20f), 80f);
                    break;
                }
                yield return null;
            }
            if (!isSpawningActive || !won) yield break;
            yield return L1WaitActive(1.6f);   // the blast + the brute's death fall
            if (!isSpawningActive) yield break;

            // RESCUE: the chopper comes in low over the team, drops the rope, then lifts off
            ui?.UpdateWaveProgress(1f);
            if (heli != null)
            {
                heli.BeginRescue(leader != null ? leader.transform.position : new Vector3(0f, 0f, Level2Arena.LeaderZ));
                float wait = 0f;
                while (isSpawningActive && heli != null && !heli.RescueDone && wait < 4f)
                {
                    if (!L1Paused()) wait += Time.deltaTime;
                    yield return null;
                }
                if (!isSpawningActive) yield break;
                yield return L3LiftSquad(heli);
                ui?.ShowMultiplierPop("RESCUED!");
                yield return L1WaitActive(0.4f);
                if (heli != null) heli.Leave();
                yield return L1WaitActive(1.4f);
            }
            else yield return L1WaitActive(1.0f);
            if (isSpawningActive && leader != null && !leader.IsDead)
                ui?.TriggerVictory();
        }

        /// <summary>The packed horde fills the road from the far end toward the gate over L3_REVEAL seconds
        /// (each row grows in), so nothing pops up all at once when the level opens.</summary>
        private IEnumerator L3RevealHorde(HordeCrowd crowd)
        {
            int rows = Mathf.CeilToInt((L3_FAR - L3_GATE_Z - 0.5f) / L3_HORDE_GAP), done = 0;
            float t = 0f;
            while (done < rows && isSpawningActive)
            {
                t += Time.deltaTime;
                int want = Mathf.Min(rows, Mathf.CeilToInt(rows * t / L3_REVEAL));
                for (; done < want; done++)
                    crowd.SpawnBlock(L3_FAR - done * L3_HORDE_GAP, 1, L3_HORDE_COLS, -L3_CH + 0.1f, L3_CH - 0.1f, L3_HORDE_GAP,
                                     l3Marching ? L3_HORDE_WALK : 0f, ArmyHp(1));
                yield return null;
            }
        }

        /// <summary>Three of Level 1's green monsters, bigger and tougher, out of the horde channel in a V.</summary>
        private List<GameObject> L3SpawnGreens(float lz)
        {
            var list = new List<GameObject>();
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 6f), 200, 3500);
            for (int g = 0; g < 3; g++)
            {
                float side = g - 1f;
                GameObject go = SpawnBigMonster(MobControl.Level.MonsterKind.Brute, hp, L1_GREEN_DAMAGE + 1, L1_GIANT_SPEED, side * 0.75f, L3_GREEN_HEIGHT);
                if (go == null) continue;
                // far up the road (in the haze), walking in behind the horde — never popping up near the team
                go.transform.position = new Vector3(side * 0.75f, 0f, lz + L3_FAR + Mathf.Abs(side) * 1.6f);
                go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
                var skin = go.GetComponent<MobControl.Level.MonsterSkin>();
                if (skin != null) skin.EnableCharge(L1_GREEN_SPEED * 0.9f, L1_GREEN_DAMAGE + 1, side * 0.9f);
                var gu = go.GetComponent<MobUnit>();
                if (gu != null) BossHpCounter.Attach(gu, hp);
                list.Add(go);
            }
            return list;
        }

        private static bool L3AllDown(List<GameObject> list)
        {
            if (list == null) return true;
            foreach (var go in list)
            {
                if (go == null || !go.activeInHierarchy) continue;
                var mu = go.GetComponent<MobUnit>();
                if (mu != null && !mu.IsDead) return false;
            }
            return true;
        }

        /// <summary>RESCUE: the leader and every soldier stop, walk under the rope and climb it into the chopper.</summary>
        private IEnumerator L3LiftSquad(L3Helicopter heli)
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null || heli == null) yield break;
            var bodies = new List<Transform> { leader.transform };
            foreach (var a in leader.SquadAllies) if (a != null) { a.enabled = false; bodies.Add(a.transform); }
            Level3Bridge.LiftedLeader = leader;
            Level3Bridge.LiftedLeaderScale = leader.transform.localScale;
            leader.enabled = false;
            int n = bodies.Count;
            var from = new Vector3[n];
            var scale0 = new Vector3[n];
            for (int i = 0; i < n; i++) { from[i] = bodies[i].position; scale0[i] = bodies[i].localScale; }
            float stagger = Mathf.Min(0.09f, 1.6f / Mathf.Max(1, n));
            const float WALK = 0.45f, CLIMB = 0.9f;
            float total = WALK + CLIMB + stagger * n, t = 0f;
            while (t < total + 0.1f && isSpawningActive)
            {
                t += Time.deltaTime;
                Vector3 top = heli != null ? heli.RopeTopWorld : from[0] + Vector3.up * 5f;
                Vector3 bottom = new Vector3(top.x, 0f, top.z);
                for (int i = 0; i < n; i++)
                {
                    if (bodies[i] == null) continue;
                    float lt = t - i * stagger;
                    if (lt <= 0f) continue;
                    if (lt < WALK) bodies[i].position = Vector3.Lerp(from[i], bottom + (from[i] - bottom).normalized * 0.2f, lt / WALK);
                    else
                    {
                        float k = Mathf.Clamp01((lt - WALK) / CLIMB);
                        bodies[i].position = Vector3.Lerp(bottom, top, k * k * (3f - 2f * k));
                        bodies[i].localScale = scale0[i] * (1f - Mathf.Clamp01((k - 0.75f) / 0.25f));   // in through the door
                    }
                }
                yield return null;
            }
        }

        /// <summary>A packed block of red zombies standing on the deck (+ green brutes), <paramref name="ahead"/> m up the road.</summary>
        private void L3SpawnBlock(HordeCrowd crowd, float ahead, L3Step s)
        {
            if (crowd == null) { SpawnHordePack(s.rows * s.cols, ahead); return; }
            float walk = s.hide ? 0f : L3_CROWD_WALK;   // crouched behind a sandbag wall: they don't walk through it
            crowd.SpawnBlock(ahead, s.rows, s.cols, s.x0, s.x1, 0.55f, walk, 1);
            float lz = Level2Arena.LeaderZ;
            for (int g = 0; g < s.brutes; g++)
                crowd.SpawnBrute(new Vector3(Mathf.Lerp(s.x0 + 0.5f, s.x1 - 0.5f, s.brutes == 1 ? 0.5f : g / (float)(s.brutes - 1)), 0f,
                                             lz + ahead - 0.8f), walk, L1_BRUTE_HP);
        }

        /// <summary>Chunks of deck dropping away behind the team (near the bottom edge of the screen).</summary>
        private static void L3CollapseBehind(float zBehind, float size)
        {
            if (Level3Bridge.STABLE_ROAD) return;   // stable road: no deck chunks dropping away
            float lz = Level2Arena.LeaderZ;
            Vector3 at = new Vector3(Random.Range(-3.3f, 3.3f), 0f, lz + zBehind + Random.Range(-1.2f, 0.4f));
            L3FallChunk.Spawn(at, Random.Range(0.35f, 0.75f) * size, new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(-0.5f, 0.8f), 0f));
        }

        private GameObject L3SpawnBoss(float edgeAhead)
        {
            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 11f), 900, 14000);
            GameObject boss = SpawnBigMonster(MonsterKind.Tyrant, bossHp, L2LaneBossHitDamage, 0f, 0f);
            if (boss == null) return null;
            boss.transform.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + edgeAhead + 10.5f);   // far side of the gap
            boss.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            var bu = boss.GetComponent<MobUnit>();
            if (bu != null) BossHpCounter.Attach(bu, bossHp);
            // charge mode now (it grows in on the far side); the leap below carries it over the gap
            var skin = boss.GetComponent<MonsterSkin>();
            if (skin != null) skin.EnableCharge(1.6f, L2LaneBossHitDamage);
            return boss;
        }

        /// <summary>The boss jumps the gap: a big arc from the far side onto the team's side, lands with a quake.</summary>
        private IEnumerator L3BossLeap(GameObject boss, float edgeAhead)
        {
            if (boss == null) yield break;
            yield return L1WaitActive(0.8f);
            var ui = ZombieRunnerUIManager.Instance;
            ui?.ShowMultiplierPop("FINAL BOSS!");
            float lz = Level2Arena.LeaderZ;
            Vector3 from = boss.transform.position; from.y = 0f;
            Vector3 to = new Vector3(0f, 0f, lz + edgeAhead - 2.2f);
            const float DUR = 1.1f;
            float t = 0f;
            while (t < DUR && boss != null && isSpawningActive)
            {
                if (!L1Paused()) t += Time.deltaTime;
                float k = Mathf.Clamp01(t / DUR);
                Vector3 p = Vector3.Lerp(from, to, k);
                p.y = Mathf.Sin(k * Mathf.PI) * 4.5f;
                boss.transform.position = p;
                yield return null;
            }
            if (boss == null) yield break;
            boss.transform.position = to;
            L3FallChunk.Burst(to, 10, 1.6f);
            HordeCrowd.Instance?.KillInRadius(to, 1.6f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(to);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.5f);
        }
    }
}
