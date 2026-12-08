using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// World 2 — Level 10 "RUINED HIGHWAY" (content level 11), after the user's reference video (4 Dec 2026).
    /// No intro; the squad holds the open ground at the near end of a three-lane highway (it side-steps between lanes):
    ///   LEFT   endless blue "+1" stretches roll in; a cracked concrete pillar (HP) leads them now and then and holds
    ///          them back until it is shot to rubble.
    ///   MIDDLE a huge red army carpet, never breaking, marching in out of the dust haze; big red brutes in it.
    ///          BOSSES walk down through it at one steady pace: the BRUTE, later the RED MUTANT (final).
    ///   RIGHT  a giant fallen fuel tank (HP) blocks golden "+99" tiles. Blow it up (it takes the army next to it)
    ///          and the "+99" roll to the squad; the next tank comes in from the haze with its own "+99".
    /// Final boss down = victory. Art + pieces: Level/Level10Ruins.cs.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L10_BRIDGE_END = 150f;
        private const float L10_BARRIER_FROM = 9f;      // lanes' open end: blockers stop here, open ground in front
        private const float L10_BLOCK_STOP = 9.6f;      // m ahead of the squad where a pillar / tank holds
        private const float L10_TILE_DRIFT = 1.5f;      // both tile lanes roll in at this pace
        private const float L10_ARMY_WALK = 2.6f;
        private const float L10_ARMY_FROM = 16f;        // first row of the army at the start
        private const float L10_ARMY_AHEAD = 100f;      // deep in the dust haze: they walk out of it, never pop in
        private const int L10_ARMY_CAP = 820;
        private const float L10_BRUTE_FROM = 10f, L10_BRUTE_EVERY = 5f;
        private const float L10_BOSS1_AT = 12f;         // s after the swipe
        private const float L10_BOSS2_GAP = 4f;         // after the first boss is down (or at L10_BOSS2_LATEST)
        private const float L10_BOSS2_LATEST = 46f;
        private const float L10_BOSS_WALK = 2.0f;       // one steady pace, the whole way
        private const float L10_PILLAR_EVERY = 3;       // every 3rd "+1" stretch is led by a pillar
        private const int L10_GOLD_VALUE = 99;
        private const float L10_SLOW_START = 10f;       // s after the swipe the red army walks slowly...
        private const float L10_SLOW_SCALE = 0.45f;     // ...at this share of its normal pace
        private const float L10_SLOW_RAMP = 1.5f;       // then eases back up to full speed over this long

        // ── World 2, Level 11 "CASTLE GATE" (content 12), castle = true. Art + pieces: Level/Level11Castle.cs ──
        // Same play as Level 10 at a castle by moonlight: the army pours out of the castle gate; spiked BARRICADES
        // (not pillars) hold the "+1"; an enemy CANNON cart (not a fuel tank) guards golden "+50" — capture it and
        // the wall cannons shell the army. HORDE RUSH waves; bosses LEAP DOWN from the wall:
        // BRUTE → GREEN MUTANT → TWIN BOSSES = victory.
        private static readonly float[] L11_RUSH_AT = { 30f, 66f };   // s after the swipe
        private const float L11_RUSH_TIME = 5f;
        private const float L11_RUSH_SCALE = 1.6f;      // army pace during a rush
        private const float L11_BOSS2_LATEST = 42f;     // green mutant (or 4 s after the brute is down)
        private const float L11_BOSS3_LATEST = 78f;     // the twin bosses (or 4 s after the green mutant is down)
        private const int L11_GOLD_VALUE = 50;
        private const float L11_VOLLEY_DELAY = 0.8f;    // s between the cannon cart falling and the wall firing
        private const int L11_VOLLEY_SHOTS = 3;         // per wall cannon (4 cannons)

        private IEnumerator Level10RuinsRoutine(bool castle = false)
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
            hCrowd.EnsureBakedRigged("Level9/RedEnemy", 1f);   // the same red army as Level 9
            Level9Jungle.ResetRun();
            Level10Ruins.ResetRun();
            Level11Castle.ResetRun();
            // Level 11: a cannon cart shot down queues a volley from the wall cannons (fired from the loop below)
            int volleysQueued = 0;
            float volleyWait = -1f;
            J10Blocker.OnCannonBroken = castle ? (System.Action<J10Blocker>)(b => volleysQueued++) : null;

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level9Jungle.HOLD_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -3.8f; crowd.ClampMaxX = 3.8f; crowd.EntryRushZ = 52f; }

            float startZ = Level2Arena.LeaderZ;
            Transform course = J9Course.Build(startZ).transform;
            float dps = L1Dps();
            var psm = PowerStripManager.Instance;

            // ── the highway, laid out before the swipe ──
            if (castle) Level11Castle.BuildCastle(course, -16f, L10_BRIDGE_END, L10_BARRIER_FROM);   // Level 11: the castle approach
            else Level10Ruins.BuildHighway(course, -16f, L10_BRIDGE_END, L10_BARRIER_FROM);

            // LEFT lane: "+1" stretches; RIGHT lane: tank + golden "+99" behind it
            var leftLane = new List<J10Drift>();
            var rightLane = new List<J10Drift>();
            J10Blocker tank = null;
            int leftStretches = 0, tanks = 0;

            float Tail(List<J10Drift> lane, float floorZ)
            {
                float t = floorZ;
                for (int i = lane.Count - 1; i >= 0; i--)
                {
                    if (lane[i] == null) { lane.RemoveAt(i); continue; }
                    t = Mathf.Max(t, lane[i].TailZ);
                }
                return t;
            }
            void AddPlus(float worldZ, bool growIn)
            {
                if (psm == null) return;
                leftStretches++;
                bool pillar = leftStretches % (int)L10_PILLAR_EVERY == 1;   // the 1st, 4th, 7th ... stretch has a pillar in front
                if (pillar)
                {
                    int php = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * (1.6f + 0.5f * (leftStretches / 3))), 40, 3500);
                    J10Blocker.Build(course, castle ? J10Blocker.Kind.Barricade : J10Blocker.Kind.Pillar, Level10Ruins.LANE_L_X, worldZ, php, L10_TILE_DRIFT, L10_BLOCK_STOP, growIn);
                    worldZ += 1.6f;
                }
                // Level 11: shorter stretches between barricades
                float len = castle ? Random.Range(8f, 12f) : Random.Range(12f, 20f);
                var d = J10Drift.Create(course, Level10Ruins.LANE_L_X, worldZ, L10_TILE_DRIFT, len);
                psm.AddColumn(d.transform, Level10Ruins.LANE_L_X, 0f, len, leftStretches > 4 ? 2 : 1, leftStretches > 2);
                if (growIn) L3GrowIn.AddToChildren(d.transform, worldZ + len, 0.015f);
                leftLane.Add(d);
            }
            void AddTank(float worldZ, bool growIn)
            {
                if (psm == null) return;
                tanks++;
                // Level 11: an enemy cannon cart (a bit softer than a tank: capturing it turns the wall cannons)
                int thp = castle ? Mathf.Clamp(Mathf.RoundToInt(L1Dps() * (2.8f + 2.0f * (tanks - 1))), 60, 7000)
                               : Mathf.Clamp(Mathf.RoundToInt(L1Dps() * (3.5f + 2.5f * (tanks - 1))), 80, 9000);
                tank = J10Blocker.Build(course, castle ? J10Blocker.Kind.Cannon : J10Blocker.Kind.Tank, Level10Ruins.LANE_R_X, worldZ, thp, L10_TILE_DRIFT, L10_BLOCK_STOP, growIn);
                int n = tanks == 1 ? 3 : 4;
                const float pitch = 1.7f;
                var d = J10Drift.Create(course, Level10Ruins.LANE_R_X, worldZ + 2.6f, L10_TILE_DRIFT, (n - 1) * pitch);
                for (int i = 0; i < n; i++) psm.AddTile(d.transform, new Vector3(Level10Ruins.LANE_R_X, 0f, i * pitch), castle ? L11_GOLD_VALUE : L10_GOLD_VALUE);
                if (growIn) L3GrowIn.AddToChildren(d.transform, worldZ + 2.6f + n * pitch, 0.015f);
                rightLane.Add(d);
            }

            // first pieces are already standing in their lanes (pillar + tank at the lane ends)
            AddPlus(startZ + L10_BLOCK_STOP + 0.5f, false);
            while (Tail(leftLane, 0f) < startZ + 70f) AddPlus(Tail(leftLane, 0f) + 2.2f, false);
            AddTank(startZ + L10_BLOCK_STOP + 0.9f, false);

            // MIDDLE: the red army already fills its runway down the highway (it marches on the swipe)
            if (crowd != null)
                for (float z = L10_ARMY_FROM; z <= L10_ARMY_AHEAD;
                     z += z > crowd.EntryRushZ ? L1_ARMY_MIN_GAP * crowd.EntryRushMul : L1_ARMY_MIN_GAP)
                    crowd.SpawnBlock(z, 1, Level10Ruins.ARMY_COLS, Level10Ruins.ARMY_MIN_X, Level10Ruins.ARMY_MAX_X, L1_ARMY_MIN_GAP, 0f, ArmyHp(1), false);

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop(castle ? "STORM THE CASTLE!\n<size=55%>CAPTURE THE CANNONS</size>" : "BREAK THROUGH!\n<size=55%>FREE THE +99</size>");
            // the swipe starts the endless road at the level's run speed: this level STANDS (the squad holds the near end)
            L1SetRoadSpeed(0f);
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;
            crowd?.StartMarch(L10_ARMY_WALK);
            if (crowd != null) crowd.WalkScale = L10_SLOW_SCALE;

            var feed = new ArmyFeed();
            float elapsed = 0f, shown = 0f, brutesT = 0f, boss1DownAt = -1f, boss2DownAt = -1f, rushLeft = 0f;
            int rushes = 0;
            L3ZombieBrute boss1 = null, boss2 = null, boss3 = null, boss4 = null;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();
                if (Level2Arena.RoadSpeed > 0.01f) L1SetRoadSpeed(0f);   // nothing may start the road rolling again
                // slow start: the red army walks at L10_SLOW_SCALE for the first 10 s, then eases up to full pace
                float walkScale = Mathf.Lerp(L10_SLOW_SCALE, 1f, Mathf.Clamp01((elapsed - L10_SLOW_START) / L10_SLOW_RAMP));
                // Level 11: HORDE RUSH, the army charges for a few seconds with a pair of brutes up front
                if (castle)
                {
                    if (rushes < L11_RUSH_AT.Length && elapsed >= L11_RUSH_AT[rushes])
                    {
                        rushes++;
                        rushLeft = L11_RUSH_TIME;
                        ui?.ShowMultiplierPop("HORDE RUSH!");
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                        Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
                        if (crowd != null)
                        {
                            int rHp = ArmyHp(5);
                            float rz = Level2Arena.LeaderZ + 34f;   // inside the army, close enough to matter
                            crowd.SpawnBrute(new Vector3(-1.0f, 0f, rz), L10_ARMY_WALK, rHp);
                            crowd.SpawnBrute(new Vector3(1.0f, 0f, rz + 0.8f), L10_ARMY_WALK, rHp);
                        }
                    }
                    if (rushLeft > 0f)
                    {
                        rushLeft -= dt;
                        // eases in/out over its first and last half second
                        float k = Mathf.Clamp01(Mathf.Min(L11_RUSH_TIME - rushLeft, rushLeft) / 0.5f);
                        walkScale *= Mathf.Lerp(1f, L11_RUSH_SCALE, k);
                    }
                }
                if (crowd != null) crowd.WalkScale = walkScale;
                // rows are fed at the army's real pace, so the carpet stays as dense as before
                ArmyTick(feed, crowd, dt * walkScale, L10_ARMY_AHEAD, Level10Ruins.ARMY_MIN_X, Level10Ruins.ARMY_MAX_X, L10_ARMY_WALK, L10_ARMY_CAP, Level10Ruins.ARMY_COLS);

                // big red brutes in the army, in pairs
                if (crowd != null && elapsed >= L10_BRUTE_FROM && (brutesT -= dt) <= 0f)
                {
                    brutesT = L10_BRUTE_EVERY;
                    int bHp = ArmyHp(6);
                    crowd.SpawnBrute(new Vector3(Level10Ruins.ARMY_MIN_X + 0.6f, 0f, Level2Arena.LeaderZ + L10_ARMY_AHEAD), L10_ARMY_WALK, bHp);
                    crowd.SpawnBrute(new Vector3(Level10Ruins.ARMY_MAX_X - 0.6f, 0f, Level2Arena.LeaderZ + L10_ARMY_AHEAD + 0.8f), L10_ARMY_WALK, bHp);
                }

                // keep both tile lanes fed from far up (inside the haze, growing in)
                float lz = Level2Arena.LeaderZ;

                // Level 11: a cannon cart was captured — "FIRE!", then every wall cannon shells the army
                if (castle && volleysQueued > 0)
                {
                    if (volleyWait < 0f)
                    {
                        volleyWait = L11_VOLLEY_DELAY;
                        ui?.ShowMultiplierPop("CANNON CAPTURED!\n<size=55%>FIRE!</size>");
                    }
                    volleyWait -= dt;
                    if (volleyWait < 0f)
                    {
                        volleysQueued--;
                        Level11Castle.FireVolley(lz + 13f, lz + 52f, L11_VOLLEY_SHOTS);
                    }
                }
                if (psm != null && Tail(leftLane, float.MinValue) < lz + 72f)
                    AddPlus(Mathf.Max(lz + 76f, Tail(leftLane, float.MinValue) + 2.2f), true);
                // (Level 11: the next cannon cart rolls out of its arch, just in front of the castle wall)
                if (psm != null && (tank == null || tank.IsBroken) && Tail(rightLane, float.MinValue) < lz + 40f)
                    AddTank(Mathf.Max(lz + (castle ? 73f : 78f), Tail(rightLane, float.MinValue) + 4f), true);

                // BOSSES down the middle of the army, one steady pace
                if (boss1 == null && elapsed >= L10_BOSS1_AT)
                {
                    L3ZombieBrute.ModelFolder = "Level9/BossBrute";
                    boss1 = L3ZombieBrute.Spawn(course, new Vector3(0f, 0f, lz + 82f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 10f), 500, 14000), L10_BOSS_WALK, 3.8f);
                    boss1.FarSpeedMul = 1f;
                    boss1.FinalBoss = false;
                    boss1.MinSpotX = -2.6f; boss1.MaxSpotX = 2.6f;
                    if (castle) J11Leap.Begin(boss1, 0f);   // Level 11: leaps down from the castle wall
                    ui?.ShowMultiplierPop("BRUTE BOSS!");
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                }
                if (boss1 != null && boss1.IsDead && boss1DownAt < 0f) boss1DownAt = elapsed;
                if (castle)
                {
                    // Level 11 stage 2: the GREEN MUTANT
                    if (boss1 != null && boss2 == null &&
                        ((boss1DownAt >= 0f && elapsed >= boss1DownAt + L10_BOSS2_GAP) || elapsed >= L11_BOSS2_LATEST))
                    {
                        L3ZombieBrute.ModelFolder = "Level9/BossMutantGreen";
                        boss2 = L3ZombieBrute.Spawn(course, new Vector3(0f, 0f, lz + 82f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 12f), 700, 16000), L10_BOSS_WALK, 4.2f);
                        boss2.FarSpeedMul = 1f;
                        boss2.FinalBoss = false;
                        boss2.MinSpotX = -2.6f; boss2.MaxSpotX = 2.6f;
                        J11Leap.Begin(boss2, 0f);
                        ui?.ShowMultiplierPop("MUTANT BOSS!");
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                    }
                    if (boss2 != null && boss2.IsDead && boss2DownAt < 0f) boss2DownAt = elapsed;
                    // stage 3: TWIN BOSSES side by side, the red mutant and a brute
                    if (boss2 != null && boss3 == null &&
                        ((boss2DownAt >= 0f && elapsed >= boss2DownAt + L10_BOSS2_GAP) || elapsed >= L11_BOSS3_LATEST))
                    {
                        L3ZombieBrute.ModelFolder = "Level9/BossMutantRed";
                        boss3 = L3ZombieBrute.Spawn(course, new Vector3(-1.3f, 0f, lz + 82f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 11f), 700, 15000), L10_BOSS_WALK, 4.4f);
                        boss3.FarSpeedMul = 1f;
                        boss3.SpotOffset = new Vector2(-1.3f, 0.4f);
                        boss3.MinSpotX = -2.6f; boss3.MaxSpotX = 2.6f;
                        L3ZombieBrute.ModelFolder = "Level9/BossBrute";
                        boss4 = L3ZombieBrute.Spawn(course, new Vector3(1.3f, 0f, lz + 83.5f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 9f), 600, 13000), L10_BOSS_WALK, 3.8f);
                        boss4.FarSpeedMul = 1f;
                        boss4.SpotOffset = new Vector2(1.3f, 0f);
                        boss4.MinSpotX = -2.6f; boss4.MaxSpotX = 2.6f;
                        J11Leap.Begin(boss3, -1.3f);
                        J11Leap.Begin(boss4, 1.3f);
                        ui?.ShowMultiplierPop("TWIN BOSSES!");
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                        Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.35f);
                    }
                    // the last of the twins down = the "level done" sting
                    if (boss3 != null && boss4 != null)
                    {
                        if (boss3.IsDead && !boss4.IsDead) boss4.FinalBoss = true;
                        else if (boss4.IsDead && !boss3.IsDead) boss3.FinalBoss = true;
                        else if (!boss3.IsDead && !boss4.IsDead) { boss3.FinalBoss = false; boss4.FinalBoss = false; }
                        if (boss3.IsDead && boss4.IsDead) break;
                    }

                    float p3 = boss3 != null ? 0.68f + 0.3f * (1f - 0.5f * (boss3.HpRatio + boss4.HpRatio))
                             : boss2 != null ? 0.4f + 0.28f * (1f - boss2.HpRatio)
                             : boss1 != null ? 0.12f + 0.28f * (1f - boss1.HpRatio)
                             : 0.12f * Mathf.Clamp01(elapsed / L10_BOSS1_AT);
                    shown = Mathf.Max(shown, p3);
                    ui?.UpdateWaveProgress(shown);
                    yield return null;
                    continue;
                }
                if (boss1 != null && boss2 == null &&
                    ((boss1DownAt >= 0f && elapsed >= boss1DownAt + L10_BOSS2_GAP) || elapsed >= L10_BOSS2_LATEST))
                {
                    L3ZombieBrute.ModelFolder = "Level9/BossMutantRed";
                    boss2 = L3ZombieBrute.Spawn(course, new Vector3(0f, 0f, lz + 82f), Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 16f), 900, 22000), L10_BOSS_WALK, 4.4f);
                    boss2.FarSpeedMul = 1f;
                    boss2.MinSpotX = -2.6f; boss2.MaxSpotX = 2.6f;
                    ui?.ShowMultiplierPop("MUTANT BOSS!");
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
                    Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.3f);
                }
                if (boss2 != null && boss2.IsDead) break;

                float p = boss2 != null ? 0.5f + 0.48f * (1f - boss2.HpRatio)
                        : boss1 != null ? 0.15f + 0.35f * (1f - boss1.HpRatio)
                        : 0.15f * Mathf.Clamp01(elapsed / L10_BOSS1_AT);
                shown = Mathf.Max(shown, p);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (crowd != null) crowd.WalkScale = 1f;
            J10Blocker.OnCannonBroken = null;
            if (!isSpawningActive) yield break;

            // ── ENDING ──
            yield return L6SweepHorde(crowd, 0.8f);
            ui?.ShowMultiplierPop(castle ? "CASTLE GATE CLEARED!" : "RUINED HIGHWAY CLEARED!");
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
    }
}
