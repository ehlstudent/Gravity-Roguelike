using GravityRoguelike.World;
using GravityRoguelike.World.Stages;
using UnityEngine;

namespace GravityRoguelike.UI
{
    /// <summary>
    /// Minimap of the current stage (top right). Visited rooms show their type, rooms next to
    /// a visited room show as "?", the current room is outlined and pulses. Added automatically.
    /// </summary>
    public class StageMinimap : MonoBehaviour
    {
        [SerializeField] private float cellSize = 24f;
        [SerializeField] private float gap = 9f;
        [SerializeField] private Vector2 margin = new Vector2(20f, 20f);
        private ProceduralGameplayDemo demo;
        private GUIStyle letters;

        private void Awake() => demo = GetComponent<ProceduralGameplayDemo>();

        private static Color ColorOf(StageRoomType type) => type switch
        {
            StageRoomType.Start => new Color(.35f, .85f, 1f),
            StageRoomType.Hard => new Color(.95f, .35f, .3f),
            StageRoomType.Merchant => new Color(1f, .85f, .15f),
            StageRoomType.Treasure => new Color(.4f, 1f, .5f),
            StageRoomType.Boss => new Color(1f, .46f, .08f),
            StageRoomType.Exit => Color.white,
            _ => new Color(.62f, .45f, .9f),
        };

        private static string LetterOf(StageRoomType type) => type switch
        {
            StageRoomType.Start => "S", StageRoomType.Merchant => "$", StageRoomType.Treasure => "T",
            StageRoomType.Boss => "B", StageRoomType.Exit => "X", _ => "",
        };

        // With the key, the exit is revealed on the map.
        private bool Revealed(StageRoom room) => demo.HasVisited(room) || (room.Type == StageRoomType.Exit && demo.HasKey);

        private bool Known(StageRoom room)
        {
            if (Revealed(room)) return true;
            foreach (var direction in room.Links())
                if (demo.HasVisited(room.Neighbor(direction))) return true;
            return false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (demo == null || !demo.ShowPortalObjective || FrontEndMenu.BlocksGameplay || Time.timeScale <= 0f) return;
            var layout = demo.Layout;
            var here = demo.CurrentNode;
            if (layout == null || here == null) return;
            if (letters == null)
                letters = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 14 };

            // Scale with the screen like the other HUD canvases (reference height 1080).
            float scale = Screen.height / 1080f;
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            int n = layout.GridSize;
            float size = n * cellSize + (n - 1) * gap;
            var panel = new Rect(width - size - margin.x - 16, margin.y, size + 16, size + 16 + 22);
            Vector2 origin = new Vector2(panel.x + 8, panel.y + 8);
            Rect CellRect(Vector2Int c) => new Rect(origin.x + c.x * (cellSize + gap),
                origin.y + (n - 1 - c.y) * (cellSize + gap), cellSize, cellSize);

            var white = Texture2D.whiteTexture;
            GUI.color = new Color(.06f, .025f, .09f, .85f);
            GUI.DrawTexture(panel, white);

            // Doors first (only between rooms the player knows), then rooms on top.
            foreach (var room in layout.Rooms)
            {
                if (!demo.HasVisited(room)) continue;
                var r = CellRect(room.Cell);
                foreach (var direction in room.Links())
                {
                    GUI.color = new Color(.8f, .75f, .9f, .8f);
                    Vector2 step = StageLayout.Step(direction);
                    var door = step.x != 0
                        ? new Rect(step.x > 0 ? r.xMax : r.x - gap, r.center.y - 2, gap, 4)
                        : new Rect(r.center.x - 2, step.y > 0 ? r.y - gap : r.yMax, 4, gap);
                    GUI.DrawTexture(door, white);
                }
            }
            foreach (var room in layout.Rooms)
            {
                if (!Known(room)) continue;
                var r = CellRect(room.Cell);
                bool visited = Revealed(room);
                Color color = visited ? ColorOf(room.Type) : new Color(.35f, .3f, .45f);
                if (room == here)
                {
                    float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f);
                    GUI.color = Color.Lerp(Color.white, color, pulse * .4f);
                    GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), white);
                }
                GUI.color = visited ? color : color * new Color(1, 1, 1, .8f);
                GUI.DrawTexture(r, white);
                GUI.color = new Color(.05f, .02f, .08f);
                GUI.Label(r, visited ? LetterOf(room.Type) : "?", letters);
            }
            GUI.color = new Color(.85f, .65f, 1f);
            GUI.Label(new Rect(panel.x, panel.yMax - 24, panel.width, 22), "Raum " + demo.CurrentRoomLabel, letters);
            if (demo.HasKey)
            {
                GUI.color = new Color(1f, .85f, .3f);
                GUI.Label(new Rect(panel.x, panel.yMax, panel.width, 22), "Schlüssel", letters);
            }
            GUI.color = Color.white;
            GUI.matrix = previous;
        }
    }
}
