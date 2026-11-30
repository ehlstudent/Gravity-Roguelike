using GravityRoguelike.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>
    /// Fixed heart bar in the top-left corner. Every heart up to MaxHealth is shown:
    /// filled hearts (current health) in red, missing hearts in black-grey.
    /// Builds its own overlay canvas and adds itself to every loaded scene, so no scene setup is needed.
    /// A HeartHealthBar placed in the scene by hand is used instead (e.g. to tweak colours in the Inspector).
    /// </summary>
    public class HeartHealthBar : MonoBehaviour
    {
        [Tooltip("Optional. Leave empty: the player is found automatically, also after a respawn or class selection.")]
        [SerializeField] private Health target;

        [Header("Look")]
        [Tooltip("Optional white heart sprite (gets tinted). Leave empty to use a generated pixel heart.")]
        [SerializeField] private Sprite heartSprite;
        [SerializeField] private Color fullColor = new Color(0.9f, 0.12f, 0.16f);
        [SerializeField] private Color emptyColor = new Color(0.16f, 0.16f, 0.18f);
        [SerializeField] private Color outlineColor = new Color(0f, 0f, 0f, 0.85f);

        [Header("Layout (reference resolution 1920x1080)")]
        [SerializeField, Min(8f)] private float heartSize = 40f;
        [SerializeField, Min(0f)] private float spacing = 6f;
        [SerializeField] private Vector2 margin = new Vector2(16f, 16f);

        private const float SearchInterval = 0.25f;

        private readonly Image[] hearts = new Image[Health.MaxHealthCap];
        private int shownMax = -1;
        private int shownCurrent = -1;
        private float nextSearch;
        private bool warnedMissing;
        private static Sprite generatedHeart;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene; // Safe when domain reload is off.
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<HeartHealthBar>(FindObjectsInactive.Include) != null) return;
            new GameObject("HUD (Heart Health Bar)").AddComponent<HeartHealthBar>();
        }

        private void Awake()
        {
            BuildCanvas();
            Refresh(0, 0);
            Debug.Log("[HeartHealthBar] Canvas created, waiting for the player.", this);
        }

        private void Update()
        {
            // Unity's null check is also true after Destroy, e.g. when the player is respawned.
            if (target == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + SearchInterval;
                target = FindPlayerHealth();
                if (target != null)
                    Debug.Log($"[HeartHealthBar] Showing {target.CurrentHealth}/{target.MaxHealth} hearts of '{target.name}'.", this);
                else if (!warnedMissing && Time.timeSinceLevelLoad > 5f)
                {
                    warnedMissing = true;
                    Debug.LogWarning("[HeartHealthBar] No active PlayerController2D with a Health component found yet.", this);
                }
            }

            int max = target != null ? Mathf.Min(target.MaxHealth, Health.MaxHealthCap) : 0;
            int current = target != null ? Mathf.Clamp(target.CurrentHealth, 0, max) : 0;
            if (max != shownMax || current != shownCurrent) Refresh(max, current);
        }

        /// <summary>Use this if the player is created in code and you want to bind it directly.</summary>
        public void SetTarget(Health health)
        {
            target = health;
            shownMax = -1; // Force a redraw next frame.
        }

        private void Refresh(int max, int current)
        {
            shownMax = max;
            shownCurrent = current;
            for (int i = 0; i < hearts.Length; i++)
            {
                hearts[i].gameObject.SetActive(i < max);
                hearts[i].color = i < current ? fullColor : emptyColor;
            }
        }

        private static Health FindPlayerHealth()
        {
            var player = FindAnyObjectByType<PlayerController2D>();
            return player != null ? player.GetComponent<Health>() : null;
        }

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("Heart Health Bar Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100; // Above the world, below menus with a higher order.

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            // No GraphicRaycaster: the bar must never block mouse clicks.

            Sprite sprite = heartSprite != null ? heartSprite : GeneratedHeart();
            for (int i = 0; i < hearts.Length; i++)
            {
                var heartObject = new GameObject($"Heart {i + 1}", typeof(RectTransform), typeof(Image), typeof(Outline));
                var rect = (RectTransform)heartObject.transform;
                rect.SetParent(canvasObject.transform, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f); // Top-left.
                rect.sizeDelta = new Vector2(heartSize, heartSize);
                rect.anchoredPosition = new Vector2(margin.x + i * (heartSize + spacing), -margin.y);

                var image = heartObject.GetComponent<Image>();
                image.sprite = sprite;
                image.preserveAspect = true;
                image.raycastTarget = false;

                var outline = heartObject.GetComponent<Outline>();
                outline.effectColor = outlineColor;
                outline.effectDistance = new Vector2(2f, -2f);

                hearts[i] = image;
            }
        }

        /// <summary>White pixel heart, tinted by Image.color. Top row first.</summary>
        private static Sprite GeneratedHeart()
        {
            if (generatedHeart != null) return generatedHeart;
            string[] pattern =
            {
                ".........",
                "..XX.XX..",
                ".XhXXXXX.",
                ".XXXXXXX.",
                ".XXXXXXX.",
                "..XXXXX..",
                "...XXX...",
                "....X....",
                ".........",
            };
            int size = pattern.Length;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Generated Heart"
            };
            var body = new Color(0.82f, 0.82f, 0.82f, 1f); // Slightly below white so the highlight shows.
            for (int row = 0; row < size; row++)
            for (int x = 0; x < size; x++)
            {
                char c = pattern[row][x];
                Color color = c == 'X' ? body : c == 'h' ? Color.white : Color.clear;
                texture.SetPixel(x, size - 1 - row, color); // Texture y=0 is the bottom row.
            }
            texture.Apply();
            generatedHeart = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return generatedHeart;
        }
    }
}