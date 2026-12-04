using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using UnityEngine;

namespace MobControl.Ads
{
    /// <summary>
    /// Google AdMob wrapper. Creates itself on startup (no scene object needed), initializes the
    /// Mobile Ads SDK, keeps one interstitial and one rewarded ad preloaded (reloaded after each show),
    /// and owns the home-screen banner.
    /// Callers: AdManager.Instance.ShowInterstitialAd(...) / ShowRewardedAd(...) / ShowBanner() / HideBanner().
    /// Every SDK callback is moved onto Unity's main thread before it touches the game.
    /// </summary>
    public class AdManager : MonoBehaviour
    {
        public static AdManager Instance { get; private set; }

        [Header("Ad Settings")]
        [Tooltip("ON = Google's sample ad units (safe to tap). Turn OFF only for the Play Store release build.")]
        [SerializeField] private bool testMode = false;   // PRODUCTION (4 Dec 2026 Play release). Set back to true for phone testing builds.
        public bool TestMode => testMode;

        // AdMob app "Zombie Rage" (Android). App IDs and ad unit IDs are public identifiers, not secrets.
        // The App ID itself is read by the plugin from Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset.
        public const string AdMobAppId = "ca-app-pub-9747862202619859~5254668316";
        private const string InterstitialUnitId = "ca-app-pub-9747862202619859/4871524932"; // Interstitial - Level End
        private const string RewardedUnitId = "ca-app-pub-9747862202619859/2053789905";     // Rewarded - 3x Coins
        private const string BannerUnitId = "ca-app-pub-9747862202619859/9664239505";       // Banner - Home Top

        // Google's official sample units. Use these while testing so real ads are never clicked during development.
        private const string TestInterstitialUnitId = "ca-app-pub-3940256099942544/1033173712";
        private const string TestRewardedUnitId = "ca-app-pub-3940256099942544/5224354917";
        private const string TestBannerUnitId = "ca-app-pub-3940256099942544/6300978111";

        public string InterstitialAdUnitId => testMode ? TestInterstitialUnitId : InterstitialUnitId;
        public string RewardedAdUnitId => testMode ? TestRewardedUnitId : RewardedUnitId;
        public string BannerAdUnitId => testMode ? TestBannerUnitId : BannerUnitId;

        [Tooltip("Minimum seconds between full-screen ads (an interstitial never follows another ad within this window).")]
        [SerializeField] private float interstitialCooldown = 45f;
        private float lastFullScreenAdTime = -999f;

        /// <summary>True while a full-screen ad is on screen.</summary>
        public bool IsShowingFullScreenAd { get; private set; }

        public bool IsInitialized { get; private set; }
        public bool IsInterstitialReady => interstitial != null && interstitial.CanShowAd();
        public bool IsRewardedReady => rewarded != null && rewarded.CanShowAd();

        private InterstitialAd interstitial;
        private RewardedAd rewarded;
        private BannerView banner;
        private bool loadingInterstitial;
        private bool loadingRewarded;
        private bool bannerWanted;
        private bool bannerLoaded;

        // Retry a failed load after a short backoff (no fill / no network).
        private const float RetryDelaySeconds = 30f;

        // before the first scene: the home screen's SwitchToPanel can already ask for the banner
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            new GameObject("[AdManager]").AddComponent<AdManager>();
        }

        /// <summary>SDK callbacks can arrive on a background (Android) thread: run them in Unity's Update instead.</summary>
        private static void OnMain(Action a)
        {
            if (a != null) MobileAdsEventExecutor.ExecuteInUpdate(a);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            s_quitting = false;   // statics survive Play-mode restarts when domain reload is off
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            // Play target audience is 13+ only (not a Families app) → normal ads. If children are ever added
            // to the target audience, set TagForChildDirectedTreatment.True + MaxAdContentRating.G here first.
            MobileAds.Initialize(_ => OnMain(() =>
            {
                IsInitialized = true;
                LoadInterstitial();
                LoadRewarded();
                if (bannerWanted) ShowBanner();
            }));
        }

        // ---------- Banner (home screen, top) ----------

        /// <summary>Shows the small banner at the top of the screen (creates and loads it the first time).</summary>
        public void ShowBanner()
        {
            bannerWanted = true;
            if (!IsInitialized) return;   // shown once the SDK is ready
            if (banner == null)
            {
                banner = new BannerView(BannerAdUnitId, AdSize.Banner, AdPosition.Top);
                banner.OnBannerAdLoaded += () => OnMain(() =>
                {
                    bannerLoaded = true;
                    if (!bannerWanted) banner?.Hide();
                });
                banner.OnBannerAdLoadFailed += err => OnMain(() =>
                {
                    Debug.LogWarning("[AdManager] Banner failed to load: " + err);
                    bannerLoaded = false;
                    Invoke(nameof(RetryBanner), RetryDelaySeconds);
                });
                banner.LoadAd(new AdRequest());
            }
            else
            {
                banner.Show();
            }
        }

        public void HideBanner()
        {
            bannerWanted = false;
            banner?.Hide();
        }

        private void RetryBanner()
        {
            if (banner == null || bannerLoaded) return;
            banner.LoadAd(new AdRequest());
        }

        private bool InCooldown => Time.realtimeSinceStartup - lastFullScreenAdTime < interstitialCooldown;

        private void MarkFullScreenStart()
        {
            IsShowingFullScreenAd = true;
            lastFullScreenAdTime = Time.realtimeSinceStartup;
        }

        private void MarkFullScreenEnd()
        {
            IsShowingFullScreenAd = false;
            lastFullScreenAdTime = Time.realtimeSinceStartup;
        }

        // ---------- Interstitial ----------

        /// <summary>Starts loading an interstitial now if none is ready (skips the failed-load backoff).</summary>
        public void PreloadInterstitial() => LoadInterstitial();

        private void LoadInterstitial()
        {
            if (!IsInitialized || loadingInterstitial || IsInterstitialReady) return;
            loadingInterstitial = true;

            InterstitialAd.Load(InterstitialAdUnitId, new AdRequest(), (ad, error) => OnMain(() =>
            {
                loadingInterstitial = false;
                if (error != null || ad == null)
                {
                    Debug.LogWarning("[AdManager] Interstitial failed to load: " + error);
                    Invoke(nameof(LoadInterstitial), RetryDelaySeconds);
                    return;
                }
                interstitial?.Destroy();
                interstitial = ad;
            }));
        }

        /// <summary>
        /// Shows an interstitial if one is ready and no full-screen ad ran in the last <see cref="interstitialCooldown"/> s.
        /// onCompleted always runs (after close, or right away if no ad is shown).
        /// </summary>
        /// <param name="ignoreCooldown">true for placements that must always show an ad when one is loaded (Next Level).</param>
        public void ShowInterstitialAd(Action onCompleted = null, bool ignoreCooldown = false)
        {
            if (!IsInterstitialReady || (InCooldown && !ignoreCooldown) || IsShowingFullScreenAd)
            {
                LoadInterstitial();
                onCompleted?.Invoke();
                return;
            }

            InterstitialAd ad = interstitial;
            interstitial = null;
            bool done = false;
            void Finish()
            {
                if (done) return;
                done = true;
                MarkFullScreenEnd();
                ad.Destroy();
                LoadInterstitial();
                onCompleted?.Invoke();
            }
            ad.OnAdFullScreenContentClosed += () => OnMain(Finish);
            ad.OnAdFullScreenContentFailed += err => OnMain(() =>
            {
                Debug.LogWarning("[AdManager] Interstitial failed to show: " + err);
                Finish();
            });
            MarkFullScreenStart();
            ad.Show();
        }

        // ---------- Rewarded ----------

        private void LoadRewarded()
        {
            if (!IsInitialized || loadingRewarded || IsRewardedReady) return;
            loadingRewarded = true;

            RewardedAd.Load(RewardedAdUnitId, new AdRequest(), (ad, error) => OnMain(() =>
            {
                loadingRewarded = false;
                if (error != null || ad == null)
                {
                    Debug.LogWarning("[AdManager] Rewarded failed to load: " + error);
                    Invoke(nameof(LoadRewarded), RetryDelaySeconds);
                    return;
                }
                rewarded?.Destroy();
                rewarded = ad;
            }));
        }

        /// <summary>
        /// Shows a rewarded ad. onRewardEarned runs only if the player watched long enough to earn it (after the ad
        /// closes). onAdClosed always runs (after close, or right away if no ad is ready).
        /// </summary>
        public void ShowRewardedAd(Action onRewardEarned, Action onAdClosed = null)
        {
            if (!IsRewardedReady)
            {
                Debug.Log("[AdManager] Rewarded ad not ready yet.");
                LoadRewarded();
                onAdClosed?.Invoke();
                return;
            }

            RewardedAd ad = rewarded;
            rewarded = null;
            bool earned = false;
            bool done = false;
            void Finish()
            {
                if (done) return;
                done = true;
                MarkFullScreenEnd();
                ad.Destroy();
                LoadRewarded();
                if (earned) onRewardEarned?.Invoke();
                onAdClosed?.Invoke();
            }

            ad.OnAdFullScreenContentClosed += () => OnMain(Finish);
            ad.OnAdFullScreenContentFailed += err => OnMain(() =>
            {
                Debug.LogWarning("[AdManager] Rewarded failed to show: " + err);
                Finish();
            });
            MarkFullScreenStart();
            ad.Show(_ => OnMain(() => earned = true));
        }

        private static bool s_quitting;
        private void OnApplicationQuit() => s_quitting = true;

        private void OnDestroy()
        {
            if (Instance != this) return;
            // Quitting (or leaving Play mode in the editor): the app frees the ads itself. Calling Destroy() here made
            // the editor's placeholder ads spawn an "AdBehaviour" object during scene close ("Some objects were not
            // cleaned up when closing the scene").
            if (s_quitting) return;
            interstitial?.Destroy();
            rewarded?.Destroy();
            banner?.Destroy();
        }
    }
}
