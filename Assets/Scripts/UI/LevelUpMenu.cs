using System.Collections.Generic;
using GravityRoguelike.Progression;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>
    /// Pauses the game on every level-up and lets the player pick one of three upgrades.
    /// Mouse: hover + click. Keyboard: 1/2/3, or A/D / arrows + Enter/Space. Gamepad: D-pad/stick + South.
    /// Adds itself to every scene, like the HUD bars.
    /// </summary>
    public class LevelUpMenu : MonoBehaviour
    {
        [SerializeField] private Color dimColor = new Color(0f, 0f, 0f, 0.65f);
        [SerializeField] private Color cardColor = new Color(0.13f, 0.12f, 0.16f, 0.97f);
        [SerializeField] private Color highlightColor = new Color(1f, 0.78f, 0.22f);
        [SerializeField] private Color outlineColor = new Color(0.35f, 0.33f, 0.4f);
        [SerializeField] private Color textColor = Color.white;
        [SerializeField] private Color disabledTextColor = new Color(1f, 1f, 1f, 0.35f);

        private class Card
        {
            public UpgradeType Type;
            public RectTransform Rect;
            public Image Background;
            public Outline Border;
            public Text Title;
            public Text Description;
            public bool Available;
        }

        private readonly List<Card> cards = new List<Card>();
        private readonly List<InputAction> pausedActions = new List<InputAction>();
        private GameObject root;
        private Text subtitle;
        private Font font;
        private PlayerController2D player;
        private int pendingLevelUps;
        private int highlighted;
        private int openedAtLevel;
        private bool open;
        private bool waitingForRelease; // Choice made; resume once the click/key is let go.
        private Vector2 lastMouse;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene;
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<LevelUpMenu>(FindObjectsInactive.Include) != null) return;
            new GameObject("Level Up Menu").AddComponent<LevelUpMenu>();
        }

        private void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
            root.SetActive(false);
        }

        private void OnEnable() => PlayerExperience.LevelUp += OnLevelUp;

        private void OnDisable()
        {
            PlayerExperience.LevelUp -= OnLevelUp;
            if (open) Close();
        }

        private void OnLevelUp(int level) => pendingLevelUps++;

        private void Update()
        {
            if (!open)
            {
                if (FrontEndMenu.BlocksGameplay) return;
                if (pendingLevelUps > 0) TryOpen();
                return;
            }

            // A new run (R) or a removed player cancels the choice instead of freezing the game.
            if (player == null || PlayerExperience.Level < openedAtLevel)
            {
                pendingLevelUps = 0;
                Close();
                return;
            }

            if (waitingForRelease)
            {
                if (!AnyConfirmHeld()) FinishChoice();
                return;
            }

            HandleInput();
        }

        // Runs after coroutines: the hit-stop of the killing blow restores timeScale, so pause again here.
        private void LateUpdate()
        {
            if (open) Time.timeScale = 0f;
        }

        private void TryOpen()
        {
            player = FindAnyObjectByType<PlayerController2D>();
            if (player == null) return; // Try again next frame.

            pendingLevelUps--;
            open = true;
            waitingForRelease = false;
            openedAtLevel = PlayerExperience.Level;
            subtitle.text = $"Level {PlayerExperience.Level} - choose an upgrade";

            highlighted = -1;
            foreach (Card card in cards)
            {
                card.Available = PlayerUpgrades.CanApply(card.Type, player);
                card.Title.color = card.Description.color = card.Available ? textColor : disabledTextColor;
                card.Description.text = card.Available ? PlayerUpgrades.Description(card.Type) : "Maxed out";
                if (highlighted < 0 && card.Available) highlighted = cards.IndexOf(card);
            }
            if (highlighted < 0) highlighted = 0; // Everything maxed: any pick just continues.
            Highlight(highlighted);

            // Freeze the game and mute gameplay input (move, jump, attack, gravity) while the menu is up.
            Time.timeScale = 0f;
            pausedActions.Clear();
            foreach (var action in InputSystem.ListEnabledActions())
            {
                pausedActions.Add(action);
                action.Disable();
            }
            if (Mouse.current != null) lastMouse = Mouse.current.position.ReadValue();
            root.SetActive(true);
        }

        private void HandleInput()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var gamepad = Gamepad.current;

            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) { Choose(0); return; }
                if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) { Choose(1); return; }
                if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) { Choose(2); return; }
                if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) Step(-1);
                if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) Step(1);
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                    keyboard.spaceKey.wasPressedThisFrame) { Choose(highlighted); return; }
            }

            if (gamepad != null)
            {
                if (gamepad.dpad.left.wasPressedThisFrame || gamepad.leftStick.left.wasPressedThisFrame) Step(-1);
                if (gamepad.dpad.right.wasPressedThisFrame || gamepad.leftStick.right.wasPressedThisFrame) Step(1);
                if (gamepad.buttonSouth.wasPressedThisFrame) { Choose(highlighted); return; }
            }

            if (mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();
                int hovered = CardAt(position);
                if (position != lastMouse && hovered >= 0) Highlight(hovered); // Only when the mouse moves.
                lastMouse = position;
                if (mouse.leftButton.wasPressedThisFrame && hovered >= 0) Choose(hovered);
            }
        }

        private void Step(int direction)
        {
            for (int i = 1; i <= cards.Count; i++)
            {
                int next = (highlighted + direction * i + cards.Count * cards.Count) % cards.Count;
                if (cards[next].Available) { Highlight(next); return; }
            }
        }

        private void Choose(int index)
        {
            if (index < 0 || index >= cards.Count) return;
            bool anyAvailable = cards.Exists(c => c.Available);
            if (anyAvailable && !cards[index].Available) return; // Maxed card: pick another.
            Highlight(index);
            if (cards[index].Available)
            {
                PlayerUpgrades.Apply(cards[index].Type, player);
                Debug.Log($"[LevelUpMenu] Picked {PlayerUpgrades.Title(cards[index].Type)}.", this);
            }
            waitingForRelease = true;
        }

        private void FinishChoice()
        {
            Close();
            // Several level-ups in a row (not possible with 1 XP per kill, but cheap to support).
            if (pendingLevelUps > 0) TryOpen();
        }

        private void Close()
        {
            open = false;
            waitingForRelease = false;
            root.SetActive(false);
            foreach (var action in pausedActions)
            {
                // An action can be disposed meanwhile (e.g. MageSpellController.OnDisable); skip it then.
                try { if (action != null && !action.enabled) action.Enable(); }
                catch (System.Exception) { }
            }
            pausedActions.Clear();
            Time.timeScale = 1f;
        }

        private void Highlight(int index)
        {
            highlighted = index;
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i == index;
                cards[i].Border.effectColor = on ? highlightColor : outlineColor;
                cards[i].Border.effectDistance = on ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
                cards[i].Rect.localScale = on ? Vector3.one * 1.05f : Vector3.one;
            }
        }

        private int CardAt(Vector2 screenPosition)
        {
            for (int i = 0; i < cards.Count; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(cards[i].Rect, screenPosition, null)) return i;
            return -1;
        }

        private static bool AnyConfirmHeld()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var gamepad = Gamepad.current;
            return (mouse != null && mouse.leftButton.isPressed) ||
                   (keyboard != null && (keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed ||
                                         keyboard.spaceKey.isPressed || keyboard.digit1Key.isPressed ||
                                         keyboard.digit2Key.isPressed || keyboard.digit3Key.isPressed ||
                                         keyboard.numpad1Key.isPressed || keyboard.numpad2Key.isPressed ||
                                         keyboard.numpad3Key.isPressed)) ||
                   (gamepad != null && gamepad.buttonSouth.isPressed);
        }

        private void BuildCanvas()
        {
            root = new GameObject("Level Up Canvas", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500; // Above the HUD.
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform dim = CreateRect("Dim", root.transform);
            dim.anchorMin = Vector2.zero;
            dim.anchorMax = Vector2.one;
            dim.offsetMin = dim.offsetMax = Vector2.zero;
            AddImage(dim, dimColor);

            CreateText("Title", root.transform, "LEVEL UP!", 64, new Vector2(0f, 250f), new Vector2(900f, 90f), highlightColor);
            subtitle = CreateText("Subtitle", root.transform, "", 30, new Vector2(0f, 180f), new Vector2(900f, 50f), textColor);

            const float cardWidth = 320f, cardHeight = 230f, gap = 40f;
            for (int i = 0; i < PlayerUpgrades.Offered.Length; i++)
            {
                UpgradeType type = PlayerUpgrades.Offered[i];
                float x = (i - (PlayerUpgrades.Offered.Length - 1) * 0.5f) * (cardWidth + gap);

                RectTransform rect = CreateRect($"Card {i + 1}", root.transform);
                rect.sizeDelta = new Vector2(cardWidth, cardHeight);
                rect.anchoredPosition = new Vector2(x, -20f);
                Image background = AddImage(rect, cardColor);
                var border = rect.gameObject.AddComponent<Outline>();

                CreateText("Key", rect, $"[{i + 1}]", 22, new Vector2(0f, 85f), new Vector2(cardWidth, 30f), highlightColor);
                Text title = CreateText("Name", rect, PlayerUpgrades.Title(type), 34, new Vector2(0f, 35f), new Vector2(cardWidth - 20f, 50f), textColor);
                Text description = CreateText("Description", rect, PlayerUpgrades.Description(type), 22, new Vector2(0f, -45f), new Vector2(cardWidth - 30f, 90f), textColor);

                cards.Add(new Card { Type = type, Rect = rect, Background = background, Border = border,
                    Title = title, Description = description, Available = true });
            }

            CreateText("Hint", root.transform, "Click a card, press 1-3, or use arrows + Enter",
                22, new Vector2(0f, -200f), new Vector2(900f, 40f), disabledTextColor);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static Image AddImage(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateText(string name, Transform parent, string content, int size, Vector2 position, Vector2 box, Color color)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.sizeDelta = box;
            rect.anchoredPosition = position;
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.text = content;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }
    }
}
