using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace MobControl.UI
{
    /// <summary>
    /// World 2 ("LOST JUNGLE CITY") on the level map.
    /// Once the boss (level 8) is beaten, the forest map shows a red cross over the skull and, the first
    /// time only, plays a short story beat: the rescue chopper lifts off the boss mountain, the cross
    /// stamps onto the skull, the chopper flies off and lands on the jungle trail of the new map.
    /// The jungle map lives inside levelMapPanel (as "CityMapRoot") so the panel switching code is untouched.
    /// Art: the user's Lost Jungle City asset pack, processed by game/scripts/junglemap/build.html (build.sh)
    /// → Resources/UI/MenuHD/Menu_JungleMap* + Jungle_* sprites. The map has its UI painted in; every
    /// node/button sprite is an exact crop of it, so the overlays below sit pixel-for-pixel on top.
    /// Heli / rotor / cross: game/scripts/citymap/sprites.html.
    /// </summary>
    public partial class ZombieRunnerUIManager
    {
        private const string PREF_WORLD2_INTRO = "ZS_World2IntroPlayed";
        private const string PREF_MAP_WORLD = "ZS_MapWorld";        // 1 = forest, 2 = jungle city (last one viewed)
        private const int WORLD1_LAST_LEVEL = 8;                   // the forest boss
        private const int CityFirstLevel = 9;                      // jungle node 1 = game level 9
        private const int CityLevelCount = 7;                      // + the boss node

        // Normalised rects (xMin, yMin, xMax, yMax; y up) of the node crops on Menu_JungleMap — printed by build.sh
        private static readonly Vector4[] CityNodeRects =
        {
            new Vector4(0.0699f, 0.2180f, 0.2044f, 0.2979f), new Vector4(0.1070f, 0.3189f, 0.2362f, 0.3952f),
            new Vector4(0.1886f, 0.4018f, 0.3178f, 0.4841f), new Vector4(0.4089f, 0.4318f, 0.5434f, 0.5147f),
            new Vector4(0.5816f, 0.4048f, 0.7214f, 0.4841f), new Vector4(0.6186f, 0.4871f, 0.7595f, 0.5724f),
            new Vector4(0.6716f, 0.5604f, 0.8125f, 0.6456f),
        };
        // Blue disc centres inside those crops (padlock placement)
        private static readonly Vector2[] CityNodeDiscs =
        {
            new Vector2(0.1406f, 0.2464f), new Vector2(0.1723f, 0.3455f), new Vector2(0.2527f, 0.4330f),
            new Vector2(0.4753f, 0.4674f), new Vector2(0.6477f, 0.4327f), new Vector2(0.6829f, 0.5143f),
            new Vector2(0.7362f, 0.5875f),
        };
        private static readonly Vector4 CityBossRect = new Vector4(0.7267f, 0.7405f, 0.9587f, 0.8751f);
        private static readonly Vector4 CityBackRect = new Vector4(0.0127f, 0.9207f, 0.1451f, 0.9940f);
        private static readonly Vector4 CityNextRect = new Vector4(0.5710f, 0.0198f, 0.9799f, 0.1021f);   // painted "CITY >" button
        private static readonly Vector4 CityForestRect = new Vector4(0.0200f, 0.0198f, 0.4100f, 0.1021f);
        private static readonly Vector2 CityBossPos = new Vector2(0.8427f, 0.8078f);
        private static readonly Vector2[] CityTorchPos = { new Vector2(0.659f, 0.673f), new Vector2(0.934f, 0.668f) };
        private static readonly Vector2 CityHeliParked = new Vector2(0.300f, 0.175f);   // on the dirt trail just past node 1
        private static readonly Vector2 ForestBossPos = new Vector2(0.847f, 0.819f);
        private const float HeliAspect = 640f / 400f;
        private const float HeliWidth = 0.21f;

        private GameObject cityRoot;
        private RectTransform cityArtRt;
        private GameObject forestCrossObj;
        private GameObject forestToCityBtn;
        private GameObject mapFxBlocker;
        private RectTransform parkedHeliRt;
        private Transform cityNode9;
        private Coroutine cityNodePulse;
        private Coroutine cityAtmosRoutine;
        private Coroutine world2IntroRoutine;
        private bool cityViewActive;
        private bool worldTransitionPlaying;

        private struct CityEmber
        {
            public RectTransform rt;
            public Image img;
            public Vector2 normPos;
            public float speedY;
            public float driftAmp;
            public float phase;
            public float baseAlpha;
        }
        private readonly List<CityEmber> cityEmbers = new List<CityEmber>();   // jungle fireflies
        private Image citySkullGlowImg;
        private readonly Image[] cityTorchGlowImgs = new Image[2];

        // DEV: in the Unity Editor every level (forest 1-8 + jungle 9-12) is open, so any level can be tested
        // straight away. Phone / APK builds are NOT affected (normal progression). Set to false to test progression.
#if UNITY_EDITOR
        private const bool DevUnlockAllLevels = true;
#else
        private const bool DevUnlockAllLevels = false;
#endif
        private const int DevUnlockUpTo = 12;

        /// <summary>Saved unlocked level, raised to DevUnlockUpTo in the Editor.</summary>
        private int GetUnlockedLevel()
        {
            int u = Mathf.Max(1, PlayerPrefs.GetInt(PREF_UNLOCKED_LEVEL, 1));
            return DevUnlockAllLevels ? Mathf.Max(u, DevUnlockUpTo) : u;
        }

        private bool World1Cleared => DevUnlockAllLevels || PlayerPrefs.GetInt(PREF_STARS_PREFIX + 8, 0) > 0;

        /// <summary>Stops an in-flight World 2 chopper cinematic and cleans up transient pieces/audio.</summary>
        private void AbortWorld2Transition()
        {
            if (world2IntroRoutine != null)
            {
                StopCoroutine(world2IntroRoutine);
                world2IntroRoutine = null;
            }
            if (cityNodePulse != null)
            {
                StopCoroutine(cityNodePulse);
                cityNodePulse = null;
            }
            if (cityAtmosRoutine != null)
            {
                StopCoroutine(cityAtmosRoutine);
                cityAtmosRoutine = null;
            }
            worldTransitionPlaying = false;
            if (mapFxBlocker != null) mapFxBlocker.SetActive(false);
            CleanupWorld2IntroPieces();
        }

        /// <summary>Called by ShowZombieSquadLevelMap after the forest nodes are refreshed.</summary>
        private void ApplyWorldMapState()
        {
            if (levelMapPanel == null || levelMapArtContainerRect == null) return;
            EnsureCityMapBuilt();

            bool cleared = World1Cleared;
            if (forestCrossObj != null) forestCrossObj.SetActive(cleared);
            if (forestToCityBtn != null) forestToCityBtn.SetActive(cleared);

            if (cleared)
            {
                // The boss is done: no "play me" pulse on the skull any more
                foreach (var item in mapNodeItems)
                {
                    if (item == null || !item.isBoss || item.pulseCoroutine == null) continue;
                    StopCoroutine(item.pulseCoroutine);
                    item.pulseCoroutine = null;
                    if (item.rootObj != null) item.rootObj.transform.localScale = Vector3.one;
                }
            }

            AbortWorld2Transition();

            if (cleared && PlayerPrefs.GetInt(PREF_WORLD2_INTRO, 0) == 0)
            {
                SetCityView(false);
                world2IntroRoutine = StartCoroutine(PlayWorld2Intro());
            }
            else
            {
                SetCityView(cleared && PlayerPrefs.GetInt(PREF_MAP_WORLD, 2) == 2);
            }
        }

        private void SetCityView(bool city)
        {
            cityViewActive = city;
            if (cityRoot != null)
            {
                cityRoot.SetActive(city);
                cityRoot.transform.SetAsLastSibling();
            }
            if (mapFxBlocker != null) mapFxBlocker.transform.SetAsLastSibling();
            if (parkedHeliRt != null) parkedHeliRt.gameObject.SetActive(PlayerPrefs.GetInt(PREF_WORLD2_INTRO, 0) == 1);

            if (cityNodePulse != null) { StopCoroutine(cityNodePulse); cityNodePulse = null; }
            if (cityAtmosRoutine != null) { StopCoroutine(cityAtmosRoutine); cityAtmosRoutine = null; }
            if (cityNode9 != null) cityNode9.localScale = Vector3.one;
            if (city) RefreshCityNodes();
            if (city && cityNode9 != null && !worldTransitionPlaying) cityNodePulse = StartCoroutine(PulseCityNode(cityNode9));
            if (city && cityRoot != null) cityAtmosRoutine = StartCoroutine(AnimateCityAtmosphere());
        }

        private IEnumerator PulseCityNode(Transform tr)
        {
            while (tr != null && cityViewActive && currentState == ScreenState.LevelMap)
            {
                float s = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 3.5f);
                tr.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            if (tr != null) tr.localScale = Vector3.one;
        }

        #region Build

        private void EnsureCityMapBuilt()
        {
            Transform forestArt = levelMapArtContainerRect.transform;

            if (forestCrossObj == null)
            {
                Transform old = forestArt.Find("BossDefeatedCross");
                forestCrossObj = old != null ? old.gameObject : null;
            }
            if (forestCrossObj == null)
            {
                Sprite crossSp = LoadSpriteFromUI(MenuHDPath + "Menu_BossCross");
                forestCrossObj = NewArtImage(forestArt, "BossDefeatedCross", crossSp, ForestBossPos + new Vector2(0f, 0.004f), 0.17f, 1f).gameObject;
                forestCrossObj.SetActive(false);
            }

            if (forestToCityBtn == null)
            {
                Transform old = forestArt.Find("Btn_ToCity");
                forestToCityBtn = old != null ? old.gameObject : BuildMapButton(forestArt, "Btn_ToCity", "Jungle_Btn_City", null,
                    new Vector4(0.60f, 0.022f, 0.96f, 0.090f), () => { PlayerPrefs.SetInt(PREF_MAP_WORLD, 2); SetCityView(true); });
                forestToCityBtn.SetActive(false);
            }

            if (mapFxBlocker == null)
            {
                Transform old = levelMapPanel.transform.Find("MapFxBlocker");
                if (old != null) mapFxBlocker = old.gameObject;
                else
                {
                    mapFxBlocker = new GameObject("MapFxBlocker", typeof(RectTransform));
                    mapFxBlocker.transform.SetParent(levelMapPanel.transform, false);
                    Stretch(mapFxBlocker.GetComponent<RectTransform>());
                    Image b = mapFxBlocker.AddComponent<Image>();
                    b.color = new Color(1f, 1f, 1f, 0f);
                    b.raycastTarget = true;   // swallows taps while the story beat plays
                }
                mapFxBlocker.SetActive(false);
            }

            if (cityRoot != null) return;
            Transform existing = levelMapPanel.transform.Find("CityMapRoot");
            if (existing != null) SafeDestroy(existing.gameObject);

            Sprite citySp = LoadSpriteFromUI(MenuHDPath + "Menu_JungleMap");
            Sprite cityBackdropSp = LoadSpriteFromUI(MenuHDPath + "Menu_JungleMap_Backdrop") ?? citySp;
            float aspect = (citySp != null && citySp.rect.height > 0) ? citySp.rect.width / citySp.rect.height : 9f / 16f;

            cityRoot = new GameObject("CityMapRoot", typeof(RectTransform));
            cityRoot.transform.SetParent(levelMapPanel.transform, false);
            Stretch(cityRoot.GetComponent<RectTransform>());
            Image rootImg = cityRoot.AddComponent<Image>();
            rootImg.color = new Color(0.03f, 0.09f, 0.06f, 1f);
            rootImg.raycastTarget = true;   // the forest underneath must not get taps

            // Blurred jungle copy fills side/top bars on tall / wide viewports
            GameObject cover = new GameObject("CityBackdrop", typeof(RectTransform));
            cover.transform.SetParent(cityRoot.transform, false);
            Stretch(cover.GetComponent<RectTransform>());
            AspectRatioFitter cf = cover.AddComponent<AspectRatioFitter>();
            cf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cf.aspectRatio = aspect;
            Image coverImg = cover.AddComponent<Image>();
            coverImg.sprite = cityBackdropSp;
            coverImg.color = new Color(0.8f, 0.85f, 0.82f, 1f);
            coverImg.raycastTarget = false;

            GameObject art = new GameObject("CityArt", typeof(RectTransform));
            art.transform.SetParent(cityRoot.transform, false);
            cityArtRt = art.GetComponent<RectTransform>();
            Stretch(cityArtRt);
            AspectRatioFitter af = art.AddComponent<AspectRatioFitter>();
            af.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            af.aspectRatio = aspect;
            Image artImg = art.AddComponent<Image>();
            artImg.sprite = citySp;
            artImg.color = citySp != null ? Color.white : new Color(0.10f, 0.24f, 0.14f, 1f);
            artImg.raycastTarget = true;

            // Mirrored, softened jungle edges so tall phones / tablets see more map instead of bars
            AddLevelMapExtension(art.transform, "ExtTop", "Menu_JungleMap_ExtTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0f), true);
            AddLevelMapExtension(art.transform, "ExtBottom", "Menu_JungleMap_ExtBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f), true);
            AddLevelMapExtension(art.transform, "ExtLeft", "Menu_JungleMap_ExtLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0.5f), false);
            AddLevelMapExtension(art.transform, "ExtRight", "Menu_JungleMap_ExtRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), false);

            // Fireflies + torch / boss glows (the "LEVEL MAP" title and the sign are painted on the map)
            BuildCityAtmosphere(art.transform);

            // Back button: exact crop of the painted one, so it can punch on tap
            BuildMapButton(art.transform, "Btn_Back", "Jungle_Btn_Back", null, CityBackRect, ShowZombieSquadHomeScreen);

            // FOREST (back to world 1) bottom-left; the painted CITY button leads to the next world (not built yet)
            BuildMapButton(art.transform, "Btn_ToForest", "Jungle_Btn_Blank", "FOREST", CityForestRect,
                () => { PlayerPrefs.SetInt(PREF_MAP_WORLD, 1); SetCityView(false); });
            BuildMapButton(art.transform, "Btn_NextCity", "Jungle_Btn_City", null, CityNextRect,
                () => ShowMapToast("NEXT CITY COMING SOON!"));

            Sprite padlock = LoadPadlockSprite();
            for (int i = 0; i < CityLevelCount; i++)
            {
                Transform n = BuildCityNode(art.transform, i, padlock);
                if (i == 0) cityNode9 = n;
            }
            BuildCityBossNode(art.transform);

            // The chopper that brought the squad here stays parked on the trail
            parkedHeliRt = BuildHeli(art.transform, "ParkedHeli");
            SetArtBox(parkedHeliRt, CityHeliParked, HeliWidth * 0.92f, HeliAspect);
            Transform backSibling = art.transform.Find("Btn_Back");
            if (backSibling != null) parkedHeliRt.SetSiblingIndex(backSibling.GetSiblingIndex()); // above atmosphere, under UI nodes

            cityRoot.SetActive(false);
            HookAllButtonsWithSound(cityRoot);
        }

        private void BuildCityAtmosphere(Transform parent)
        {
            cityEmbers.Clear();
            Sprite softDisc = GetCircleBadgeSprite();

            // Red glow behind the boss skull + warm flicker on the two temple torches
            citySkullGlowImg = NewArtImage(parent, "SkullBeaconGlow", softDisc, CityBossPos + new Vector2(0f, 0.025f), 0.24f, 1f);
            citySkullGlowImg.color = new Color(1f, 0.18f, 0.06f, 0.25f);
            for (int i = 0; i < CityTorchPos.Length; i++)
            {
                cityTorchGlowImgs[i] = NewArtImage(parent, "TorchGlow_" + i, softDisc, CityTorchPos[i], 0.11f, 0.8f);
                cityTorchGlowImgs[i].color = new Color(1f, 0.62f, 0.15f, 0.3f);
            }

            GameObject layer = new GameObject("CityFireflies", typeof(RectTransform));
            layer.transform.SetParent(parent, false);
            Stretch(layer.GetComponent<RectTransform>());
            for (int i = 0; i < 16; i++)
            {
                GameObject eGo = new GameObject("Firefly_" + i, typeof(RectTransform));
                eGo.transform.SetParent(layer.transform, false);
                Image eImg = eGo.AddComponent<Image>();
                eImg.sprite = softDisc;
                eImg.raycastTarget = false;
                bool big = (i % 3 == 0);
                float baseA = big ? 0.85f : 0.6f;
                eImg.color = big ? new Color(0.92f, 1f, 0.45f, baseA) : new Color(0.75f, 1f, 0.55f, baseA);
                RectTransform eRt = eGo.GetComponent<RectTransform>();
                Vector2 pos = new Vector2(((i * 0.173f + 0.07f) % 0.92f) + 0.04f, 0.12f + ((i * 0.291f) % 0.62f));
                SetArtBox(eRt, pos, big ? 0.010f : 0.007f, 1f);
                cityEmbers.Add(new CityEmber
                {
                    rt = eRt,
                    img = eImg,
                    normPos = pos,
                    speedY = 0.006f + (i % 5) * 0.003f,
                    driftAmp = 0.018f + (i % 4) * 0.006f,
                    phase = i * 1.3f,
                    baseAlpha = baseA
                });
            }
        }

        private IEnumerator AnimateCityAtmosphere()
        {
            const float yMin = 0.10f, yMax = 0.76f;
            while (cityViewActive && currentState == ScreenState.LevelMap)
            {
                float dt = Time.unscaledDeltaTime;
                float now = Time.unscaledTime;

                if (citySkullGlowImg != null)
                {
                    float pulse = 0.14f + 0.16f * (0.5f + 0.5f * Mathf.Sin(now * 3.1f));
                    citySkullGlowImg.color = new Color(1f, 0.16f, 0.05f, pulse);
                }
                for (int i = 0; i < cityTorchGlowImgs.Length; i++)
                {
                    if (cityTorchGlowImgs[i] == null) continue;
                    float flick = 0.22f + 0.10f * Mathf.Sin(now * 11f + i * 2f) + 0.06f * Mathf.Sin(now * 23f + i);
                    cityTorchGlowImgs[i].color = new Color(1f, 0.62f, 0.15f, flick);
                }

                for (int i = 0; i < cityEmbers.Count; i++)
                {
                    CityEmber em = cityEmbers[i];
                    if (em.rt == null) continue;
                    em.normPos.y += em.speedY * dt;
                    if (em.normPos.y > yMax) em.normPos.y = yMin;
                    float x = em.normPos.x + Mathf.Sin(now * 0.9f + em.phase) * em.driftAmp;
                    float y = em.normPos.y + Mathf.Sin(now * 1.3f + em.phase * 0.7f) * 0.006f;
                    float fadeY = Mathf.Clamp01((em.normPos.y - yMin) * 12f) * Mathf.Clamp01((yMax - em.normPos.y) * 12f);
                    Vector2 c = new Vector2(x, y);
                    Vector2 half = (em.rt.anchorMax - em.rt.anchorMin) * 0.5f;
                    em.rt.anchorMin = c - half;
                    em.rt.anchorMax = c + half;
                    if (em.img != null)
                    {
                        // slow blink, like real fireflies
                        float blink = Mathf.Clamp01(0.5f + 0.8f * Mathf.Sin(now * 1.7f + em.phase * 2.1f));
                        Color col = em.img.color;
                        col.a = em.baseAlpha * fadeY * blink;
                        em.img.color = col;
                    }
                    cityEmbers[i] = em;
                }
                yield return null;
            }
        }

        private static void SetRect(RectTransform rt, Vector4 r)
        {
            rt.anchorMin = new Vector2(r.x, r.y);
            rt.anchorMax = new Vector2(r.z, r.w);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private readonly Image[] cityNodeImgs = new Image[CityLevelCount];
        private readonly GameObject[] cityNodeLocks = new GameObject[CityLevelCount];
        private readonly Transform[] cityNodeTrs = new Transform[CityLevelCount];

        private bool CityLevelDone(int index) => PlayerPrefs.GetInt(PREF_STARS_PREFIX + (CityFirstLevel + index), 0) > 0;
        private bool CityLevelOpen(int index) => index == 0 || CityLevelDone(index - 1)
            || (DevUnlockAllLevels && CityFirstLevel + index <= DevUnlockUpTo);
        private bool CityLevelBuilt(int index) => CityFirstLevel + index <= totalLevels;

        private Transform BuildCityNode(Transform parent, int index, Sprite padlock)
        {
            int level = CityFirstLevel + index;
            GameObject root = new GameObject("CityNode_" + level, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            Vector4 r = CityNodeRects[index];
            SetRect(rt, r);

            Image img = root.AddComponent<Image>();
            img.raycastTarget = true;
            Button btn = root.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => OnCityNodeClicked(index, root.transform, false));

            if (padlock != null)
            {
                // Small padlock on the disc's lower-right
                float w = r.z - r.x, h = r.w - r.y;
                Vector2 d = CityNodeDiscs[index];
                Vector2 c = new Vector2((d.x - r.x) / w + 0.22f, (d.y - r.y) / h - 0.20f);
                float hx = 0.15f, hy = hx * (w * 1152f) / (h * 2048f);
                GameObject lockGo = new GameObject("Padlock", typeof(RectTransform));
                lockGo.transform.SetParent(root.transform, false);
                RectTransform lr = lockGo.GetComponent<RectTransform>();
                lr.anchorMin = c - new Vector2(hx, hy);
                lr.anchorMax = c + new Vector2(hx, hy);
                lr.offsetMin = lr.offsetMax = Vector2.zero;
                Image li = lockGo.AddComponent<Image>();
                li.sprite = padlock;
                li.preserveAspect = true;
                li.raycastTarget = false;
                cityNodeLocks[index] = lockGo;
            }
            cityNodeImgs[index] = img;
            cityNodeTrs[index] = root.transform;
            return root.transform;
        }

        /// <summary>Node art from the saved stars: Done = 3 gold stars, Open = empty stars, Locked = grey + padlock.
        /// The pulsing node is the next one to play.</summary>
        private void RefreshCityNodes()
        {
            cityNode9 = null;
            for (int i = 0; i < CityLevelCount; i++)
            {
                if (cityNodeImgs[i] == null) continue;
                bool done = CityLevelDone(i), open = CityLevelOpen(i), locked = !done && !open;
                string variant = done ? "" : (locked ? "_Locked" : "_Open");
                Sprite sp = LoadSpriteFromUI(MenuHDPath + "Jungle_Node_" + (i + 1) + variant);
                cityNodeImgs[i].sprite = sp;
                cityNodeImgs[i].color = sp != null ? Color.white : Color.clear;
                if (cityNodeLocks[i] != null) cityNodeLocks[i].SetActive(locked);
                if (cityNode9 == null && open && !done) cityNode9 = cityNodeTrs[i];
            }
        }

        private void BuildCityBossNode(Transform parent)
        {
            GameObject root = new GameObject("CityNode_Boss", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            SetRect(root.GetComponent<RectTransform>(), CityBossRect);
            Image img = root.AddComponent<Image>();
            img.sprite = LoadSpriteFromUI(MenuHDPath + "Jungle_Boss");   // exact crop of the painted skull + BOSS label
            img.color = img.sprite != null ? Color.white : Color.clear;
            img.raycastTarget = true;
            Button btn = root.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => OnCityNodeClicked(0, root.transform, true));
        }

        /// <param name="index">Jungle node 0-6 (game level 9-15); ignored for the boss.</param>
        private void OnCityNodeClicked(int index, Transform node, bool isBoss)
        {
            if (worldTransitionPlaying) return;
            if (!isBoss && (CityLevelOpen(index) || CityLevelDone(index)))
            {
                if (CityLevelBuilt(index))
                {
                    int level = CityFirstLevel + index;
                    StartCoroutine(PunchScale(node, 0.12f, () => StartMission(level)));
                }
                else
                {
                    StartCoroutine(PunchScale(node, 0.12f, null));
                    ShowMapToast("NEW MISSIONS COMING SOON!");
                }
                return;
            }
            MobControl.Audio.ZombieSoundManager.Instance?.PlayUIError();
            TriggerLockedWobble(node);
            ShowMapToast(isBoss ? $"CLEAR ALL {CityLevelCount} JUNGLE LEVELS FIRST!" : $"COMPLETE LEVEL {index} FIRST!");
        }

        /// <summary>Image button on the map art. With a label, the sprite is the blank jungle button (arrow box on the left).</summary>
        private GameObject BuildMapButton(Transform parent, string name, string sprite, string label, Vector4 rect, System.Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), rect);
            Image img = go.AddComponent<Image>();
            Sprite sp = LoadSpriteFromUI(MenuHDPath + sprite);
            if (sp != null) { img.sprite = sp; img.preserveAspect = true; }
            else img.color = new Color(1f, 0.7f, 0.15f, 1f);
            Button b = go.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { if (!worldTransitionPlaying) StartCoroutine(PunchScale(go.transform, 0.12f, onClick)); });

            if (!string.IsNullOrEmpty(label))
            {
                GameObject vis = new GameObject("Visual", typeof(RectTransform));
                vis.transform.SetParent(go.transform, false);
                ShopResponsiveFitter fit = vis.AddComponent<ShopResponsiveFitter>();
                fit.designSize = sp != null ? sp.rect.size : new Vector2(772f, 274f);
                fit.minScale = 0.05f;
                fit.maxScale = 4f;
                TextMeshProUGUI t = CreateText("Label", vis.transform, label, 104, new Color(1f, 0.97f, 0.88f, 1f), TextAlignmentOptions.Center, true);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                StyleShopTmp(t, new Color(0.42f, 0.20f, 0.02f, 1f), 0.25f, true);
                Stretch(t.rectTransform);
                float w = fit.designSize.x;
                t.rectTransform.offsetMin = new Vector2(w * 0.22f, 10f);   // clear of the arrow box
                t.rectTransform.offsetMax = new Vector2(-w * 0.06f, 0f);
            }
            return go;
        }

        private RectTransform BuildHeli(Transform parent, string name)
        {
            GameObject heli = new GameObject(name, typeof(RectTransform));
            heli.transform.SetParent(parent, false);
            RectTransform rt = heli.GetComponent<RectTransform>();
            Image body = NewChildImage(heli.transform, "Body", LoadSpriteFromUI(MenuHDPath + "Menu_MapHeli"), Vector2.zero, Vector2.zero);
            if (body.sprite == null) body.color = new Color(0.37f, 0.54f, 0.17f, 1f);
            // Rotor sits on the mast (art: mast top at x 300/640, y 70/400; rotor 720x90)
            Image rotor = NewChildImage(heli.transform, "Rotor", LoadSpriteFromUI(MenuHDPath + "Menu_MapRotor"), Vector2.zero, Vector2.zero);
            RectTransform r = rotor.rectTransform;
            r.anchorMin = new Vector2(0.469f - 0.5625f, 0.825f - 0.1125f);
            r.anchorMax = new Vector2(0.469f + 0.5625f, 0.825f + 0.1125f);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return rt;
        }

        #endregion

        #region Story beat: boss crossed out, chopper flies to the city

        private IEnumerator PlayWorld2Intro()
        {
            worldTransitionPlaying = true;
            if (mapFxBlocker != null) { mapFxBlocker.SetActive(true); mapFxBlocker.transform.SetAsLastSibling(); }
            RectTransform forestArt = levelMapArtContainerRect;
            if (forestCrossObj != null) forestCrossObj.SetActive(false);
            if (forestToCityBtn != null) forestToCityBtn.SetActive(false);

            RectTransform heli = BuildHeli(forestArt, "FlyingHeli");
            Transform rotor = heli.Find("Rotor");
            CanvasGroup heliCg = heli.gameObject.AddComponent<CanvasGroup>();
            heliCg.alpha = 0f;
            heliCg.blocksRaycasts = false;

            AudioSource rotorAudio = null;
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            if (sm != null && sm.HeliLoopClip != null)
            {
                rotorAudio = gameObject.AddComponent<AudioSource>();
                rotorAudio.clip = sm.HeliLoopClip;
                rotorAudio.loop = true;
                rotorAudio.spatialBlend = 0f;
                rotorAudio.volume = 0f;
                rotorAudio.Play();
                world2RotorAudio = rotorAudio;
            }

            float rotorSpeed = 38f, rotorPhase = 0f;
            System.Action<float> spin = dt =>
            {
                rotorPhase += rotorSpeed * dt;
                if (rotor != null) rotor.localScale = new Vector3(Mathf.Cos(rotorPhase), 1f, 1f);
            };

            yield return WaitUnscaled(0.45f);

            // 1. Chopper lifts off the boss mountain, small and far → full size
            Vector2 liftFrom = ForestBossPos + new Vector2(-0.10f, -0.13f), liftTo = ForestBossPos + new Vector2(-0.16f, -0.05f);
            for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime)
            {
                float k = EaseOutCubic(t / 1.2f);
                spin(Time.unscaledDeltaTime);
                heliCg.alpha = Mathf.Clamp01(t / 0.35f);
                if (rotorAudio != null) rotorAudio.volume = 0.45f * k;
                Vector2 p = Vector2.Lerp(liftFrom, liftTo, k) + new Vector2(0f, 0.004f * Mathf.Sin(t * 7f));
                SetArtBox(heli, p, HeliWidth * Mathf.Lerp(0.45f, 1f, k), HeliAspect);
                heli.localEulerAngles = new Vector3(0f, 0f, 4f * Mathf.Sin(t * 5f));
                yield return null;
            }

            // 2. The cross slams onto the skull
            ShowMapBanner(forestArt, "BOSS DEFEATED!", new Color(1f, 0.85f, 0.2f, 1f), 0.70f, 2.2f);
            if (forestCrossObj != null)
            {
                forestCrossObj.SetActive(true);
                Transform cr = forestCrossObj.transform;
                Image ci = forestCrossObj.GetComponent<Image>();
                Vector2 basePos = forestArt.anchoredPosition;
                bool landed = false;
                for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime)
                {
                    spin(Time.unscaledDeltaTime);
                    float k = Mathf.Clamp01(t / 0.24f);
                    float s = Mathf.Lerp(2.8f, 1f, k * k);
                    if (k >= 1f) s = 1f + 0.12f * Mathf.Sin((t - 0.24f) * 22f) * Mathf.Exp(-(t - 0.24f) * 7f);
                    cr.localScale = new Vector3(s, s, 1f);
                    cr.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(-25f, 0f, k));
                    if (ci != null) ci.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 1.5f));
                    if (k >= 1f && !landed)
                    {
                        landed = true;
                        sm?.PlayLand(0.7f);
                        sm?.PlayBossDown();
                    }
                    float shake = landed ? 14f * Mathf.Exp(-(t - 0.24f) * 8f) : 0f;
                    forestArt.anchoredPosition = basePos + new Vector2(Mathf.Sin(t * 70f), Mathf.Cos(t * 55f)) * shake;
                    SetArtBox(heli, liftTo + new Vector2(0f, 0.004f * Mathf.Sin((t + 1.2f) * 7f)), HeliWidth, HeliAspect);
                    yield return null;
                }
                forestArt.anchoredPosition = basePos;
                cr.localScale = Vector3.one;
                cr.localEulerAngles = Vector3.zero;
            }
            for (float t = 0f; t < 0.7f; t += Time.unscaledDeltaTime)
            {
                spin(Time.unscaledDeltaTime);
                SetArtBox(heli, liftTo + new Vector2(0f, 0.004f * Mathf.Sin((t + 2.1f) * 7f)), HeliWidth, HeliAspect);
                yield return null;
            }

            // 3. Off it goes, up and to the left, toward the lost jungle city (fade through deep green)
            Image fade = NewFadeOverlay();
            Vector2 awayFrom = liftTo, awayTo = new Vector2(-0.15f, 1.12f), awayCtrl = new Vector2(0.55f, 0.98f);
            for (float t = 0f; t < 1.5f; t += Time.unscaledDeltaTime)
            {
                float k = t / 1.5f, e = k * k;
                spin(Time.unscaledDeltaTime);
                Vector2 p = Bezier(awayFrom, awayCtrl, awayTo, e);
                SetArtBox(heli, p, HeliWidth * Mathf.Lerp(1f, 1.6f, e), HeliAspect);
                heli.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(0f, 14f, Mathf.Clamp01(k * 3f)));
                if (fade != null)
                {
                    float a = Mathf.Clamp01((k - 0.55f) / 0.45f);
                    fade.color = new Color(0.03f, 0.10f, 0.05f, a);
                }
                yield return null;
            }

            // 4. Cut to the jungle; the chopper sweeps in over the river and lands on the trail past node 1
            PlayerPrefs.SetInt(PREF_MAP_WORLD, 2);
            SetCityView(true);
            if (parkedHeliRt != null) parkedHeliRt.gameObject.SetActive(false);
            if (fade != null) fade.transform.SetAsLastSibling();
            heli.SetParent(cityArtRt, false);
            heli.SetAsLastSibling();
            ShowMapBanner(cityArtRt, "LOST JUNGLE CITY UNLOCKED!", new Color(1f, 0.86f, 0.30f, 1f), 0.68f, 2.6f);

            Vector2 inFrom = new Vector2(1.18f, -0.10f), inCtrl = new Vector2(0.62f, 0.02f), inTo = CityHeliParked;
            for (float t = 0f; t < 2.0f; t += Time.unscaledDeltaTime)
            {
                float k = t / 2.0f, e = EaseOutCubic(k);
                if (k > 0.75f) rotorSpeed = Mathf.Lerp(38f, 14f, (k - 0.75f) / 0.25f);
                spin(Time.unscaledDeltaTime);
                Vector2 p = Bezier(inFrom, inCtrl, inTo, e);
                SetArtBox(heli, p, HeliWidth * Mathf.Lerp(1.6f, 0.92f, e), HeliAspect);
                heli.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(12f, 0f, e));
                if (fade != null) fade.color = new Color(0.03f, 0.10f, 0.05f, 1f - Mathf.Clamp01(t / 0.55f));
                yield return null;
            }
            if (fade != null) Destroy(fade.gameObject);
            sm?.PlayLand(0.35f);

            // Rotor winds down
            for (float t = 0f; t < 1.0f; t += Time.unscaledDeltaTime)
            {
                rotorSpeed = Mathf.Lerp(14f, 0f, t);
                spin(Time.unscaledDeltaTime);
                if (rotorAudio != null) rotorAudio.volume = 0.45f * (1f - t);
                yield return null;
            }
            if (rotor != null) rotor.localScale = Vector3.one;
            if (rotorAudio != null) Destroy(rotorAudio);
            Destroy(heli.gameObject);

            PlayerPrefs.SetInt(PREF_WORLD2_INTRO, 1);
            PlayerPrefs.Save();
            worldTransitionPlaying = false;
            if (mapFxBlocker != null) mapFxBlocker.SetActive(false);
            if (forestToCityBtn != null) forestToCityBtn.SetActive(true);
            world2IntroRoutine = null;
            SetCityView(true);   // shows the parked chopper and starts the node 9 pulse
        }

        private AudioSource world2RotorAudio;

        private void CleanupWorld2IntroPieces()
        {
            Transform h = levelMapArtContainerRect != null ? levelMapArtContainerRect.Find("FlyingHeli") : null;
            if (h == null && cityArtRt != null) h = cityArtRt.Find("FlyingHeli");
            if (h != null) Destroy(h.gameObject);
            Transform f = levelMapPanel != null ? levelMapPanel.transform.Find("MapFade") : null;
            if (f != null) Destroy(f.gameObject);
            if (world2RotorAudio != null) Destroy(world2RotorAudio);
            if (levelMapArtContainerRect != null) levelMapArtContainerRect.anchoredPosition = Vector2.zero;
        }

        private Image NewFadeOverlay()
        {
            if (levelMapPanel == null) return null;
            GameObject go = new GameObject("MapFade", typeof(RectTransform));
            go.transform.SetParent(levelMapPanel.transform, false);
            Stretch(go.GetComponent<RectTransform>());
            Image img = go.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = false;
            go.transform.SetAsLastSibling();
            return img;
        }

        private void ShowMapBanner(RectTransform art, string text, Color color, float y, float hold, bool toastPill = false)
        {
            GameObject go = new GameObject("MapBanner", typeof(RectTransform));
            go.transform.SetParent(art, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(toastPill ? 0.12f : 0.03f, y - (toastPill ? 0.034f : 0.05f));
            rt.anchorMax = new Vector2(toastPill ? 0.88f : 0.97f, y + (toastPill ? 0.034f : 0.05f));
            rt.offsetMin = rt.offsetMax = Vector2.zero;

            if (toastPill)
            {
                Image pillBg = go.AddComponent<Image>();
                Sprite pill = LoadSpriteFromUI(MenuHDPath + "Menu_Hud_Pill");
                if (pill != null) { pillBg.sprite = pill; pillBg.type = Image.Type.Sliced; pillBg.color = new Color(0.14f, 0.05f, 0.05f, 0.94f); }
                else pillBg.color = new Color(0.08f, 0.04f, 0.04f, 0.92f);
                pillBg.raycastTarget = false;
            }

            GameObject vis = new GameObject("Visual", typeof(RectTransform));
            vis.transform.SetParent(go.transform, false);
            ShopResponsiveFitter fit = vis.AddComponent<ShopResponsiveFitter>();
            fit.designSize = toastPill ? new Vector2(820f, 110f) : new Vector2(1000f, 190f);
            fit.minScale = 0.2f;
            fit.maxScale = 4f;
            TextMeshProUGUI t = CreateText("Text", vis.transform, text, toastPill ? 44 : 96, color, TextAlignmentOptions.Center, true);
            t.enableAutoSizing = true;   // long names ("LOST JUNGLE CITY UNLOCKED!") shrink to fit
            t.fontSizeMin = 24f;
            t.fontSizeMax = toastPill ? 44f : 96f;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            StyleShopTmp(t, new Color(0.10f, 0.04f, 0.06f, 1f), 0.28f, true);
            Stretch(t.rectTransform);
            StartCoroutine(AnimateMapBanner(go, hold));
        }

        private void ShowMapToast(string text)
        {
            RectTransform art = cityViewActive ? cityArtRt : levelMapArtContainerRect;
            if (art == null) return;
            Transform old = art.Find("MapBanner");
            if (old != null) Destroy(old.gameObject);
            ShowMapBanner(art, text, new Color(1f, 0.86f, 0.35f, 1f), cityViewActive ? 0.70f : 0.815f, 1.45f, true);
        }

        private IEnumerator AnimateMapBanner(GameObject go, float hold)
        {
            Transform tr = go.transform;
            CanvasGroup cg = go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            for (float t = 0f; t < 0.3f && go != null; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.3f;
                float s = k < 0.7f ? Mathf.Lerp(0.3f, 1.15f, k / 0.7f) : Mathf.Lerp(1.15f, 1f, (k - 0.7f) / 0.3f);
                tr.localScale = new Vector3(s, s, 1f);
                cg.alpha = Mathf.Clamp01(k * 2f);
                yield return null;
            }
            if (go == null) yield break;
            tr.localScale = Vector3.one;
            cg.alpha = 1f;
            yield return WaitUnscaled(hold);
            for (float t = 0f; t < 0.35f && go != null; t += Time.unscaledDeltaTime)
            {
                cg.alpha = 1f - t / 0.35f;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        #endregion

        #region Helpers

        private static IEnumerator WaitUnscaled(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        private static float EaseOutCubic(float k) { k = Mathf.Clamp01(k); return 1f - (1f - k) * (1f - k) * (1f - k); }

        private static Vector2 Bezier(Vector2 a, Vector2 c, Vector2 b, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * c + t * t * b;
        }

        /// <summary>Places a box centred at a normalised point on the 9:16 map art, normWidth wide, keeping its pixel aspect.</summary>
        private static void SetArtBox(RectTransform rt, Vector2 center, float normWidth, float aspect)
        {
            const float artAspect = 1152f / 2048f;
            Vector2 half = new Vector2(normWidth * 0.5f, normWidth * artAspect / aspect * 0.5f);
            rt.anchorMin = center - half;
            rt.anchorMax = center + half;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static Image NewArtImage(Transform parent, string name, Sprite sp, Vector2 center, float normWidth, float aspect)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.sprite = sp;
            img.raycastTarget = false;
            if (sp == null) img.color = new Color(0.9f, 0.1f, 0.1f, 0.8f);
            SetArtBox(go.GetComponent<RectTransform>(), center, normWidth, aspect);
            return img;
        }

        private static Image NewChildImage(Transform parent, string name, Sprite sp, Vector2 offMin, Vector2 offMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
            Image img = go.AddComponent<Image>();
            img.sprite = sp;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        #endregion
    }
}
