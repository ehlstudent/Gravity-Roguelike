using GravityRoguelike.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>Reads the player's real cooldown; never runs a separate UI timer.</summary>
    public class DashCooldownHUD : MonoBehaviour
    {
        private GameObject root;
        private RectTransform fill;
        private Image fillImage;
        private Text label;
        private PlayerController2D player;
        private Health health;
        private float nextSearch;
        private static readonly Color ReadyColor = new Color(.78f, .52f, 1f);
        private static readonly Color ChargingColor = new Color(.38f, .22f, .55f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene;
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive || FindAnyObjectByType<DashCooldownHUD>(FindObjectsInactive.Include) != null) return;
            new GameObject("HUD (Dash Cooldown)").AddComponent<DashCooldownHUD>();
        }

        private void Awake()
        {
            root = new GameObject("Dash Canvas", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            // No raycaster: the HUD cannot swallow gameplay or menu clicks.
            var panel = Rect("Dash", root.transform);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
            panel.anchoredPosition = new Vector2(20, 20);
            panel.sizeDelta = new Vector2(270, 70);
            var backing = panel.gameObject.AddComponent<Image>();
            backing.color = new Color(.06f, .025f, .09f, .9f);
            backing.raycastTarget = false;

            var textRect = Rect("Status", panel);
            textRect.anchorMin = new Vector2(0, .35f);
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12, 0);
            textRect.offsetMax = new Vector2(-12, 0);
            label = textRect.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 22;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = 22;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Color.white;
            label.raycastTarget = false;

            var track = Rect("Track", panel);
            track.anchorMin = Vector2.zero;
            track.anchorMax = new Vector2(1, 0);
            track.offsetMin = new Vector2(12, 12);
            track.offsetMax = new Vector2(-12, 22);
            var trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = new Color(.18f, .12f, .23f);
            trackImage.raycastTarget = false;
            fill = Rect("Charge", track);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.raycastTarget = false;
            root.SetActive(false);
        }

        private void Update()
        {
            if ((player == null || !player.isActiveAndEnabled) && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + .25f;
                player = FindAnyObjectByType<PlayerController2D>();
                health = player != null ? player.GetComponent<Health>() : null;
            }
            bool visible = player != null && player.isActiveAndEnabled && health != null && !health.IsDead && !FrontEndMenu.BlocksGameplay;
            root.SetActive(visible);
            if (!visible) return;
            float remaining = player.DashCooldownRemaining;
            bool ready = remaining <= 0f && !player.IsDashing;
            label.text = player.IsDashing ? "DASH  |  Aktiv" : ready ? "DASH  |  Bereit  [Shift]"
                : $"DASH  |  {Mathf.Ceil(remaining * 10f) / 10f:0.0} s";
            fill.anchorMax = new Vector2(player.DashRechargeProgress, 1f);
            fillImage.color = ready ? ReadyColor : ChargingColor;
            label.color = ready ? ReadyColor : Color.white;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
