using System.Collections.Generic;
using GravityRoguelike.Run;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>Front end for MainMenuDemo. Returning to the tavern preserves the current run.</summary>
    public class FrontEndMenu : MonoBehaviour
    {
        public enum Screen { Hidden, Start, Main, Shop, Pause, Death }
        [SerializeField, Min(0.1f)] private float deathFadeDuration = 2f;
        private float deathElapsed;
        private bool deathButtonsShown;
        public Screen CurrentScreen { get; private set; }
        public bool IsOpen => CurrentScreen != Screen.Hidden;
        private static FrontEndMenu active;
        public static bool BlocksGameplay => active != null && active.IsOpen;
        private RunFlowController flow;
        private GameObject root;
        private RectTransform page;
        private RawImage background;
        private Image shade;
        private Font font;
        private InputSystemUIInputModule menuInput;
        private readonly List<InputAction> suspended = new List<InputAction>();
        private bool holdsPause;
        private float previousScale;
        private bool resumePending;

        public void Initialize(RunFlowController controller)
        {
            active = this;
            flow = controller;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Front End", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null)
            {
                var events = new GameObject("Menu EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                menuInput = events.GetComponent<InputSystemUIInputModule>();
                menuInput.AssignDefaultActions();
            }
            else
            {
                // CharacterSelectUI creates its EventSystem as a child, then hides itself
                // after confirmation. Keep that shared input system alive for the pause menu.
                EventSystem.current.transform.SetParent(transform, false);
                menuInput = EventSystem.current.GetComponent<InputSystemUIInputModule>();
            }
            // Fit artwork and content together inside a 16:9 panel; do not stretch the parchment.
            var black = Rect("Letterbox", root.transform);
            Stretch(black);
            black.gameObject.AddComponent<Image>().color = Color.black;
            page = Rect("Menu Page", black);
            var fit = page.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = 16f / 9f;
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            background = Rect("Background", page).gameObject.AddComponent<RawImage>();
            Stretch(background.rectTransform);
            background.raycastTarget = false;
            shade = Rect("Shade", root.transform).gameObject.AddComponent<Image>();
            Stretch(shade.rectTransform);
            Show(Screen.Start);
        }

        public void Show(Screen screen)
        {
            if (resumePending) return;
            CurrentScreen = screen;
            root.SetActive(true);
            // Remove only the previous page controls; the artwork objects remain cached.
            for (int i = page.childCount - 1; i >= 0; i--)
            {
                var child = page.GetChild(i);
                if (child != background.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            }
            bool pause = screen == Screen.Pause || screen == Screen.Death;
            page.parent.GetComponent<Image>().enabled = !pause;
            background.gameObject.SetActive(!pause);
            shade.color = new Color(0, 0, 0, pause ? 0.72f : 0);
            shade.raycastTarget = false;
            shade.transform.SetAsFirstSibling();
            string image = screen == Screen.Start ? "Start" : screen == Screen.Shop ? "Shop" : "Main";
            if (!pause) background.texture = Resources.Load<Texture2D>("MenuBackgrounds/" + image);
            if (screen == Screen.Start)
            {
                Label("FRACTURED GRAVITY", .5f, .65f, 64, Color.white);
                Button("Weiter", .5f, .43f, () => Show(Screen.Main));
                Button("Beenden", .5f, .32f, () => Application.Quit());
            }
            else if (screen == Screen.Main)
            {
                Panel(.26f, .54f, .40f, .54f);
                Label("FRACTURED GRAVITY", .26f, .73f, 36, Color.white);
                Button(flow.Player != null ? "Weiterspielen" : "Spielen", .26f, .60f, Play);
                Button("Shop", .26f, .48f, () => Show(Screen.Shop));
                Button("Zum Startbildschirm", .26f, .36f, () => Show(Screen.Start));
            }
            else if (screen == Screen.Shop)
            {
                Color ink = new Color(.20f, .09f, .13f);
                Label("SHOP", .5f, .81f, 50, ink);
                Button("Zurück", .5f, .20f, () => Show(Screen.Main));
            }
            else if (screen == Screen.Death)
            {
                Label("YOU DIED", .5f, .66f, 80, new Color(.8f, .12f, .16f));
                shade.color = new Color(0, 0, 0, .35f);
            }
            else if (pause)
            {
                Label("PAUSE", .5f, .67f, 56, Color.white);
                Button("Weiterspielen", .5f, .51f, Play);
                Button("Zum Hauptmenü", .5f, .39f, () => Show(Screen.Main));
                var gravity = GravityRotator.Instance;
                if (gravity != null)
                    Button("Reduce Motion: " + (gravity.ReduceMotion ? "An" : "Aus"), .5f, .27f, () =>
                    {
                        gravity.ReduceMotion = !gravity.ReduceMotion;
                        Show(Screen.Pause);
                    });
            }
        }

        public void Play()
        {
            if (resumePending) return;
            if (holdsPause) { resumePending = true; return; }
            Hide();
            flow.RegenerateRun();
        }

        public bool TryPause()
        {
            // Do not steal ownership from level-up selection or hit-stop.
            if (IsOpen || flow.CurrentState != RunFlowController.RunState.Playing || flow.Player == null || Time.timeScale <= 0) return false;
            previousScale = Time.timeScale;
            HoldPause();
            Show(Screen.Pause);
            return true;
        }

        private void HoldPause()
        {
            holdsPause = true;
            suspended.Clear();
            var uiActions = new HashSet<InputAction>();
            if (menuInput != null)
            {
                // Use the actual referenced actions, not an assumed shared action asset.
                foreach (var reference in new[] { menuInput.point, menuInput.leftClick, menuInput.rightClick,
                    menuInput.middleClick, menuInput.scrollWheel, menuInput.move, menuInput.submit,
                    menuInput.cancel, menuInput.trackedDevicePosition, menuInput.trackedDeviceOrientation })
                    if (reference != null && reference.action != null) uiActions.Add(reference.action);
            }
            foreach (var action in InputSystem.ListEnabledActions())
            {
                if (uiActions.Contains(action)) continue;
                suspended.Add(action);
                action.Disable();
            }
            foreach (var action in uiActions) action.Enable();
            Time.timeScale = 0;
        }

        public void ShowDeath()
        {
            resumePending = false;
            // A lethal hit may already have activated hit-stop. Respawning must
            // restore normal play, never a captured zero time scale.
            previousScale = 1f;
            if (!holdsPause) HoldPause();
            deathElapsed = 0f;
            deathButtonsShown = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Show(Screen.Death);
        }

        private void UpdateDeath(float deltaTime)
        {
            deathElapsed += deltaTime;
            float fade = Mathf.Clamp01(deathElapsed / deathFadeDuration);
            shade.color = new Color(0, 0, 0, Mathf.Lerp(.35f, 1f, fade));
            if (deathButtonsShown || deathElapsed < deathFadeDuration + 2f) return;
            deathButtonsShown = true;
            Button("Respawn", .5f, .49f, () => ChooseDeathAction(0));
            Button("Respawn & Change Character", .5f, .37f, () => ChooseDeathAction(1));
            Button("Back to Menu", .5f, .25f, () => ChooseDeathAction(2));
        }

        private void ChooseDeathAction(int action)
        {
            if (CurrentScreen != Screen.Death || !deathButtonsShown) return;
            Hide();
            ReleasePause();
            if (action == 2) flow.LeaveDeadRun();
            else flow.RespawnAfterDeath(action == 1);
        }

        private void Update()
        {
            if (root == null) return;
            if (CurrentScreen == Screen.Death)
            {
                UpdateDeath(Time.unscaledDeltaTime);
                return;
            }
            if (resumePending)
            {
                // Release the menu click/key before enabling combat input again.
                if ((Mouse.current != null && Mouse.current.leftButton.isPressed) ||
                    (Keyboard.current != null && (Keyboard.current.enterKey.isPressed || Keyboard.current.spaceKey.isPressed || Keyboard.current.escapeKey.isPressed)) ||
                    (Gamepad.current != null && (Gamepad.current.buttonSouth.isPressed || Gamepad.current.startButton.isPressed))) return;
                resumePending = false;
                Hide();
                ReleasePause();
                return;
            }
            bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            bool start = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
            if (!escape && !start) return;
            if (!IsOpen) TryPause();
            else if (CurrentScreen == Screen.Pause) Play();
            else if (CurrentScreen == Screen.Shop) Show(Screen.Main);
        }

        private void LateUpdate() { if (holdsPause) Time.timeScale = 0; }
        private void Hide() { CurrentScreen = Screen.Hidden; root.SetActive(false); }
        private void ReleasePause()
        {
            if (!holdsPause) return;
            holdsPause = false;
            foreach (var action in suspended)
            {
                try { action.Enable(); } catch (System.ObjectDisposedException) { }
            }
            suspended.Clear();
            Time.timeScale = previousScale;
        }
        private void OnDestroy()
        {
            ReleasePause();
            if (active == this) active = null;
            if (root != null) Destroy(root);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        private RectTransform Area(string name, float x, float y, float width, float height)
        {
            var rect = Rect(name, page);
            rect.anchorMin = new Vector2(x - width / 2, y - height / 2);
            rect.anchorMax = new Vector2(x + width / 2, y + height / 2);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
        private void Panel(float x, float y, float width, float height)
        {
            Area("Menu backing", x, y, width, height).gameObject.AddComponent<Image>().color = new Color(.04f, .015f, .07f, .82f);
        }
        private void Label(string value, float x, float y, int size, Color color, float width = .8f, float height = .12f)
        {
            var text = Area(value, x, y, width, height).gameObject.AddComponent<Text>();
            text.text = value; text.font = font; text.fontSize = size; text.color = color;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 14; text.resizeTextMaxSize = size;
        }
        private void Button(string caption, float x, float y, UnityAction click)
        {
            var rect = Area(caption, x, y, .28f, .085f);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(.20f, .08f, .30f);
            colors.highlightedColor = new Color(.40f, .19f, .52f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.55f, .32f, .16f);
            button.colors = colors;
            button.onClick.AddListener(click);
            var text = Rect("Label", rect).gameObject.AddComponent<Text>();
            Stretch(text.rectTransform);
            text.font = font; text.text = caption; text.fontSize = 28;
            text.alignment = TextAnchor.MiddleCenter; text.color = new Color(1, .88f, .65f); text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 14; text.resizeTextMaxSize = 28;
            if (EventSystem.current != null && page.GetComponentsInChildren<Button>().Length == 1)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }
    }
}
