using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using MobControl.Ads;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.Level;

namespace MobControl.UI
{
    /// <summary>
    /// Ad placements (user's plan):
    ///  • Home screen: small banner at the top (over the ZOMBIE RAGE title).
    ///  • Level won: interstitial when leaving the victory screen (Next / Replay / Menu), plus a rewarded
    ///    "x3 COINS" button under the victory card.
    ///  • Level lost: a SECOND CHANCE popup before the defeat card —
    ///      CONTINUE (rewarded)        → revive on the spot with full HP, zombies around the squad blown away;
    ///      CALL HELICOPTER (rewarded) → revive + a helicopter parks in FRONT of the squad and fires at the boss / horde ahead.
    ///    "No thanks" (or the countdown running out) shows the normal defeat card with an interstitial.
    /// One second chance per run. Every ad call is a no-op that falls straight through if no ad is loaded.
    /// </summary>
    public partial class ZombieRunnerUIManager
    {
        private const float SECOND_CHANCE_SECONDS = 6f;
        private const int VICTORY_AD_MULTIPLIER = 3;

        private GameObject secondChancePanel;
        private TextMeshProUGUI secondChanceCountdownText;
        private TextMeshProUGUI secondChanceReasonText;
        private bool secondChanceOpen;
        private bool secondChanceUsed;
        private bool secondChanceDeclined;
        private bool secondChanceBusy;      // an ad is on screen: the countdown waits
        private float secondChanceLeft;
        private float defeatTime;
        private string pendingDefeatTitle, pendingDefeatSub;

        private GameObject victoryAdButton;
        private TextMeshProUGUI victoryAdLabel;
        private int lastVictoryCoins;
        private bool victoryAdClaimed;
        private bool victoryExitPending;   // a victory button was tapped: ignore the second hit (button + screen-tap fallback)

        private static Sprite s_adRoundSprite;

        // ───────────────────────── hooks called from the main file ─────────────────────────

        /// <summary>New run (StartMission): the second chance and the x3 claim are available again.</summary>
        private void ResetAdRunState()
        {
            secondChanceUsed = false;
            secondChanceDeclined = false;
            secondChanceOpen = false;
            secondChanceBusy = false;
            victoryAdClaimed = false;
            victoryExitPending = false;
            if (secondChancePanel != null) secondChancePanel.SetActive(false);
            if (victoryAdButton != null) victoryAdButton.SetActive(false);
        }

        /// <summary>Banner only on the home screen.</summary>
        private void UpdateHomeBanner()
        {
            var ads = AdManager.Instance;
            if (ads == null) return;
            if (currentState == ScreenState.HomeScreen) ads.ShowBanner();
            else ads.HideBanner();
        }

        /// <summary>Victory buttons: interstitial first (if one is due), then the button's action.</summary>
        /// <param name="always">Next Level (user): show the ad every time one is loaded — even right after the x3 ad.</param>
        private void ShowInterstitialThen(System.Action next, bool always = false)
        {
            if (victoryExitPending) return;   // one tap reaches both the button and the screen-tap fallback
            victoryExitPending = true;
            var ads = AdManager.Instance;
            // Replay / Menu: skip it if the player just watched the x3 coins ad
            if (ads == null || (victoryAdClaimed && !always)) { next?.Invoke(); return; }
            if (always && !ads.IsInterstitialReady && ads.IsInitialized)
            {
                StartCoroutine(WaitForInterstitialThen(ads, next));
                return;
            }
            ads.ShowInterstitialAd(next, ignoreCooldown: always);
        }

        /// <summary>Next Level with no ad loaded yet: give it up to 2.5 s to arrive, then carry on either way.</summary>
        private IEnumerator WaitForInterstitialThen(AdManager ads, System.Action next)
        {
            ads.PreloadInterstitial();
            float waited = 0f;
            while (!ads.IsInterstitialReady && waited < 2.5f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            ads.ShowInterstitialAd(next, ignoreCooldown: true);
        }

        /// <summary>Defeat card is up: the "in between" interstitial (cool-down protected inside AdManager).</summary>
        private void ShowDefeatInterstitial()
        {
            AdManager.Instance?.ShowInterstitialAd();
        }

        /// <summary>
        /// Called by TriggerDefeatWithReason before the defeat card. Returns true if the second-chance popup took over.
        /// </summary>
        private bool TryOfferSecondChance(string title, string subtitle)
        {
            if (secondChanceUsed || secondChanceDeclined || secondChanceOpen) return false;
            var ads = AdManager.Instance;
            if (ads == null || !ads.IsRewardedReady) return false;
            if (playerRunner == null) playerRunner = PlayerRunnerController.Instance ?? FindAnyObjectByType<PlayerRunnerController>();
            if (playerRunner == null || !playerRunner.IsDead) return false;   // debug/forced defeat screens: no revive

            pendingDefeatTitle = title;
            pendingDefeatSub = subtitle;
            defeatTime = Time.time;
            secondChanceOpen = true;
            secondChanceBusy = false;
            secondChanceLeft = SECOND_CHANCE_SECONDS;

            EnsureEventSystem();
            EnsureSecondChancePanel();
            if (secondChanceReasonText != null) secondChanceReasonText.text = string.IsNullOrEmpty(title) ? "YOU WERE OVERWHELMED!" : title;
            secondChancePanel.SetActive(true);
            secondChancePanel.transform.SetAsLastSibling();
            StartCoroutine(SecondChancePopIn());
            Time.timeScale = 0f;   // freeze the scene behind the popup
            StartCoroutine(SecondChanceCountdown());
            return true;
        }

        /// <summary>Victory shown: remember the coins and offer the x3 button.</summary>
        private void OnVictoryShownForAds(int coinsEarned)
        {
            lastVictoryCoins = Mathf.Max(0, coinsEarned);
            victoryAdClaimed = false;
            victoryExitPending = false;
            EnsureVictoryAdButton();
            if (victoryAdButton == null) return;
            var ads = AdManager.Instance;
            bool show = ads != null && ads.IsRewardedReady && lastVictoryCoins > 0;
            victoryAdButton.SetActive(show);
            ApplyVictoryGap(show);
            if (show) SetVictoryAdState(false);
        }

        // ───────────────────────── second chance popup ─────────────────────────

        private IEnumerator SecondChanceCountdown()
        {
            while (secondChanceOpen)
            {
                if (!secondChanceBusy)
                {
                    secondChanceLeft -= Time.unscaledDeltaTime;
                    if (secondChanceCountdownText != null) secondChanceCountdownText.text = Mathf.CeilToInt(Mathf.Max(0f, secondChanceLeft)).ToString();
                    if (secondChanceRing != null)
                    {
                        float k = Mathf.Clamp01(secondChanceLeft / SECOND_CHANCE_SECONDS);
                        secondChanceRing.fillAmount = k;
                        Color c = Color.Lerp(new Color(1f, 0.25f, 0.18f, 1f), new Color(1f, 0.8f, 0.16f, 1f), Mathf.Clamp01((k - 0.15f) / 0.35f));
                        secondChanceRing.color = c;
                        if (secondChanceRingGlow != null)
                        {
                            // heartbeat glow, faster as time runs out
                            float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(10f, 4f, k));
                            secondChanceRingGlow.color = new Color(c.r, c.g * 0.85f, c.b, 0.12f + 0.16f * beat);
                        }
                    }
                    if (secondChanceLeft <= 0f) { DeclineSecondChance(); yield break; }
                }
                yield return null;
            }
        }

        private void OnSecondChanceAdClicked(bool helicopter)
        {
            if (!secondChanceOpen || secondChanceBusy) return;
            var ads = AdManager.Instance;
            if (ads == null) { DeclineSecondChance(); return; }
            secondChanceBusy = true;
            bool earned = false;
            ads.ShowRewardedAd(
                onRewardEarned: () => earned = true,
                onAdClosed: () =>
                {
                    secondChanceBusy = false;
                    if (!secondChanceOpen) return;
                    if (earned) ReviveFromSecondChance(helicopter);
                    else if (!ads.IsRewardedReady) DeclineSecondChance();   // no ad to watch: don't leave a dead button
                });
        }

        private void DeclineSecondChance()
        {
            if (!secondChanceOpen) return;
            secondChanceOpen = false;
            secondChanceDeclined = true;
            if (secondChancePanel != null) secondChancePanel.SetActive(false);
            Time.timeScale = 1f;
            isFinishedHandled = false;   // let the normal defeat flow run now
            TriggerDefeatWithReason(pendingDefeatTitle, pendingDefeatSub);
        }

        private void ReviveFromSecondChance(bool helicopter)
        {
            secondChanceOpen = false;
            secondChanceUsed = true;
            if (secondChancePanel != null) secondChancePanel.SetActive(false);
            Time.timeScale = 1f;

            if (playerRunner == null) playerRunner = PlayerRunnerController.Instance ?? FindAnyObjectByType<PlayerRunnerController>();
            if (playerRunner == null) { DeclineSecondChance(); return; }

            playerRunner.Revive(helicopter ? 6f : 3.5f);

            // the road only restarts if the death itself stopped it (arena levels hold the road still on purpose)
            var road = EndlessRoadManager.Instance;
            if (road != null && !road.IsRunning && road.LastStopTime >= defeatTime - 0.5f) road.SetRunning(true);

            isFinishedHandled = false;
            isGameActive = true;
            SwitchToPanel(gameplayHudPanel);
            LockPlayer(false);

            // whatever killed the squad is right on top of it: blow the immediate area clear
            Vector3 p = playerRunner.transform.position;
            AdRescueStrike.Blast(p + Vector3.forward * 3f, 7.5f, false, true);
            ShowMultiplierPop(helicopter ? "AIR SUPPORT!" : "REVIVED!");

            if (helicopter) AdRescueStrike.CallHelicopter(playerRunner.transform);
        }

        // ── Second chance card ──
        // Same art family as the victory / defeat cards: the Zombie Rage defeat card (1086x1448, knocked-out
        // soldier + zombies + red banner) is cut just above its painted TRY AGAIN button and just below MISSION
        // MENU; one plain interior row is stretched in between to make room for the countdown and the ad buttons:
        //   ZOMBIE RAGE → zombies → [SECOND CHANCE!] → reason → countdown ring → CONTINUE → CALL HELICOPTER → No thanks
        // The art is sampled from the raw TEXTURE (full 1086x1448), never the sprite rect: the sprite's rect can be
        // trimmed to the opaque area (the art has transparent margins), which shifted every cut ~110 px.
        private const float SC_ART_W = 1086f, SC_ART_H = 1448f;
        private const float SC_TOP_END = 940f;       // art rows 0..940 (top): logo, scene, banner, plain interior
        private const float SC_SLICE_ROW = 900f;     // plain interior row stretched into the gap
        private const float SC_BOTTOM_START = 1222f; // art rows 1222..1322: bottom rail + rocks (below is transparent)
        private const float SC_BOTTOM_END = 1322f;
        private const float SC_GAP = 672f;
        private const float SC_TOTAL = SC_TOP_END + SC_GAP + (SC_BOTTOM_END - SC_BOTTOM_START);

        private RectTransform secondChanceCard;
        private Image secondChanceRing;
        private Image secondChanceRingGlow;
        private static Sprite s_scRingSprite;

        private void EnsureSecondChancePanel()
        {
            if (secondChancePanel != null) return;
            if (mainCanvas == null) EnsureUIBuilt();
            if (mainCanvas == null) return;

            secondChancePanel = new GameObject("SecondChancePanel");
            secondChancePanel.transform.SetParent(mainCanvas.transform, false);
            var prt = secondChancePanel.AddComponent<RectTransform>();
            SetAnchors(prt, Vector2.zero, Vector2.one);
            var dim = secondChancePanel.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.04f, 0.08f, 0.86f);   // same vignette as the victory / defeat screens
            dim.raycastTarget = true;

            // card holder: fits any screen (inside a small margin), keeps the art's proportions
            var holderGo = new GameObject("SecondChanceCard");
            holderGo.transform.SetParent(secondChancePanel.transform, false);
            secondChanceCard = holderGo.AddComponent<RectTransform>();
            SetAnchors(secondChanceCard, new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f));
            var fit = holderGo.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = SC_ART_W / SC_TOTAL;

            Texture tex = Resources.Load<Texture2D>("UI/DefeatScreen/00_clean_defeat_modal");
            if (tex == null) { Sprite s = LoadSpriteFromFile("Resources/UI/DefeatScreen/00_clean_defeat_modal.png"); tex = s != null ? s.texture : null; }
            if (tex != null)
            {
                // srcTop/srcBot: art rows from the top; dstTop/dstBot: rows on the assembled card
                void Part(string name, float srcTop, float srcBot, float dstTop, float dstBot)
                {
                    var go = new GameObject(name, typeof(RectTransform));
                    go.transform.SetParent(secondChanceCard, false);
                    var raw = go.AddComponent<RawImage>();
                    raw.texture = tex;
                    float v0 = 1f - srcBot / SC_ART_H, v1 = 1f - srcTop / SC_ART_H;
                    raw.uvRect = new Rect(0f, v0, 1f, v1 - v0);
                    raw.raycastTarget = false;
                    ScPlace(go.GetComponent<RectTransform>(), 0f, dstTop, SC_ART_W, dstBot);
                }
                Part("CardTop", 0f, SC_TOP_END, 0f, SC_TOP_END);
                Part("CardStretch", SC_SLICE_ROW, SC_SLICE_ROW + 1f, SC_TOP_END, SC_TOP_END + SC_GAP);
                Part("CardBottom", SC_BOTTOM_START, SC_BOTTOM_END, SC_TOP_END + SC_GAP, SC_TOTAL);
            }
            else
            {
                var bg = AdPanel("CardFallback", secondChanceCard, new Vector2(0.06f, 0.02f), new Vector2(0.94f, 0.6f), new Color(0.11f, 0.14f, 0.22f, 0.98f));
                bg.SetAsFirstSibling();
            }

            // title on the red stone banner — chunky white letters, dark red outline + drop shadow (like "CRASHED!")
            var title = CreateText("Title", secondChanceCard, "SECOND CHANCE!", 64, Color.white, TextAlignmentOptions.Center, true);
            ScPlace(title.rectTransform, 205f, 652f, 881f, 762f);
            title.enableAutoSizing = true; title.fontSizeMin = 24; title.fontSizeMax = 64;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            StyleShopTmp(title, new Color(0.36f, 0.03f, 0.04f, 1f), 0.3f, true);

            secondChanceReasonText = CreateText("Reason", secondChanceCard, "YOU WERE OVERWHELMED!", 34, new Color(1f, 0.8f, 0.28f, 1f), TextAlignmentOptions.Center, true);
            ScPlace(secondChanceReasonText.rectTransform, 190f, 792f, 896f, 852f);
            secondChanceReasonText.enableAutoSizing = true;
            secondChanceReasonText.fontSizeMin = 16; secondChanceReasonText.fontSizeMax = 34;
            secondChanceReasonText.textWrappingMode = TextWrappingModes.NoWrap;
            StyleShopTmp(secondChanceReasonText, new Color(0.18f, 0.06f, 0.02f, 1f), 0.22f, false);

            // countdown: warm glow, dark disc, track + draining gold ring, big number
            var ringRoot = new GameObject("Countdown").AddComponent<RectTransform>();
            ringRoot.SetParent(secondChanceCard, false);
            ScPlace(ringRoot, 543f - 92f, 864f, 543f + 92f, 1048f);
            secondChanceRingGlow = new GameObject("Glow").AddComponent<Image>();
            secondChanceRingGlow.transform.SetParent(ringRoot, false);
            SetAnchors(secondChanceRingGlow.rectTransform, new Vector2(-0.35f, -0.35f), new Vector2(1.35f, 1.35f));
            secondChanceRingGlow.sprite = GetCircleBadgeSprite();
            secondChanceRingGlow.color = new Color(1f, 0.7f, 0.15f, 0.18f);
            secondChanceRingGlow.raycastTarget = false;
            var disc = new GameObject("Disc").AddComponent<Image>();
            disc.transform.SetParent(ringRoot, false);
            SetAnchors(disc.rectTransform, Vector2.zero, Vector2.one);
            disc.sprite = GetCircleBadgeSprite();
            disc.color = new Color(0.05f, 0.07f, 0.12f, 1f);
            disc.raycastTarget = false;
            var track = new GameObject("Track").AddComponent<Image>();
            track.transform.SetParent(ringRoot, false);
            SetAnchors(track.rectTransform, Vector2.zero, Vector2.one);
            track.sprite = ScRingSprite();
            track.color = new Color(0.2f, 0.24f, 0.34f, 1f);
            track.raycastTarget = false;
            secondChanceRing = new GameObject("Ring").AddComponent<Image>();
            secondChanceRing.transform.SetParent(ringRoot, false);
            SetAnchors(secondChanceRing.rectTransform, Vector2.zero, Vector2.one);
            secondChanceRing.sprite = ScRingSprite();
            secondChanceRing.type = Image.Type.Filled;
            secondChanceRing.fillMethod = Image.FillMethod.Radial360;
            secondChanceRing.fillOrigin = (int)Image.Origin360.Top;
            secondChanceRing.fillClockwise = false;
            secondChanceRing.fillAmount = 1f;
            secondChanceRing.color = new Color(1f, 0.8f, 0.16f, 1f);
            secondChanceRing.raycastTarget = false;
            secondChanceCountdownText = CreateText("Number", ringRoot, "6", 90, Color.white, TextAlignmentOptions.Center, true);
            secondChanceCountdownText.enableAutoSizing = true;
            secondChanceCountdownText.fontSizeMin = 20; secondChanceCountdownText.fontSizeMax = 90;
            SetAnchors(secondChanceCountdownText.rectTransform, new Vector2(0.2f, 0.16f), new Vector2(0.8f, 0.86f));
            StyleShopTmp(secondChanceCountdownText, new Color(0.03f, 0.04f, 0.08f, 1f), 0.25f, true);

            // the two ad buttons: same glossy 3D button art as the shop / home / victory x3 button
            var cont = ScButton("ContinueButton", 172f, 1072f, 914f, 1302f, "UI/Btn_3D_Green", new Color(0.2f, 0.75f, 0.25f),
                "CONTINUE", "WATCH AD - REVIVE WITH FULL HP", new Color(0.02f, 0.25f, 0.06f, 1f), new Color(0.02f, 0.3f, 0.06f, 1f), () => OnSecondChanceAdClicked(false));
            ScIcon(cont, ScPlaySprite(), new Vector2(0.06f, 0.3f), new Vector2(0.19f, 0.84f));
            cont.gameObject.AddComponent<AdPulse>();

            var heli = ScButton("HelicopterButton", 172f, 1318f, 914f, 1548f, "UI/Btn_3D_Gold", new Color(1f, 0.72f, 0.1f),
                "CALL HELICOPTER", "WATCH AD - AIR STRIKE + REVIVE", new Color(0.42f, 0.17f, 0.02f, 1f), new Color(0.45f, 0.2f, 0.02f, 1f), () => OnSecondChanceAdClicked(true));
            ScIcon(heli, LoadSpriteFromFile("Resources/UI/MenuHD/Menu_MapHeli.png"), new Vector2(-0.04f, 0.06f), new Vector2(0.24f, 1.12f));

            // "No thanks" — quiet text link under the buttons
            var noGo = new GameObject("NoThanksButton");
            noGo.transform.SetParent(secondChanceCard, false);
            var noRt = noGo.AddComponent<RectTransform>();
            ScPlace(noRt, 343f, 1556f, 743f, 1608f);
            var noImg = noGo.AddComponent<Image>();
            noImg.color = new Color(1f, 1f, 1f, 0.001f);
            var noBtn = noGo.AddComponent<Button>();
            noBtn.targetGraphic = noImg;
            noBtn.onClick.AddListener(() => { MobControl.Audio.ZombieSoundManager.Instance?.PlayUIClick(); DeclineSecondChance(); });
            var noTxt = CreateText("Label", noGo.transform, "NO THANKS", 30, new Color(0.72f, 0.78f, 0.9f, 1f), TextAlignmentOptions.Center, true);
            noTxt.enableAutoSizing = true; noTxt.fontSizeMin = 14; noTxt.fontSizeMax = 30;
            StyleShopTmp(noTxt, new Color(0.03f, 0.04f, 0.08f, 1f), 0.15f, false);

            secondChancePanel.SetActive(false);
        }

        /// <summary>Places a rect on the assembled second-chance card, in card pixels (x from the left, y from the top).</summary>
        private static void ScPlace(RectTransform rt, float xL, float yTop, float xR, float yBot)
        {
            rt.anchorMin = new Vector2(xL / SC_ART_W, 1f - yBot / SC_TOTAL);
            rt.anchorMax = new Vector2(xR / SC_ART_W, 1f - yTop / SC_TOTAL);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        private RectTransform ScButton(string name, float xL, float yTop, float xR, float yBot, string sprite, Color fallback,
                                       string label, string sub, Color labelOutline, Color subColor, System.Action onClick)
        {
            var go = new GameObject(name);
            go.transform.SetParent(secondChanceCard, false);
            var rt = go.AddComponent<RectTransform>();
            ScPlace(rt, xL, yTop, xR, yBot);

            var face = new GameObject("Face").AddComponent<Image>();
            face.transform.SetParent(rt, false);
            SetAnchors(face.rectTransform, Vector2.zero, Vector2.one);
            Sprite sp = LoadResourceSprite(sprite);
            if (sp != null) face.sprite = sp;
            else { face.sprite = AdRoundSprite(); face.type = Image.Type.Sliced; face.color = fallback; }
            face.raycastTarget = true;
            var btn = face.gameObject.AddComponent<Button>();
            btn.targetGraphic = face;
            var cb = btn.colors; cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f); cb.fadeDuration = 0.06f; btn.colors = cb;
            btn.onClick.AddListener(() => { MobControl.Audio.ZombieSoundManager.Instance?.PlayUIClick(); onClick?.Invoke(); });

            // text sits on the button's top face (the art has a darker lip along the bottom)
            var main = CreateText("Label", face.transform, label, 60, Color.white, TextAlignmentOptions.Center, true);
            SetAnchors(main.rectTransform, new Vector2(0.21f, 0.42f), new Vector2(0.95f, 0.9f));
            main.enableAutoSizing = true; main.fontSizeMin = 18; main.fontSizeMax = 60;
            main.textWrappingMode = TextWrappingModes.NoWrap;
            StyleShopTmp(main, labelOutline, 0.28f, true);

            var small = CreateText("Sub", face.transform, sub, 26, subColor, TextAlignmentOptions.Center, true);
            SetAnchors(small.rectTransform, new Vector2(0.21f, 0.2f), new Vector2(0.95f, 0.43f));
            small.enableAutoSizing = true; small.fontSizeMin = 10; small.fontSizeMax = 26;
            small.textWrappingMode = TextWrappingModes.NoWrap;
            StyleShopTmp(small, subColor, 0f, false);
            return rt;
        }

        private static Sprite s_scPlaySprite;

        /// <summary>White "play" triangle with a dark outline (watch-ad icon on the CONTINUE button).</summary>
        private static Sprite ScPlaySprite()
        {
            if (s_scPlaySprite != null) return s_scPlaySprite;
            const int S = 96;
            const float OUTLINE = 7f;
            Vector2 a = new Vector2(26f, 14f), b = new Vector2(26f, 82f), c = new Vector2(82f, 48f);
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            Color dark = new Color(0.03f, 0.18f, 0.05f, 1f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    // signed distance to the edges, positive inside (a → c → b is counter-clockwise)
                    float d = Mathf.Min(ScEdgeDist(a, c, p), Mathf.Min(ScEdgeDist(c, b, p), ScEdgeDist(b, a, p)));
                    Color col = Color.Lerp(dark, Color.white, Mathf.Clamp01(d + 0.5f));
                    col.a = Mathf.Clamp01(d + OUTLINE + 0.5f);
                    px[y * S + x] = col;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_scPlaySprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            return s_scPlaySprite;
        }

        private static float ScEdgeDist(Vector2 from, Vector2 to, Vector2 p)
        {
            Vector2 e = (to - from).normalized;
            return e.x * (p.y - from.y) - e.y * (p.x - from.x);
        }

        private static void ScIcon(RectTransform button, Sprite sp, Vector2 min, Vector2 max)
        {
            if (sp == null) return;
            var img = new GameObject("Icon").AddComponent<Image>();
            img.transform.SetParent(button, false);
            SetAnchors(img.rectTransform, min, max);
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }

        /// <summary>Anti-aliased white ring (for the radial countdown).</summary>
        private static Sprite ScRingSprite()
        {
            if (s_scRingSprite != null) return s_scRingSprite;
            const int S = 128;
            const float Ro = 62f, Ri = 50f;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - S * 0.5f) * (x + 0.5f - S * 0.5f) + (y + 0.5f - S * 0.5f) * (y + 0.5f - S * 0.5f));
                    float a = Mathf.Clamp01(Ro - d + 0.5f) * Mathf.Clamp01(d - Ri + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_scRingSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            return s_scRingSprite;
        }

        /// <summary>Pop-in like the victory card (runs on unscaled time: the game is frozen behind the popup).</summary>
        private IEnumerator SecondChancePopIn()
        {
            if (secondChanceCard == null) yield break;
            Transform tr = secondChanceCard;
            for (float t = 0f; t < 0.32f; t += Time.unscaledDeltaTime)
            {
                if (tr == null) yield break;
                float k = t / 0.32f;
                float s = k < 0.7f ? Mathf.Lerp(0.55f, 1.06f, k / 0.7f) : Mathf.Lerp(1.06f, 1f, (k - 0.7f) / 0.3f);
                tr.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            if (tr != null) tr.localScale = Vector3.one;
        }

        // ───────────────────────── victory x3 coins ─────────────────────────

        // ── Victory card with a built-in "x3 COINS" row ──
        // The card art (00_master_victory_modal.png, 1024x1365) is one flat picture with its buttons painted in, so
        // the card is cut in two just under the coin bar (art row 955 = plain dark interior + plain side rails) and
        // that 1-px row is stretched to open a gap. The gold x3 button sits in the gap, straight under "+100 COINS":
        //   ★★★ → [+100 COINS] → [🪙 x3 COINS · WATCH AD +200] → NEXT LEVEL → REPLAY → MENU
        // No ad loaded → the gap is closed and the card looks exactly like the original art.
        private const float VICTORY_SPLIT = 0.300f;   // fraction of the card height, from the bottom
        private const float VICTORY_GAP = 0.125f;     // gap height as a fraction of the original card height
        private RectTransform victoryHolder, victoryTopPart, victorySlicePart, victoryBottomPart;
        private AspectRatioFitter victoryHolderFitter;
        private float victoryArtAspect = 1024f / 1365f;
        private TextMeshProUGUI victoryAdMainLabel;
        private Image victoryAdFace;

        /// <summary>BuildVictoryPanel made a fresh card: everything here is rebuilt on the next victory.</summary>
        private void OnVictoryPanelBuilt()
        {
            victoryAdButton = null;
            victoryHolder = victoryTopPart = victorySlicePart = victoryBottomPart = null;
            victoryHolderFitter = null;
        }

        private void EnsureVictoryAdButton()
        {
            if (victoryAdButton != null) return;
            if (!RestructureVictoryCard()) return;

            var row = new GameObject("WatchAdTripleCoins");
            row.transform.SetParent(victorySlicePart, false);
            var rowRt = row.AddComponent<RectTransform>();
            SetAnchors(rowRt, new Vector2(0.232f, 0.06f), new Vector2(0.828f, 0.98f));   // lined up with the painted NEXT LEVEL button

            // clean gold 3D button art from Resources/UI (same family as the shop / home buttons)
            var face = new GameObject("Face");
            face.transform.SetParent(rowRt, false);
            var faceRt = face.AddComponent<RectTransform>();
            SetAnchors(faceRt, Vector2.zero, Vector2.one);
            victoryAdFace = face.AddComponent<Image>();
            Sprite gold = LoadResourceSprite("UI/Btn_3D_Gold");
            if (gold != null) { victoryAdFace.sprite = gold; victoryAdFace.type = Image.Type.Simple; victoryAdFace.preserveAspect = false; }
            else { victoryAdFace.sprite = AdRoundSprite(); victoryAdFace.type = Image.Type.Sliced; victoryAdFace.color = new Color(1f, 0.72f, 0.1f); }
            victoryAdFace.raycastTarget = true;
            var btn = face.AddComponent<Button>();
            btn.targetGraphic = victoryAdFace;
            var cb = btn.colors; cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f); cb.fadeDuration = 0.06f; btn.colors = cb;
            btn.onClick.AddListener(() => { MobControl.Audio.ZombieSoundManager.Instance?.PlayUIClick(); OnVictoryAdClicked(); });

            // coin stack on the left, overhanging the button edge a little
            var coins = new GameObject("CoinStack");
            coins.transform.SetParent(faceRt, false);
            var coinsRt = coins.AddComponent<RectTransform>();
            SetAnchors(coinsRt, new Vector2(0.02f, -0.06f), new Vector2(0.25f, 1.08f));
            var coinsImg = coins.AddComponent<Image>();
            coinsImg.sprite = LoadResourceSprite("UI/MenuHD/Menu_Daily_CoinStack");
            coinsImg.preserveAspect = true;
            coinsImg.raycastTarget = false;
            coins.SetActive(coinsImg.sprite != null);

            victoryAdMainLabel = CreateText("Label", faceRt, "x3 COINS", 46, Color.white, TextAlignmentOptions.Center, true);
            SetAnchors(victoryAdMainLabel.rectTransform, new Vector2(0.25f, 0.40f), new Vector2(0.97f, 0.94f));
            victoryAdMainLabel.enableAutoSizing = true; victoryAdMainLabel.fontSizeMin = 20; victoryAdMainLabel.fontSizeMax = 46;
            AdOutline(victoryAdMainLabel, 0.16f);

            victoryAdLabel = CreateText("Sub", faceRt, "WATCH AD", 26, new Color(0.36f, 0.15f, 0.02f, 1f), TextAlignmentOptions.Center, true);
            SetAnchors(victoryAdLabel.rectTransform, new Vector2(0.25f, 0.12f), new Vector2(0.97f, 0.46f));
            victoryAdLabel.enableAutoSizing = true; victoryAdLabel.fontSizeMin = 12; victoryAdLabel.fontSizeMax = 26;

            victoryAdButton = row;
            victoryAdButton.AddComponent<AdPulse>();
        }

        private static Sprite LoadResourceSprite(string path)
        {
            var sp = Resources.Load<Sprite>(path);
            if (sp != null) return sp;
            var tex = Resources.Load<Texture2D>(path);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        /// <summary>Cuts the flat card art into top / stretchable row / bottom (once per built card). False if not possible.</summary>
        private bool RestructureVictoryCard()
        {
            if (victoryHolder != null) return true;
            var card = victoryCardRect;
            if (card == null) return false;
            var cardImg = card.GetComponent<Image>();
            Sprite sp = cardImg != null ? cardImg.sprite : null;
            if (sp == null || sp.texture == null) return false;

            Texture tex = sp.texture;
            Rect tr = sp.textureRect;
            victoryArtAspect = tr.width / tr.height;
            Rect uvBase = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

            var holderGo = new GameObject("VictoryCardHolder");
            holderGo.transform.SetParent(card.parent, false);
            holderGo.transform.SetSiblingIndex(card.GetSiblingIndex());
            victoryHolder = holderGo.AddComponent<RectTransform>();
            victoryHolder.anchorMin = card.anchorMin; victoryHolder.anchorMax = card.anchorMax;
            victoryHolder.offsetMin = card.offsetMin; victoryHolder.offsetMax = card.offsetMax;
            victoryHolderFitter = holderGo.AddComponent<AspectRatioFitter>();
            victoryHolderFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            victoryHolderFitter.aspectRatio = victoryArtAspect;

            RectTransform Part(string name, float v0, float v1)
            {
                var go = new GameObject(name);
                go.transform.SetParent(victoryHolder, false);
                var rt = go.AddComponent<RectTransform>();
                var raw = go.AddComponent<RawImage>();
                raw.texture = tex;
                raw.uvRect = new Rect(uvBase.x, uvBase.y + v0 * uvBase.height, uvBase.width, (v1 - v0) * uvBase.height);
                raw.raycastTarget = false;
                return rt;
            }
            float oneRow = 1f / Mathf.Max(1f, tr.height);
            victoryTopPart = Part("CardTop", VICTORY_SPLIT, 1f);
            victorySlicePart = Part("CardStretchRow", VICTORY_SPLIT, VICTORY_SPLIT + oneRow);
            victoryBottomPart = Part("CardBottom", 0f, VICTORY_SPLIT);

            // move everything that lived on the flat card onto the right half, anchors re-mapped
            var kids = new System.Collections.Generic.List<RectTransform>();
            foreach (Transform t in card) if (t is RectTransform r) kids.Add(r);
            foreach (var k in kids)
            {
                Vector2 mn = k.anchorMin, mx = k.anchorMax, oMin = k.offsetMin, oMax = k.offsetMax;
                if (mn.x < 0f)   // edge fades (anchored past the card's sides): stay on the outer edges, behind the art
                {
                    k.SetParent(victoryHolder, false);
                    k.SetAsFirstSibling();
                }
                else if ((mn.y + mx.y) * 0.5f >= VICTORY_SPLIT)
                {
                    k.SetParent(victoryTopPart, false);
                    mn.y = (mn.y - VICTORY_SPLIT) / (1f - VICTORY_SPLIT); mx.y = (mx.y - VICTORY_SPLIT) / (1f - VICTORY_SPLIT);
                }
                else
                {
                    k.SetParent(victoryBottomPart, false);
                    mn.y /= VICTORY_SPLIT; mx.y /= VICTORY_SPLIT;
                }
                k.anchorMin = mn; k.anchorMax = mx; k.offsetMin = oMin; k.offsetMax = oMax;
            }

            card.gameObject.SetActive(false);
            victoryCardRect = victoryHolder;   // the bounce-in animation now scales the whole assembled card
            ApplyVictoryGap(false);
            return true;
        }

        /// <summary>Opens (x3 offer) or closes the row between the coin bar and NEXT LEVEL.</summary>
        private void ApplyVictoryGap(bool open)
        {
            if (victoryHolder == null) return;
            float g = open ? VICTORY_GAP : 0f, total = 1f + g;
            if (victoryHolderFitter != null) victoryHolderFitter.aspectRatio = victoryArtAspect / total;
            float s = VICTORY_SPLIT / total, sg = (VICTORY_SPLIT + g) / total;
            SetAnchors(victoryBottomPart, new Vector2(0f, 0f), new Vector2(1f, s));
            SetAnchors(victorySlicePart, new Vector2(0f, s), new Vector2(1f, sg));
            SetAnchors(victoryTopPart, new Vector2(0f, sg), new Vector2(1f, 1f));
            victorySlicePart.gameObject.SetActive(open);
        }

        /// <summary>Offer state: gold "x3 COINS / WATCH AD +200". Claimed state: green "x3 CLAIMED!" (row stays, no jump).</summary>
        private void SetVictoryAdState(bool claimed)
        {
            if (victoryAdMainLabel != null) victoryAdMainLabel.text = claimed ? "x3 CLAIMED!" : $"x{VICTORY_AD_MULTIPLIER} COINS";
            if (victoryAdLabel != null)
                victoryAdLabel.text = claimed ? $"+{lastVictoryCoins * (VICTORY_AD_MULTIPLIER - 1)} BONUS COINS ADDED"
                                              : $"WATCH AD  +{lastVictoryCoins * (VICTORY_AD_MULTIPLIER - 1)}";
            if (victoryAdFace != null)
            {
                var b = victoryAdFace.GetComponent<Button>();
                if (b != null) b.interactable = !claimed;
                victoryAdFace.color = claimed ? new Color(0.55f, 1f, 0.45f, 1f) : Color.white;   // tints the gold art green
            }
            var pulse = victoryAdButton != null ? victoryAdButton.GetComponent<AdPulse>() : null;
            if (pulse != null) { pulse.enabled = !claimed; if (claimed) victoryAdButton.transform.localScale = Vector3.one; }
        }

        private void OnVictoryAdClicked()
        {
            var ads = AdManager.Instance;
            if (ads == null || victoryAdClaimed) return;
            ads.ShowRewardedAd(onRewardEarned: () =>
            {
                if (victoryAdClaimed) return;
                victoryAdClaimed = true;
                int bonus = lastVictoryCoins * (VICTORY_AD_MULTIPLIER - 1);
                AddPlayerCoins(bonus);
                if (victoryRewardText != null) victoryRewardText.text = $"+{lastVictoryCoins * VICTORY_AD_MULTIPLIER} COINS";
                MobControl.Audio.ZombieSoundManager.Instance?.PlayUpgradeSuccess();
                ShowMultiplierPop($"x{VICTORY_AD_MULTIPLIER}!");
                SetVictoryAdState(true);   // button turns green "x3 CLAIMED!" in place: the card doesn't jump
            });
        }

        // ───────────────────────── small UI helpers (code-built, no new art) ─────────────────────────

        private static void SetAnchors(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        private static void AdOutline(TextMeshProUGUI t, float width)
        {
            try
            {
                if (t != null && t.fontSharedMaterial != null)
                {
                    t.outlineWidth = width;
                    t.outlineColor = new Color(0.03f, 0.04f, 0.08f, 1f);
                }
            }
            catch { }
        }

        /// <summary>White rounded rectangle, 9-sliced so the corners stay round at any size (tinted per use).</summary>
        private static Sprite AdRoundSprite()
        {
            if (s_adRoundSprite != null) return s_adRoundSprite;
            const int S = 96, R = 30;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(R - x - 0.5f, x + 0.5f - (S - R)));
                    float dy = Mathf.Max(0f, Mathf.Max(R - y - 0.5f, y + 0.5f - (S - R)));
                    float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_adRoundSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
            return s_adRoundSprite;
        }

        private static RectTransform AdPanel(string name, Transform parent, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            SetAnchors(rt, min, max);
            var img = go.AddComponent<Image>();
            img.sprite = AdRoundSprite();
            img.type = Image.Type.Sliced;
            img.color = c;
            img.raycastTarget = false;
            return rt;
        }

        private RectTransform AdButton(string name, Transform parent, Vector2 min, Vector2 max, Color c,
                                       string label, string sub, System.Action onClick)
            => AdButton(name, parent, min, max, c, label, sub, onClick, out _);

        private RectTransform AdButton(string name, Transform parent, Vector2 min, Vector2 max, Color c,
                                       string label, string sub, System.Action onClick, out TextMeshProUGUI subText)
        {
            // container → dark lip (3D look like the game's art buttons) → coloured face with the Button
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            var holderRt = holder.AddComponent<RectTransform>();
            SetAnchors(holderRt, min, max);

            var lip = AdPanel("Lip", holderRt, Vector2.zero, Vector2.one, new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.55f, 1f));
            lip.offsetMin = new Vector2(0f, -10f);
            lip.offsetMax = new Vector2(0f, -4f);

            var rt = AdPanel("Face", holderRt, Vector2.zero, Vector2.one, c);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.fadeDuration = 0.06f;
            btn.colors = cb;
            btn.onClick.AddListener(() =>
            {
                MobControl.Audio.ZombieSoundManager.Instance?.PlayUIClick();
                onClick?.Invoke();
            });

            var main = CreateText("Label", rt, label, 44, Color.white, TextAlignmentOptions.Center, true);
            SetAnchors(main.rectTransform, new Vector2(0.04f, 0.38f), new Vector2(0.96f, 0.98f));
            main.enableAutoSizing = true; main.fontSizeMin = 20; main.fontSizeMax = 44;
            AdOutline(main, 0.12f);   // thin: a thick (inward) TMP outline turns small white text grey

            // dark small print reads better on the bright orange / green faces than outlined white
            subText = CreateText("Sub", rt, sub, 24, new Color(0.18f, 0.07f, 0.02f, 1f), TextAlignmentOptions.Center, true);
            SetAnchors(subText.rectTransform, new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.42f));
            subText.enableAutoSizing = true; subText.fontSizeMin = 12; subText.fontSizeMax = 24;
            return holderRt;
        }
    }

    /// <summary>Gentle scale pulse so the x3 button reads as tappable.</summary>
    public class AdPulse : MonoBehaviour
    {
        private void Update()
        {
            float s = 1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.035f;
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>
    /// Rewarded "second chance" effects: a blast that never hurts the squad, and the air-support helicopter that
    /// flies in and fires missiles at the boss (or the thickest part of the horde ahead).
    /// </summary>
    public static class AdRescueStrike
    {
        /// <summary>
        /// Clears zombies around <paramref name="at"/>. Bosses take their usual blast share; with
        /// <paramref name="heavyOnBosses"/> the MobUnit giants lose a bigger chunk. Never touches the squad.
        /// </summary>
        public static void Blast(Vector3 at, float radius, bool heavyOnBosses, bool quietFx = false)
        {
            HordeCrowd.Instance?.KillInRadius(at, radius);

            for (int i = MobUnit.Active.Count - 1; i >= 0; i--)
            {
                if (i >= MobUnit.Active.Count) continue;
                var mu = MobUnit.Active[i];
                if (mu == null || mu.IsDead || mu.Team != MobTeam.Enemy) continue;
                Vector3 d = mu.transform.position - at; d.y = 0f;
                if (d.magnitude > radius + 1f) continue;
                bool giant = mu.MaxHealth >= 30;
                int dmg = giant ? Mathf.CeilToInt(mu.MaxHealth * (heavyOnBosses ? 0.12f : 0.05f)) : mu.MaxHealth;
                mu.TakeDamage(Mathf.Max(5, dmg));
            }

            // every level's own enemies and boss (same routing as the drum explosions, minus the squad damage)
            L2ZombieWoman.BlastNear(at, radius);
            L3ZombieBrute.BlastNear(at, radius);
            Level4Graveyard.BlastNear(at, radius);
            Level5Desert.BlastNear(at, radius);
            Level6Frost.BlastNear(at, radius);
            Level7Lake.BlastNear(at, radius);
            Level8Citadel.BlastNear(at, radius);

            L2Explosion.Spawn(at, quietFx ? radius * 0.6f : radius, quietFx);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(quietFx ? 0.2f : 0.4f);
        }

        /// <summary>Helicopter swoops in ahead of the squad, fires a missile salvo, then flies off.</summary>
        public static void CallHelicopter(Transform squad)
        {
            var runner = ZombieRunnerUIManager.Instance;
            if (runner == null || squad == null) return;
            runner.StartCoroutine(HelicopterRoutine(squad));
        }

        private const float HELI_AHEAD = 13f;          // hover station in front of the squad (m)
        private const float HELI_HEIGHT = 6.8f;
        private const float HELI_SAFE_AHEAD = 6f;      // nothing is ever fired closer than this in front of the squad
        private const int HELI_BOSS_SHOTS = 3;         // ≈20-30 % of a boss's HP, as before
        private const int HELI_STRIKES = 4;
        private const float HELI_LOCK_PAUSE = 0.7f;    // arrives, everything freezes, a beat, then the first strike
        private const float HELI_STRIKE_GAP = 0.85f;

        private static Vector3 HeliStation(Vector3 squadPos) =>
            new Vector3(Mathf.Clamp(squadPos.x * 0.5f, -1.5f, 1.5f), HELI_HEIGHT, squadPos.z + HELI_AHEAD);

        /// <summary>
        /// The chopper comes in from behind the camera, flies over the squad and parks IN FRONT of it, nose to the
        /// enemies. The moment it arrives every zombie freezes; after a short beat it hits them four times
        /// (STRIKE 1 … STRIKE 4, a 3-missile volley each), then the zombies wake up and it flies off forward.
        /// Targets are always well in front of the squad, so nothing ever lands on the player's own army.
        /// </summary>
        private static IEnumerator HelicopterRoutine(Transform squad)
        {
            Vector3 sp = squad.position;
            Vector3 hover = HeliStation(sp);
            Vector3 from = new Vector3(sp.x + 4f, 15f, sp.z - 24f);
            var heli = L3Helicopter.Spawn(hover, from);
            if (heli == null) yield break;
            heli.FlyInSeconds = 1.8f;
            heli.HoverFace = Vector3.forward;

            float wait = 0f;
            while (heli != null && !heli.Arrived && wait < 4f) { wait += Time.deltaTime; yield return null; }
            if (heli == null) yield break;

            var ui = ZombieRunnerUIManager.Instance;
            HordeCrowd.FrozenUntil = Time.time + 1f;
            ui?.ShowMultiplierPop("FREEZE!");
            for (float t = 0f; t < HELI_LOCK_PAUSE; t += Time.deltaTime)
            {
                if (heli == null) { HordeCrowd.FrozenUntil = 0f; yield break; }
                HeliKeepStation(heli, squad, sp);
                yield return null;
            }

            int bossShots = 0;
            for (int strike = 0; strike < HELI_STRIKES; strike++)
            {
                if (heli == null) break;
                Vector3 s = squad != null ? squad.position : sp;
                ui?.ShowMultiplierPop("STRIKE " + (strike + 1) + "!");
                MobControl.Audio.ZombieSoundManager.Instance?.PlayUIClick();

                // one volley: left pod, right pod, centre — boss first (once per strike while its share lasts)
                Vector3 prev = Vector3.zero;
                for (int m = 0; m < 3; m++)
                {
                    if (heli == null) break;
                    Vector3 target; bool heavy;
                    if (!TryPickHeliTarget(s, m == 0, ref bossShots, out target, out heavy))
                    {
                        // nothing hostile ahead: still blast the road in front so the strike reads
                        target = new Vector3(Mathf.Clamp(s.x, -2f, 2f) + (m - 1) * 2.2f, 0f, s.z + 11f + strike * 2.5f);
                        heavy = false;
                    }
                    else if (m > 0 && !heavy && (target - prev).sqrMagnitude < 4f)
                    {
                        target += new Vector3(m == 1 ? -2.2f : 2.2f, 0f, 1.5f);   // spread the volley over the front
                    }
                    prev = target;
                    Vector3 muzzle = heli.transform.position + Vector3.down * 0.9f + Vector3.forward * 1.2f
                                   + Vector3.right * (m == 0 ? -0.7f : m == 1 ? 0.7f : 0f);
                    FireMissile(muzzle, target, heavy);
                    for (float t = 0f; t < 0.09f; t += Time.deltaTime) { HeliKeepStation(heli, squad, sp); yield return null; }
                }

                for (float t = 0f; t < HELI_STRIKE_GAP; t += Time.deltaTime)
                {
                    if (heli == null) break;
                    HeliKeepStation(heli, squad, sp);
                    yield return null;
                }
            }

            HordeCrowd.FrozenUntil = 0f;     // zombies wake up
            if (heli != null) heli.Leave();  // climbs away forward, over the enemies
        }

        /// <summary>Follows the squad and keeps the zombies frozen (a short self-expiring hold, renewed every frame).</summary>
        private static void HeliKeepStation(L3Helicopter heli, Transform squad, Vector3 fallback)
        {
            HordeCrowd.FrozenUntil = Time.time + 0.5f;
            if (heli == null) return;
            Vector3 s = squad != null ? squad.position : fallback;
            heli.HoverAt = Vector3.Lerp(heli.HoverAt, HeliStation(s), Mathf.Clamp01(Time.deltaTime * 2f));
        }

        /// <summary>Boss first (a few heavy shots), then the zombie nearest to the front line, then any enemy unit
        /// ahead. Returns false when nothing hostile is in front of the squad.</summary>
        private static bool TryPickHeliTarget(Vector3 squadPos, bool allowBoss, ref int bossShots, out Vector3 target, out bool heavy)
        {
            float minZ = squadPos.z + HELI_SAFE_AHEAD;
            heavy = false;

            Transform boss = FindBoss();
            if (boss != null && !boss.gameObject.activeInHierarchy) boss = null;
            if (allowBoss && bossShots < HELI_BOSS_SHOTS)
            {
                if (boss != null && boss.gameObject.activeInHierarchy && boss.position.z >= minZ)
                {
                    bossShots++;
                    heavy = true;
                    target = boss.position + new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-0.6f, 0.6f));
                    target.y = 0f;
                    return true;
                }
            }

            Vector3 front = new Vector3(squadPos.x, 0f, minZ);
            var crowd = HordeCrowd.Instance;
            if (crowd != null && crowd.TryGetNearestHostileAhead(front, minZ, 45f, out target))
            {
                target.y = 0f;
                target.z += 0.8f;   // the blast is centred just behind the first rank, so it never reaches the squad
                // after its heavy shots the boss is left to the squad: no splash on it from the follow-up salvo
                if (boss != null && (boss.position - target).sqrMagnitude < 36f) return false;
                return true;
            }

            MobUnit nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < MobUnit.Active.Count; i++)
            {
                var mu = MobUnit.Active[i];
                if (mu == null || mu.IsDead || mu.Team != MobTeam.Enemy || mu.MaxHealth >= 30) continue;   // giants are the boss's job
                Vector3 p = mu.transform.position;
                if (p.z < minZ) continue;
                float d = (p - front).sqrMagnitude;
                if (d < best) { best = d; nearest = mu; }
            }
            if (nearest != null)
            {
                target = nearest.transform.position;
                target.y = 0f;
                return true;
            }

            target = default;
            return false;
        }

        private static Transform FindBoss()
        {
            Transform t = L8Overlord.AliveBossTransform ?? L7Behemoth.AliveBossTransform ?? L6Giant.AliveBossTransform
                       ?? L5Titan.AliveBossTransform ?? L4GraveLord.AliveBossTransform;
            if (t != null) return t;

            // Levels 1-3: the giant MobUnit with the most HP
            MobUnit best = null;
            for (int i = 0; i < MobUnit.Active.Count; i++)
            {
                var mu = MobUnit.Active[i];
                if (mu == null || mu.IsDead || mu.Team != MobTeam.Enemy || mu.MaxHealth < 30) continue;
                if (best == null || mu.MaxHealth > best.MaxHealth) best = mu;
            }
            return best != null ? best.transform : null;
        }

        private static void FireMissile(Vector3 from, Vector3 to, bool heavy)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "AdRescueMissile";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(0.22f, 0.45f, 0.22f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Level2Arena.Lit("M_AdMissile", new Color(0.85f, 0.87f, 0.9f), 0.5f, 0.4f);

            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 0.28f;
            trail.endWidth = 0.02f;
            trail.material = Level2Arena.Unlit("M_AdMissileTrail", new Color(1f, 0.62f, 0.2f, 0.9f), true);
            trail.startColor = new Color(1f, 0.8f, 0.3f, 1f);
            trail.endColor = new Color(0.6f, 0.6f, 0.6f, 0f);

            go.AddComponent<AdMissile>().Init(from, to, heavy);
        }
    }

    /// <summary>A missile on a short arc; explodes on arrival.</summary>
    public class AdMissile : MonoBehaviour
    {
        private Vector3 from, to;
        private bool heavy;
        private float t;
        private const float DURATION = 0.55f;

        public void Init(Vector3 a, Vector3 b, bool heavyOnBosses)
        {
            from = a; to = b; heavy = heavyOnBosses;
            transform.position = a;
        }

        private void Update()
        {
            t += Time.deltaTime / DURATION;
            float k = Mathf.Clamp01(t);
            Vector3 p = Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 1.2f;
            Vector3 v = p - transform.position;
            transform.position = p;
            if (v.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(v) * Quaternion.Euler(90f, 0f, 0f);
            if (k >= 1f)
            {
                AdRescueStrike.Blast(to, heavy ? 3.2f : 4.2f, heavy);
                Destroy(gameObject, 0.05f);
                enabled = false;
            }
        }
    }
}
