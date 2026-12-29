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
        private Text iceLabel, poisonLabel;
        private int iceTenths, poisonTenths;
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
            iceLabel = CreateEffect(panel, "Eis", new Color(.4f, .9f, 1f));
            poisonLabel = CreateEffect(panel, "Gift", new Color(.63f, 1f, .36f));
            root.SetActive(false);
        }

        private Text CreateEffect(RectTransform panel, string title, Color tint)
        {
            var row = Rect(title, panel);
            row.anchorMin = row.anchorMax = row.pivot = Vector2.up;
            row.sizeDelta = new Vector2(panel.sizeDelta.x, 42);
            row.gameObject.AddComponent<Image>().color = new Color(.06f, .025f, .09f, .95f);
            var stripe = Rect("Accent", row);
            stripe.anchorMin = Vector2.zero;
            stripe.anchorMax = Vector2.up;
            stripe.offsetMin = Vector2.zero;
            stripe.offsetMax = new Vector2(5, 0);
            stripe.gameObject.AddComponent<Image>().color = tint;
            var text = Rect("Countdown", row).gameObject.AddComponent<Text>();
            text.rectTransform.sizeDelta = row.sizeDelta;
            text.font = label.font;
            text.fontSize = 21;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = tint;
            row.gameObject.SetActive(false);
            return text;
        }

        private static void ShowEffect(Text text, string title, float seconds, float height, ref int previous)
        {
            int tenths = Mathf.CeilToInt(seconds * 10f);
            var row = (RectTransform)text.transform.parent;
            if (tenths > 0) row.anchoredPosition = new Vector2(0, height);
            if (tenths == previous) return;
            previous = tenths;
            row.gameObject.SetActive(tenths > 0);
            if (tenths > 0) text.text = $"{title}   |   {tenths / 10f:0.0} s";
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
            bool ready = remaining <= 0f && !player.IsDashing && !player.IsSlowed;
            label.text = player.IsSlowed ? "DASH  |  Gesperrt (Eis)"
                : player.IsDashing ? "DASH  |  Aktiv" : ready ? "DASH  |  Bereit  [Shift]"
                : $"DASH  |  {Mathf.Ceil(remaining * 10f) / 10f:0.0} s";
            ShowEffect(iceLabel, "EIS  -50% Tempo", player.IceRemaining, 50, ref iceTenths);
            ShowEffect(poisonLabel, "VERGIFTET", player.PoisonRemaining, iceTenths > 0 ? 100 : 50, ref poisonTenths);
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
