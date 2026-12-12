using GravityRoguelike.World;
using UnityEngine;
using UnityEngine.UI;

namespace GravityRoguelike.UI
{
    /// <summary>Room-local objective, with a screen-space bearing to the unlocked exit.</summary>
    public class PortalObjectiveHUD : MonoBehaviour
    {
        private ProceduralGameplayDemo demo;
        private GameObject root;
        private RectTransform panel, arrow;
        private Text label;
        private Canvas canvas;

        private void Awake()
        {
            demo = GetComponent<ProceduralGameplayDemo>();
            root = new GameObject("Portal Objective Canvas", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 110;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            panel = MakeRect("Portal objective", root.transform);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, 1f);
            panel.sizeDelta = new Vector2(470, 58);
            var backing = panel.gameObject.AddComponent<Image>();
            backing.color = new Color(.06f, .025f, .09f, .9f);
            backing.raycastTarget = false;
            var textRect = MakeRect("Objective text", panel);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12, 4);
            textRect.offsetMax = new Vector2(-12, -4);
            label = textRect.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 25;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = 25;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            arrow = MakeRect("Exit direction", panel);
            arrow.anchorMin = arrow.anchorMax = new Vector2(.5f, 0f);
            arrow.anchoredPosition = new Vector2(0, -26);
            arrow.sizeDelta = new Vector2(24, 30);
            var graphic = arrow.gameObject.AddComponent<PortalDirectionArrow>();
            graphic.color = new Color(.8f, .5f, 1f);
            graphic.raycastTarget = false;
            root.SetActive(false);
        }

        private void LateUpdate()
        {
            bool visible = demo != null && demo.ShowPortalObjective && !FrontEndMenu.BlocksGameplay && Time.timeScale > 0f;
            root.SetActive(visible);
            if (!visible) return;
            bool boss = demo.IsCurrentBossRoom;
            bool locked = demo.CurrentExitLocked;
            bool final = demo.CurrentRoomIndex == ProceduralGameplayDemo.RoomCount - 1;
            // The boss health bar uses physical screen pixels; reserve its full height.
            float top = boss && demo.Boss != null && demo.Boss.EncounterActive ? 84f / canvas.scaleFactor : 20f;
            panel.anchoredPosition = new Vector2(0, -top);
            string objective = demo.LevelComplete ? "Level abgeschlossen"
                : locked ? boss ? "Besiege den Boss" : $"Noch {demo.RemainingRoomKills} Gegner"
                : final ? "Ziel freigeschaltet" : "Portal geöffnet";
            label.text = $"Raum {demo.CurrentRoomIndex + 1}/{ProceduralGameplayDemo.RoomCount}  |  {objective}";
            label.color = locked ? new Color(1f, .55f, .5f) : new Color(.85f, .65f, 1f);
            Camera camera = Camera.main;
            bool showArrow = !locked && !demo.LevelComplete && camera != null;
            arrow.gameObject.SetActive(showArrow);
            if (!showArrow) return;
            Vector3 from = camera.WorldToScreenPoint(demo.PlayerPosition);
            Vector3 to = camera.WorldToScreenPoint(demo.CurrentExitPosition);
            Vector2 direction = to - from;
            if (from.z <= 0f || to.z <= 0f || direction.sqrMagnitude < 16f)
            {
                arrow.gameObject.SetActive(false);
                return;
            }
            // Project both points through the actual camera, including its smooth gravity rotation.
            arrow.localRotation = Quaternion.Euler(0, 0, BearingAngle(direction));
        }

        public static float BearingAngle(Vector2 screenDirection)
            => Mathf.Atan2(screenDirection.y, screenDirection.x) * Mathf.Rad2Deg - 90f;

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }

    // A crisp arrowhead without font-glyph or texture dependencies. Points up at zero rotation.
    [RequireComponent(typeof(CanvasRenderer))]
    public class PortalDirectionArrow : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            mesh.AddVert(new Vector3(r.center.x, r.yMax), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.center.x, r.yMin + r.height * .25f), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
