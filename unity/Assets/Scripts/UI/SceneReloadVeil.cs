using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MobControl.UI
{
    /// <summary>
    /// Restart / Replay / Next reload the scene, and the level is only set up a frame later
    /// (see ZombieRunnerUIManager.FinishSceneLoadNextFrame). In between, the scene's default state
    /// (plain road, old HUD) would flash on screen. This freezes the last frame (victory / defeat page)
    /// on a persistent overlay through the reload, then fades it out once the level is ready.
    /// No splash picture: the player only sees the page they tapped on, then the new level.
    /// </summary>
    public class SceneReloadVeil : MonoBehaviour
    {
        private static SceneReloadVeil s_instance;
        private Canvas canvas;
        private RawImage image;
        private Texture2D frozen;
        private Coroutine hideRoutine;

        public static bool IsShown => s_instance != null && s_instance.canvas != null && s_instance.canvas.enabled;

        private static SceneReloadVeil Ensure()
        {
            if (s_instance != null) return s_instance;
            var go = new GameObject("[SceneReloadVeil]");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<SceneReloadVeil>();
            s_instance.Build();
            return s_instance;
        }

        private void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;
            canvas.enabled = false;
            var imgGo = new GameObject("Frame", typeof(RectTransform));
            imgGo.transform.SetParent(transform, false);
            var rt = (RectTransform)imgGo.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            image = imgGo.AddComponent<RawImage>();
            image.raycastTarget = true;   // swallow taps while the level loads
            image.color = Color.black;
        }

        /// <summary>Freeze the current frame on screen, then run <paramref name="load"/> (the scene load).</summary>
        public static void CoverThen(MonoBehaviour host, Action load)
        {
            var v = Ensure();
            if (v.hideRoutine != null) { v.StopCoroutine(v.hideRoutine); v.hideRoutine = null; }
            host.StartCoroutine(v.CaptureThen(load));
        }

        private IEnumerator CaptureThen(Action load)
        {
            yield return new WaitForEndOfFrame();
            if (frozen != null) Destroy(frozen);
            frozen = null;
            try
            {
                // ReadPixels (core) instead of ScreenCapture: the Screen Capture module is disabled in this project
                frozen = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                frozen.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
                frozen.Apply(false, false);
            }
            catch
            {
                if (frozen != null) Destroy(frozen);
                frozen = null;
            }
            image.texture = frozen;
            image.color = frozen != null ? Color.white : Color.black;
            canvas.enabled = true;
            hideRoutine = StartCoroutine(Watchdog());   // never stay stuck if the level setup fails
            load?.Invoke();
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(4f);
            hideRoutine = StartCoroutine(FadeOut());
        }

        /// <summary>Fade the frozen frame away once the new level is built (safe to call when not shown).</summary>
        public static void Reveal()
        {
            if (s_instance == null || !s_instance.canvas.enabled) return;
            if (s_instance.hideRoutine != null) s_instance.StopCoroutine(s_instance.hideRoutine);
            s_instance.hideRoutine = s_instance.StartCoroutine(s_instance.FadeOut());
        }

        private IEnumerator FadeOut()
        {
            // let the level's first frames render (course prebuilt, HUD swapped) underneath
            yield return null;
            yield return null;
            const float dur = 0.18f;
            Color c0 = image.color;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                image.color = new Color(c0.r, c0.g, c0.b, 1f - t / dur);
                yield return null;
            }
            canvas.enabled = false;
            image.texture = null;
            if (frozen != null) { Destroy(frozen); frozen = null; }
            hideRoutine = null;
        }
    }
}
