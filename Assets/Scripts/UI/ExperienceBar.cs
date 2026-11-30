using GravityRoguelike.Progression;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>
    /// XP bar below the hearts. Fills with kills; shows "Lv X  kills/needed" next to it.
    /// Like HeartHealthBar it adds itself to every scene; place one by hand to tweak it in the Inspector.
    /// </summary>
    public class ExperienceBar : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Color backgroundColor = new Color(0.12f, 0.12f, 0.14f, 0.9f);
        [SerializeField] private Color fillColor = new Color(1f, 0.78f, 0.22f);
        [SerializeField] private Color outlineColor = new Color(0f, 0f, 0f, 0.85f);
        [SerializeField] private Color textColor = Color.white;

        [Header("Layout (reference resolution 1920x1080)")]
        [Tooltip("Top-left corner. Default sits below the hearts: 16 margin + 40 heart + 10 gap.")]
        [SerializeField] private Vector2 position = new Vector2(16f, 66f);
        [Tooltip("Default matches 10 hearts: 10 x 40 + 9 x 6.")]
        [SerializeField, Min(10f)] private float width = 454f;
        [SerializeField, Min(2f)] private float height = 14f;
        [SerializeField, Min(8)] private int fontSize = 20;
        [Tooltip("How fast the fill moves, in full bars per second.")]
        [SerializeField, Min(0.1f)] private float fillSpeed = 2.5f;

        private const float SearchInterval = 0.25f;

        private GameObject root;
        private RectTransform fill;
        private Text label;
        private PlayerController2D player;
        private float nextSearch;
        private float shownFill;
        private bool levelUpPending;
        private int shownLevel = -1;
        private int shownKills = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene;
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<ExperienceBar>(FindObjectsInactive.Include) != null) return;
            new GameObject("HUD (Experience Bar)").AddComponent<ExperienceBar>();
        }

        private void Awake()
        {
            BuildCanvas();
            shownFill = PlayerExperience.Progress;
        }

        private void OnEnable() => PlayerExperience.LevelUp += OnLevelUp;
        private void OnDisable() => PlayerExperience.LevelUp -= OnLevelUp;
        private void OnLevelUp(int level) => levelUpPending = true;

        private void Update()
        {
            // Hidden while there is no player, e.g. on the character selection screen.
            if (player == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + SearchInterval;
                player = FindAnyObjectByType<PlayerController2D>();
            }
            root.SetActive(player != null);

            int level = PlayerExperience.Level;
            if (level < shownLevel) // Reset to level 1: jump instead of animating backwards.
            {
                levelUpPending = false;
                shownFill = PlayerExperience.Progress;
            }

            if (levelUpPending)
            {
                // Fill up completely first, then start the new level from empty.
                shownFill = Mathf.MoveTowards(shownFill, 1f, fillSpeed * Time.unscaledDeltaTime);
                if (shownFill >= 1f)
                {
                    shownFill = 0f;
                    levelUpPending = false;
                }
            }
            else
            {
                shownFill = Mathf.MoveTowards(shownFill, PlayerExperience.Progress, fillSpeed * Time.unscaledDeltaTime);
            }
            fill.anchorMax = new Vector2(shownFill, 1f);

            if (level != shownLevel || PlayerExperience.Kills != shownKills)
            {
                shownLevel = level;
                shownKills = PlayerExperience.Kills;
                label.text = $"Lv {level}   {shownKills}/{PlayerExperience.KillsForNextLevel}";
            }
        }

        private void BuildCanvas()
        {
            root = new GameObject("Experience Bar Canvas", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Background (the empty part of the bar).
            RectTransform background = CreateRect("XP Background", root.transform);
            background.anchorMin = background.anchorMax = background.pivot = new Vector2(0f, 1f);
            background.sizeDelta = new Vector2(width, height);
            background.anchoredPosition = new Vector2(position.x, -position.y);
            var backgroundImage = background.gameObject.AddComponent<Image>();
            backgroundImage.color = backgroundColor;
            backgroundImage.raycastTarget = false;
            var outline = background.gameObject.AddComponent<Outline>();
            outline.effectColor = outlineColor;
            outline.effectDistance = new Vector2(2f, -2f);

            // Fill: stretches from the left edge; anchorMax.x is the progress.
            fill = CreateRect("XP Fill", background);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = fillColor;
            fillImage.raycastTarget = false;

            // "Lv 1   0/3" to the right of the bar.
            RectTransform labelRect = CreateRect("XP Label", root.transform);
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(0f, 1f);
            labelRect.pivot = new Vector2(0f, 0.5f);
            labelRect.sizeDelta = new Vector2(240f, fontSize + 8f);
            labelRect.anchoredPosition = new Vector2(position.x + width + 12f, -position.y - height * 0.5f);
            label = labelRect.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Bold;
            label.color = textColor;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
            var labelOutline = labelRect.gameObject.AddComponent<Outline>();
            labelOutline.effectColor = outlineColor;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
