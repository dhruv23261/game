using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 4 "HAUNTED GRAVEYARD" (content level 5). Art + objects live in Level4Graveyard.cs.
    ///   INTRO  (user's design, 28 Nov 2026 — no run, no gates): a helicopter flies in over the crypt, the squad
    ///          jumps out with a flip and lands guns up; the dead CRAWL OUT OF THE GROUND all around at once.
    ///          A thin side lane on the right: an upright barrel, then a gate to break; behind it captive soldiers
    ///          (they run to the squad when it falls) and "+N" / "-N" tiles that roll in.
    ///   ACT 2  the crypt: hold the line while the dead walk out of the mausoleum, "+1" lane left,
    ///          two side graves that keep opening.
    ///   ACT 3  THE GRAVE LORD: bone eruptions, raises the dead, soul-candle shield twice. He falls → victory.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L4G_RUN_SPEED = 4.2f;
        private const float L4G_ARENA_Z = 110f;        // course distance of the hold line
        // user: the crypt is NOT near the squad — it stands far up the road; the horde marches out of it and the final
        // boss walks out of it at the end. Long distances so the level feels long.
        private const float L4G_DOOR = 72f;            // the crypt door, far ahead of the hold line
        private const float L4G_WALK = 2.3f;
        private const float L4G_GAP = 0.6f;
        private const float L4G_HORDE_HALF = 1.5f;
        private const float L4G_LANE_X = 2.45f;
        private const float L4G_HOLD_DURATION = 24f;   // longer hold: risers first, then the full horde marches in
        private const float L4G_COLUMN_FAR = 56f;      // "+1" columns come rolling in from this far up the side lane
        private const float L4G_TILE_SPEED = 2.4f;
        private const float L4G_LANTERN_Z = 36f;       // drifting lanterns start here (the door is far now)
        // user: a CASTLE stands at the far end from the start; the dead keep coming the whole level; after the
        // three ghouls the squad marches up to the castle, breaks its door and the Grave Lord walks out of it
        private const float L4G_CASTLE_Z = 52f;        // castle front, course distance from the drop spot
        private const float L4G_CASTLE_STOP = 18f;     // the squad stops this far in front of the castle door
        private const float L4G_LAYER2_TIME = 22f;     // layer 2: the packed flood marches out of the castle this long
        private const float L4G_GHOUL_Z = 30f;         // the three ghouls claw up out of the ground here
        private static readonly int[] L4G_PLUS_LADDER = { 1, 2, 3, 5, 8, 10 };   // "+N" values climb as they are taken
        // user: when the squad jumps down at least the near 40-50 % of the road must be EMPTY — everything starts here
        private const float L4G_CLEAR_Z = 15f;
        private const float L4G_BARREL_Z = 16f;        // side lane: upright barrel (stands still) ...
        private const float L4G_SIDEGATE_Z = 21f;      // ... then the gate to break, captives + tiles behind it
        private const float L4G_KERB_X = 1.85f;        // thin stone kerbs between the horde and the side lanes

        private IEnumerator Level4GraveyardRoutine()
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
            Level4Graveyard.ResetRun();

            Level2Arena.Marching = false;
            Level2Arena.ArmyMarching = true;
            PlayerMobVisualController.HoldStill = false;
            PlayerRunnerController.LateralSpeedScale = Level4Graveyard.RUN_LATERAL_SPEED;
            L1SetRoadSpeed(0f);

            var ui = ZombieRunnerUIManager.Instance;
            var crowd = HordeCrowd.Ready ? HordeCrowd.Instance : null;
            var leader = PlayerRunnerController.Instance;
            if (crowd != null) { crowd.ClampMinX = -2.6f; crowd.ClampMaxX = 2.6f; }

            // ── the crypt right in front of the squad (no run: the team holds this spot the whole level) ──
            float lz0 = Level2Arena.LeaderZ;
            Transform course = L4Course.Build(lz0).transform;
            float dps = L1Dps();
            int zHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.14f), 2, 18);          // one risen zombie
            int wispHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.35f), 3, 22);
            int lanternHp = Mathf.Clamp(Mathf.RoundToInt(dps * 0.3f), 3, 18);
            int arenaGraveHp = Mathf.Clamp(Mathf.RoundToInt(dps * 1.3f), 12, 80);
            PlayerMobVisualController.HoldStill = true;
            PlayerRunnerController.LateralSpeedScale = Level4Graveyard.HOLD_LATERAL_SPEED;
            if (crowd != null) { crowd.ClampMinX = -L4G_HORDE_HALF - 0.2f; crowd.ClampMaxX = L4G_HORDE_HALF + 0.2f; }


            // left lane: "+1" columns one after another, rolling in from far up the road (user: they come from ahead,
            // along the side) — laid out to the far end now, they start moving once the fight starts
            int columnStep = 0;
            Transform lastColumn = null;
            float lastColumnLen = 0f;
            // user: not a blind endless stream — short columns with clear gaps, and the value goes UP as you take them
            void NextColumn(float worldZ)
            {
                var psm = PowerStripManager.Instance;
                if (psm == null) return;
                int tier = Mathf.Min(L4G_PLUS_LADDER.Length - 1, psm.GainsCollected / 5 + columnStep / 3);
                const int TILES = 4;
                var drift = L2Drift.Create(course, worldZ, L4G_TILE_SPEED);
                for (int i = 0; i < TILES; i++)
                    psm.AddTile(drift.transform, new Vector3(-L4G_LANE_X, 0f, i * 1.6f), L4G_PLUS_LADDER[tier]);
                columnStep++;
                lastColumn = drift.transform;
                lastColumnLen = (TILES - 1) * 1.6f;
            }
            void FeedColumns()
            {
                int guard = 0;
                while (guard++ < 8 && (lastColumn == null || lastColumn.position.z + lastColumnLen < Level2Arena.LeaderZ + L4G_COLUMN_FAR))
                    NextColumn(lastColumn != null ? lastColumn.position.z + lastColumnLen + 7f : Level2Arena.LeaderZ + L4G_CLEAR_Z);
            }
            FeedColumns();

            // the castle at the far end of the road (the goal; the boss comes out of it at the end)
            var castle = L4Castle.Build(course, new Vector3(0f, 0f, L4G_CASTLE_Z));
            // user: the same packed flood as Levels 1-3 (5 abreast, 0.6 m rows, Level 1's walk), marching out of the
            // castle gateway — a fresh row every time the last one has moved a row gap
            // Level 1's army out of the castle gateway: same rows, squad-scaled HP, green brute pairs every 10th row
            var marchFeed = new ArmyFeed();
            void MarchTick(float dt, int maxAlive)
            {
                if (crowd == null) return;
                float z = castle.DoorZ - Level2Arena.LeaderZ - 1.5f;
                ArmyTick(marchFeed, crowd, dt, z, -L4G_HORDE_HALF + 0.08f, L4G_HORDE_HALF - 0.08f, L1_CROWD_WALK,
                         Mathf.Max(maxAlive, ARMY_ALIVE_CAP));
            }

            // right side lane (thin): upright barrel -> gate to break -> captives + "+N"/"-N" tiles behind it
            Transform sideLane = new GameObject("L4G_SideLane").transform;
            sideLane.SetParent(course, false);
            Level1Barrel.Build(sideLane, new Vector3(L4G_LANE_X, 0f, L4G_BARREL_Z), L2BarrelBullets(), 1, false, false, 1.35f, true);
            int sideGateHp = Mathf.Clamp(Mathf.RoundToInt(dps * 3f), 60, 2500);
            var sideGate = L3HpGate.Build(sideLane, lz0 + L4G_SIDEGATE_Z, L4G_KERB_X + 0.1f, L4G_LANE_X + 0.6f, sideGateHp, L3GateBlocks.Metal, L3GateBlocks.Hazard);
            var captives = new System.Collections.Generic.List<Level1Runner>();
            Level1Runner.Prewarm();   // bake the soldier copy BEFORE the squad is hidden in the chopper
            captives.Add(Level1Runner.SpawnHeld(sideLane, new Vector3(L4G_LANE_X - 0.22f, 0f, lz0 + L4G_SIDEGATE_Z + 1.5f)));
            captives.Add(Level1Runner.SpawnHeld(sideLane, new Vector3(L4G_LANE_X + 0.24f, 0f, lz0 + L4G_SIDEGATE_Z + 2.3f)));
            Transform bonus = new GameObject("L4G_SideTiles").transform;
            bonus.SetParent(sideLane, false);
            if (PowerStripManager.Instance != null)
            {
                int[] vals = { 5, 10, -5, 10, -10, 15 };   // some minus ones among them (user)
                for (int i = 0; i < vals.Length; i++)
                    PowerStripManager.Instance.AddTile(bonus, new Vector3(L4G_LANE_X, 0f, L4G_SIDEGATE_Z + 4f + i * 1.6f), vals[i]);
            }
            L5Drift bonusDrift = L5Drift.Attach(bonus, 1.6f, false);
            bool sideOpen = false;

            Transform arena = new GameObject("L4G_Arena").transform;
            arena.SetParent(course, false);
            arena.localPosition = Vector3.zero;

            // the chopper flies straight in as the level opens, the squad (hidden aboard) jumps out the moment it is
            // over the spot and it flies off at once (user: drop and go) — the swipe then starts the fight
            var heli = L3Helicopter.Spawn(new Vector3(0.7f, 4.7f, lz0 + 2.4f), new Vector3(-26f, 15f, lz0 + 34f));
            heli.FlyInSeconds = 2.2f;
            if (leader != null)
            {
                Level4Graveyard.HideBody(leader.transform);
                foreach (var a in leader.SquadAllies) if (a != null) Level4Graveyard.HideBody(a.transform);
                Level4Graveyard.LockShooting(leader);
            }

            // ── INTRO: jump out with a flip, land guns up — BOOM ──
            yield return L4GHeliDrop(heli, leader);
            if (!isSpawningActive) yield break;

            yield return WaitForFirstSwipe(); if (!isSpawningActive) yield break;   // course is laid out before the swipe; play starts on it
            ui?.ShowMultiplierPop("LEVEL 4\n<size=55%>HAUNTED GRAVEYARD</size>");
            float shown = 0f;

            // user: after the drop the squad STANDS on this spot and shoots — no running forward in this level.
            // (the swipe starts the road at the normal level speed: stop it again right away)
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            Level2Arena.Marching = true;
            Level2Arena.ArmyMarching = true;

            // side lane: the gate is down -> the captives run to the squad, the tiles roll in
            void SideLaneTick()
            {
                if (sideOpen || sideGate == null || !sideGate.IsOpen) return;
                sideOpen = true;
                for (int c = 0; c < captives.Count; c++) if (captives[c] != null) captives[c].Release(0.15f + c * 0.25f);
                bonusDrift.armed = true;
                ui?.ShowMultiplierPop("SOLDIERS FREED!");
            }

            // ── LAYER 1: the dead crawl out of the ground ──
            Level4Graveyard.Shake(0.25f);
            L4GRiseHorde(crowd);
            ui?.ShowMultiplierPop("THE DEAD RISE!\n<size=55%>HOLD THE LINE!</size>");
            float elapsed = 0f;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1SetRoadSpeed(0f);
                elapsed += Time.deltaTime;
                L1UpdateMercy();
                FeedColumns();
                SideLaneTick();
                shown = Mathf.Max(shown, 0.25f * Mathf.Clamp01(elapsed / 12f));
                ui?.UpdateWaveProgress(shown);
                int alive = crowd != null ? crowd.AliveCount : 0;
                if (elapsed > 2.5f && alive <= 3) break;
                if (elapsed > 35f) { yield return L4GSweepHorde(crowd, 0.6f); break; }
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── LAYER 2: the full horde marches in from the far end of the road ──
            ui?.ShowMultiplierPop("WAVE 2\n<size=55%>HERE THEY COME!</size>");
            elapsed = 0f;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1SetRoadSpeed(0f);
                float dt = Time.deltaTime;
                elapsed += dt;
                L1UpdateMercy();
                FeedColumns();
                SideLaneTick();
                MarchTick(dt, 320);
                shown = Mathf.Max(shown, 0.25f + 0.25f * Mathf.Clamp01(elapsed / L4G_LAYER2_TIME));
                ui?.UpdateWaveProgress(shown);
                int alive = crowd != null ? crowd.AliveCount : 0;
                if (elapsed >= L4G_LAYER2_TIME) break;   // no clearing pause: the flood keeps coming with the ghouls (Level 1 stream)
                if (elapsed > L4G_LAYER2_TIME + 40f) { yield return L4GSweepHorde(crowd, 0.6f); break; }
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── THE GHOULS: three small, scary leapers (user's new Meshy zombie) — while the dead keep coming ──
            ui?.ShowMultiplierPop("BIG ZOMBIES!\n<size=55%>SHOOT THEM BEFORE THEY LEAP!</size>");
            int ghoulHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 2.6f), 300, 6000);
            float gh = HeroHeight() * 1.6f;
            L4Ghoul.Spawn(arena, new Vector3(-1.1f, 0f, Level2Arena.LeaderZ + L4G_GHOUL_Z), ghoulHp, gh, 0f);
            L4Ghoul.Spawn(arena, new Vector3(1.1f, 0f, Level2Arena.LeaderZ + L4G_GHOUL_Z + 2.5f), ghoulHp, gh, 1.4f);
            L4Ghoul.Spawn(arena, new Vector3(0f, 0f, Level2Arena.LeaderZ + L4G_GHOUL_Z + 5f), ghoulHp, gh, 2.8f);
            Level4Graveyard.Shake(0.15f);
            float ghoulT = 0f;
            while (isSpawningActive && (ghoulT < 3.5f || L4Ghoul.AliveCount > 0))
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1SetRoadSpeed(0f);
                float dt = Time.deltaTime;
                ghoulT += dt;
                L1UpdateMercy();
                FeedColumns();
                SideLaneTick();
                MarchTick(dt, 220);
                shown = Mathf.Max(shown, 0.5f + 0.12f * (3 - Mathf.Min(3, L4Ghoul.AliveCount)) / 3f);
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;
            yield return L5HoldFor(1.0f);
            if (!isSpawningActive) yield break;

            // ── MOVE IN: the squad marches up the road to the castle by itself (user) ──
            ui?.ShowMultiplierPop("MOVE IN!\n<size=55%>TO THE CASTLE</size>");
            PlayerMobVisualController.HoldStill = false;
            while (isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { L1SetRoadSpeed(0f); yield return null; continue; }
                float left = castle.DoorZ - Level2Arena.LeaderZ - L4G_CASTLE_STOP;
                if (left <= 0f) break;
                L1SetRoadSpeed(Mathf.Min(3.4f, Mathf.Max(1.0f, left * 1.2f)));   // eases to a stop in front of it
                FeedColumns();
                MarchTick(Time.deltaTime, ARMY_ALIVE_CAP);   // the dead keep coming while the squad moves in
                shown = Mathf.Max(shown, 0.62f + 0.08f * (1f - Mathf.Clamp01(left / 30f)));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            L1SetRoadSpeed(0f);
            PlayerMobVisualController.HoldStill = true;
            if (!isSpawningActive) yield break;

            // ── THE CASTLE GATE: break the door ──
            if (crowd != null) { crowd.ClampMinX = -2.4f; crowd.ClampMaxX = 2.4f; }
            castle.Arm(Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 4f), 80, 3500));
            ui?.ShowMultiplierPop("BREAK THE GATE!");
            while (isSpawningActive && !castle.IsBroken)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                L1SetRoadSpeed(0f);
                float dt = Time.deltaTime;
                L1UpdateMercy();
                FeedColumns();
                MarchTick(dt, 220);
                ui?.UpdateWaveProgress(Mathf.Max(shown, 0.7f));
                yield return null;
            }
            if (!isSpawningActive) yield break;
            Level4Graveyard.Shake(0.35f);
            yield return L5HoldFor(0.5f);

            int bossHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 16f), 1100, 12000);
            int candleHp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 0.8f), 8, 55);
            // the door is down: he walks STRAIGHT out of the gateway at the squad (user) — no rising, no stopping short
            var lord = L4GraveLord.Spawn(arena, new Vector3(0f, 0f, castle.DoorZ - 0.3f), bossHp, zHp, candleHp, 2.8f);
            if (lord != null) lord.WalkOut();
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            ui?.ShowMultiplierPop("BOSS\n<size=55%>THE GRAVE LORD</size>");

            while (L4GraveLord.BossAlive && isSpawningActive)
            {
                if (!Level2Arena.Running || L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                L1UpdateMercy();

                FeedColumns();
                MarchTick(dt, 140);   // the flood keeps coming behind him

                shown = Mathf.Max(shown, 0.7f + 0.25f * (lord != null ? 1f - lord.HpRatio : 1f));
                ui?.UpdateWaveProgress(shown);
                yield return null;
            }
            if (!isSpawningActive) yield break;

            // ── ENDING: he crumbles, the mist lifts ──
            ui?.ShowMultiplierPop("THE GRAVE LORD FALLS!");
            L4BoneSpikes.ClearAll();
            L4RaiseCircle.ClearAll();
            L4Wisp.ClearAll();
            yield return L4GSweepHorde(crowd, 0.8f);
            L4Night.Clearing();
            yield return L5HoldFor(1.6f);
            ui?.ShowMultiplierPop("THE DEAD REST AGAIN!");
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

        /// <summary>
        /// INTRO: once the chopper hovers over the spot, the soldiers jump out one after another — an arc down with a
        /// forward somersault — and land guns up with a squash, a thud and a puff of dirt.
        /// </summary>
        private IEnumerator L4GHeliDrop(L3Helicopter heli, PlayerRunnerController leader)
        {
            if (leader == null) { Level4Graveyard.RestoreSquad(); yield break; }
            float wait = 0f;
            while (isSpawningActive && heli != null && !heli.Arrived && wait < 6f)   // no hovering: they jump the moment it is there
            {
                if (!L1Paused()) wait += Time.deltaTime;
                yield return null;
            }
            if (!isSpawningActive) yield break;

            var bodies = new System.Collections.Generic.List<Transform> { leader.transform };
            Level4Graveyard.Freeze(leader, leader.transform);
            foreach (var a in leader.SquadAllies) if (a != null) { Level4Graveyard.Freeze(a, a.transform); bodies.Add(a.transform); }
            int n = bodies.Count;
            var land = new Vector3[n];
            var rot0 = new Quaternion[n];
            var scale0 = new Vector3[n];
            var state = new int[n];   // 0 aboard, 1 in the air, 2 landed
            var from = new Vector3[n]; // the door, where each one jumped (the chopper flies off meanwhile)
            bool heliGone = false;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = bodies[i].position;
                land[i] = new Vector3(p.x, 0f, p.z);
                rot0[i] = bodies[i].rotation;
                scale0[i] = bodies[i].localScale;
            }
            const float JUMP = 0.95f, SQUASH = 0.24f;
            float gap = Mathf.Min(0.16f, 1.2f / Mathf.Max(1, n));
            float total = JUMP + SQUASH + gap * (n - 1) + 0.05f, t = 0f;
            Vector3 door0 = heli != null ? heli.RopeTopWorld : land[0] + Vector3.up * 3.5f;
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            while (t < total && isSpawningActive)
            {
                if (L1Paused()) { yield return null; continue; }
                t += Time.deltaTime;
                Vector3 door = heli != null ? heli.RopeTopWorld : door0;
                for (int i = 0; i < n; i++)
                {
                    var b = bodies[i];
                    if (b == null) continue;
                    float lt = t - i * gap;
                    if (lt <= 0f) { b.position = door; continue; }
                    if (state[i] == 0)
                    {
                        state[i] = 1;
                        from[i] = door;
                        Level4Graveyard.ShowBody(b);
                        // the last one is out: the chopper leaves right away
                        if (i == n - 1 && heli != null && !heliGone) { heliGone = true; heli.Leave(); }
                    }
                    if (lt < JUMP)
                    {
                        float k = lt / JUMP;
                        Vector3 p = Vector3.Lerp(from[i], land[i], k);
                        p.y = Mathf.Lerp(from[i].y, 0f, k * k) + Mathf.Sin(k * Mathf.PI) * 0.9f;   // hop up, then drop
                        b.position = p;
                        float fk = Mathf.Clamp01((k - 0.06f) / 0.82f);
                        float flip = 360f * fk * fk * (3f - 2f * fk);                       // forward somersault
                        b.rotation = Quaternion.AngleAxis(flip, Vector3.right) * rot0[i];
                        b.localScale = scale0[i] * (1f - 0.12f * Mathf.Sin(k * Mathf.PI));   // tucked mid-flip
                    }
                    else
                    {
                        if (state[i] == 1)
                        {
                            state[i] = 2;
                            b.position = land[i];
                            b.rotation = rot0[i];
                            if (i == 0)
                            {
                                // the leader hits the ground: BOOM — big dirt ring, heavy thud, screen shake
                                L5Fx.Puff(land[i] + Vector3.up * 0.08f, 16, 0.9f, 1.3f, L4Art.DirtPuff, 0.85f);
                                sm?.PlayLand(1f);
                                sm?.PlayExplosion(land[i]);
                                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.3f);
                            }
                            else
                            {
                                L5Fx.Puff(land[i] + Vector3.up * 0.08f, 6, 0.45f, 0.9f, L4Art.DirtPuff, 0.6f);
                                sm?.PlayLand(0.35f);
                            }
                        }
                        float w = Mathf.Sin(Mathf.Clamp01((lt - JUMP) / SQUASH) * Mathf.PI);   // squash on landing
                        b.localScale = Vector3.Scale(scale0[i], new Vector3(1f + 0.12f * w, 1f - 0.22f * w, 1f + 0.12f * w));
                    }
                }
                yield return null;
            }
            for (int i = 0; i < n; i++)
            {
                if (bodies[i] == null) continue;
                bodies[i].position = land[i];
                bodies[i].rotation = rot0[i];
                bodies[i].localScale = scale0[i];
            }
            if (heli != null && !heliGone) heli.Leave();
            Level4Graveyard.RestoreSquad();   // scripts back on, guns unlocked: the squad stands ready
        }

        /// <summary>The dead claw their way out of the ground across the whole path at once (near ones first).</summary>
        private void L4GRiseHorde(HordeCrowd crowd)
        {
            if (crowd == null) return;
            float lz = Level2Arena.LeaderZ;
            int row = 0;
            // user: fewer of them come up out of the ground (further back); the full horde walks in from behind later
            for (float z = L4G_CLEAR_Z + 9f; z <= L4G_CLEAR_Z + 26f; z += 1.15f, row++)
            {
                for (int c = 0; c < 4; c++)
                {
                    float u = (c + (row % 2) * 0.5f) / 4f;
                    float x = Mathf.Lerp(-L4G_HORDE_HALF + 0.12f, L4G_HORDE_HALF - 0.12f, u) + Random.Range(-0.1f, 0.1f);
                    float delay = Random.Range(0f, 0.9f) + (z - L4G_CLEAR_Z - 9f) * 0.03f;
                    bool big = row % 7 == 6 && c == 1;
                    crowd.SpawnRising(new Vector3(x, 0f, lz + z + Random.Range(-0.15f, 0.15f)), L4G_WALK, big ? ArmyHp(L1_BRUTE_HP) : ArmyHp(1), delay, big);
                }
            }
        }

        /// <summary>A holy lantern that drifts down toward the squad with the horde around it.</summary>
        private static void DriftingLantern(Transform arena, float x, float localZ, int hp)
        {
            var holder = new GameObject("L4G_LanternDrift").transform;
            holder.SetParent(arena, false);
            holder.localPosition = new Vector3(0f, 0f, localZ);
            L4Lantern.Spawn(holder, new Vector3(x, 0f, 0f), hp, 3.4f);
            L5Drift.Attach(holder, L4G_WALK, true);
        }

        /// <summary>Whatever is left of the horde crumbles back into the earth.</summary>
        private IEnumerator L4GSweepHorde(HordeCrowd crowd, float dur)
        {
            if (crowd == null || crowd.AliveCount == 0) yield break;
            float e = 0f;
            while (crowd.AliveCount > 0 && e < dur && Level2Arena.Running)
            {
                e += Time.deltaTime;
                Vector3 at = new Vector3(Random.Range(-2.0f, 2.0f), 0.2f, Level2Arena.LeaderZ + Random.Range(4f, 20f));
                if (crowd.KillInRadius(at, 4.5f) > 0) L5Fx.Puff(at, 4, 1.2f, 1.4f, L4Art.SoulPuff, 1.2f);
                yield return null;
            }
            crowd.Clear();
        }
    }
}
