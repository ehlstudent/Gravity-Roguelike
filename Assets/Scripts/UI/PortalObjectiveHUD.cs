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
        private RectTransform panel;
        private readonly RectTransform[] arrows = new RectTransform[ProceduralGameplayDemo.MaxPortals + 1];
        private readonly Text[] captions = new Text[ProceduralGameplayDemo.MaxPortals + 1];
        private readonly Text[] markers = new Text[ProceduralGameplayDemo.MaxPortals + 1];
        private Text label, returnLabel;
        private (string room, int kills, bool locked, bool complete, EncounterType type, bool key, bool keyHere)? lastObjective;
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
            for (int i = 0; i < arrows.Length; i++)
            {
                var slot = MakeRect("Choice", panel);
                slot.anchorMin = slot.anchorMax = new Vector2(.5f, 0f);
                slot.sizeDelta = new Vector2(148, 42);
                var bg = slot.gameObject.AddComponent<Image>();
                bg.color = backing.color;
                bg.raycastTarget = false;
                var arrow = arrows[i] = MakeRect("Direction", slot);
                arrow.anchoredPosition = new Vector2(-51, 0);
                arrow.sizeDelta = new Vector2(18, 24);
                arrow.gameObject.AddComponent<PortalDirectionArrow>().raycastTarget = false;
                var title = MakeRect("Destination", slot);
                title.anchoredPosition = new Vector2(16, 0);
                title.sizeDelta = new Vector2(104, 40);
                var caption = captions[i] = title.gameObject.AddComponent<Text>();
                caption.font = label.font;
                caption.fontSize = 21;
                caption.alignment = TextAnchor.MiddleCenter;
                caption.raycastTarget = false;
                var marker = MakeRect("Portal label", root.transform);
                marker.sizeDelta = new Vector2(170, 34);
                var text = markers[i] = marker.gameObject.AddComponent<Text>();
                text.font = label.font;
                text.fontSize = 23;
                text.fontStyle = FontStyle.Bold;
                text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
                var outline = marker.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.04f, .01f, .06f, 1f);
                outline.effectDistance = new Vector2(2, -2);
            }
            returnLabel = Instantiate(markers[0], root.transform);
            returnLabel.name = "Return portal label";
            returnLabel.color = Color.cyan;
            root.SetActive(false);
        }

        private void LateUpdate()
        {
            bool visible = demo != null && demo.ShowPortalObjective && !FrontEndMenu.BlocksGameplay && Time.timeScale > 0f;
            if (root.activeSelf != visible) root.SetActive(visible);
            if (!visible) return;
            bool boss = demo.IsCurrentBossRoom;
            bool locked = demo.CurrentExitLocked;
            bool exitRoom = demo.IsExitRoom;
            // The boss health bar uses physical screen pixels; reserve its full height.
            float top = boss && demo.Boss != null && demo.Boss.EncounterActive ? 84f / canvas.scaleFactor : 20f;
            panel.anchoredPosition = new Vector2(0, -top);
            var type = demo.IsHardRoom ? EncounterType.Hard : demo.IsMerchantRoom ? EncounterType.Merchant
                : boss ? EncounterType.Boss : exitRoom ? EncounterType.Exit : EncounterType.Normal;
            var state = (demo.CurrentRoomLabel, demo.RemainingRoomKills, locked, demo.LevelComplete, type, demo.HasKey, demo.KeyInRoom);
            if (lastObjective != state)
            {
                lastObjective = state;
                string objective = demo.LevelComplete ? "Stage abgeschlossen"
                    : locked ? boss ? "Besiege den Boss" : $"Noch {demo.RemainingRoomKills} Gegner"
                    : demo.KeyInRoom ? "Schlüssel aufheben"
                    : exitRoom ? demo.HasKey ? "Ziel freigeschaltet" : "Schlüssel fehlt (Boss besiegen)"
                    : "Portal wählen [Y]";
                string mode = demo.IsHardRoom ? " · Schwer" : demo.IsMerchantRoom ? " · Händler" : boss ? " · Boss"
                    : exitRoom ? " · Ausgang" : "";
                label.text = $"Raum {demo.CurrentRoomLabel}{mode}  |  {objective}";
                label.color = locked || (exitRoom && !demo.HasKey) ? new Color(1f, .55f, .5f)
                    : demo.KeyInRoom ? new Color(1f, .85f, .3f) : new Color(.85f, .65f, 1f);
            }
            returnLabel.enabled = false;
            Camera camera = Camera.main;
            // Slots: every open door, plus the goal in an unlocked exit room.
            int doors = demo.LevelComplete || camera == null ? 0 : demo.PortalCount;
            int count = 0;
            var slots = new int[arrows.Length];
            for (int i = 0; i < doors && count < slots.Length; i++)
                if (demo.PortalAt(i).gameObject.activeSelf && !demo.PortalAt(i).Locked) slots[count++] = i;
            if (exitRoom && !locked && demo.HasKey && !demo.LevelComplete && camera != null && count < slots.Length) slots[count++] = -1;
            Vector3 from = count > 0 ? camera.WorldToScreenPoint(demo.PlayerPosition) : default;
            for (int i = 0; i < arrows.Length; i++)
            {
                var arrow = arrows[i];
                var slot = (RectTransform)arrow.parent;
                if (slot.gameObject.activeSelf != (i < count)) slot.gameObject.SetActive(i < count);
                if (i >= count)
                {
                    markers[i].enabled = false;
                    continue;
                }
                bool goalSlot = slots[i] < 0;
                slot.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 156, -25);
                Portal portal = goalSlot ? null : demo.PortalAt(slots[i]);
                Color tint = goalSlot ? Color.green : portal.Tint;
                bool near = !goalSlot && demo.CanUsePortal(slots[i]);
                captions[i].text = goalSlot ? "Ziel" : portal.Caption;
                captions[i].color = Color.Lerp(tint, Color.white, .35f);
                slot.GetComponent<Image>().color = near ? Color.Lerp(Color.black, tint, .48f) : new Color(.06f, .025f, .09f, .9f);
                arrow.GetComponent<PortalDirectionArrow>().color = tint;
                Vector3 to = camera.WorldToScreenPoint(goalSlot ? demo.CurrentExitPosition : portal.transform.position);
                var marker = markers[i];
                marker.enabled = !goalSlot && to.z > 0 && camera.pixelRect.Contains(to);
                if (marker.enabled)
                {
                    marker.color = captions[i].color;
                    marker.text = near ? portal.Caption + " [Y]" : portal.Caption;
                    float offset = camera.pixelHeight / (2f * camera.orthographicSize) + 22f * canvas.scaleFactor;
                    marker.transform.position = new Vector3(to.x, to.y + (to.y > Screen.height - offset - 130f * canvas.scaleFactor ? -offset : offset), 0);
                }
                Vector2 direction = to - from;
                arrow.gameObject.SetActive(from.z > 0 && to.z > 0 && direction.sqrMagnitude >= 16f);
                arrow.localRotation = Quaternion.Euler(0, 0, BearingAngle(direction));
            }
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
