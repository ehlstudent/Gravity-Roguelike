#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.World.Stages
{
    /// <summary>
    /// Debug view of the stage maze generator (editor and development builds only).
    /// F7: show/hide (opens on the maze of the running game) · F8: random seed ·
    /// F9 / F10: previous / next stage. Browsing never changes the game.
    /// </summary>
    public class StageLayoutPreview : MonoBehaviour
    {
        private const float Cell = 46f, Gap = 18f, Margin = 16f;
        private bool visible;
        private int seed = 1;
        private int stage = 1;
        private StageLayout layout;
        private bool browsing;
        private ProceduralGameplayDemo demo;
        // While not browsing, show the maze the game actually generated.
        private StageLayout Shown => !browsing && demo != null && demo.Layout != null ? demo.Layout : layout;
        private Texture2D white;
        private GUIStyle label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene;
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<StageLayoutPreview>(FindObjectsInactive.Include) != null) return;
            new GameObject("Stage Layout Preview").AddComponent<StageLayoutPreview>();
        }

        private void Awake()
        {
            white = Texture2D.whiteTexture;
            seed = Random.Range(1, 100000);
            Rebuild();
        }

        private void Rebuild()
        {
            layout = StageLayout.Generate(seed, stage);
            Debug.Log($"[StageLayout] seed {seed} · {layout.Difficulty} · {layout.Rooms.Count} rooms, boss at distance {layout.Boss.Distance}");
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.f7Key.wasPressedThisFrame)
            {
                visible = !visible;
                if (demo == null) demo = FindAnyObjectByType<ProceduralGameplayDemo>();
                if (visible && demo != null && demo.Layout != null)
                {
                    // Start browsing from the game's own seed and stage.
                    browsing = false;
                    seed = demo.Layout.Seed;
                    stage = demo.Layout.Stage;
                }
            }
            if (!visible) return;
            if (keyboard.f8Key.wasPressedThisFrame) { seed = Random.Range(1, 100000); Browse(); }
            if (keyboard.f9Key.wasPressedThisFrame && stage > 1) { stage--; Browse(); }
            if (keyboard.f10Key.wasPressedThisFrame) { stage++; Browse(); }
        }

        private void Browse()
        {
            browsing = true;
            Rebuild();
        }

        private static Color ColorOf(StageRoomType type) => type switch
        {
            StageRoomType.Start => new Color(.35f, .85f, 1f),
            StageRoomType.Hard => new Color(.95f, .35f, .3f),
            StageRoomType.Merchant => new Color(1f, .85f, .15f),
            StageRoomType.Treasure => new Color(.4f, 1f, .5f),
            StageRoomType.Boss => new Color(.75f, .2f, 1f),
            StageRoomType.Exit => Color.white,
            _ => new Color(.55f, .5f, .65f),
        };

        private static string LetterOf(StageRoomType type) => type switch
        {
            StageRoomType.Start => "S", StageRoomType.Hard => "H", StageRoomType.Merchant => "$",
            StageRoomType.Treasure => "T", StageRoomType.Boss => "B", StageRoomType.Exit => "X", _ => "",
        };

        private void OnGUI()
        {
            var layout = Shown;
            if (!visible || layout == null) return;
            var here = !browsing && demo != null ? demo.CurrentNode : null;
            if (label == null)
                label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 18 };
            int n = layout.GridSize;
            float size = n * Cell + (n - 1) * Gap;
            var area = new Rect(Screen.width - size - Margin * 3, Margin, size + Margin * 2, size + Margin * 2 + 58);
            GUI.color = new Color(0, 0, 0, .8f);
            GUI.DrawTexture(area, white);
            Vector2 origin = new Vector2(area.x + Margin, area.y + Margin);
            Rect CellRect(Vector2Int c) => new Rect(origin.x + c.x * (Cell + Gap), origin.y + (n - 1 - c.y) * (Cell + Gap), Cell, Cell);

            // Empty grid cells, then doors, then rooms on top.
            GUI.color = new Color(1, 1, 1, .06f);
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++) GUI.DrawTexture(CellRect(new Vector2Int(x, y)), white);
            GUI.color = new Color(.8f, .8f, .9f);
            foreach (var room in layout.Rooms)
            {
                var r = CellRect(room.Cell);
                if (room.HasLink(StageDirection.East))
                    GUI.DrawTexture(new Rect(r.xMax, r.center.y - 3, Gap, 6), white);
                if (room.HasLink(StageDirection.South))
                    GUI.DrawTexture(new Rect(r.center.x - 3, r.yMax, 6, Gap), white);
            }
            foreach (var room in layout.Rooms)
            {
                var r = CellRect(room.Cell);
                if (room == here)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), white);
                }
                GUI.color = ColorOf(room.Type);
                GUI.DrawTexture(r, white);
                GUI.color = Color.black;
                GUI.Label(r, LetterOf(room.Type), label);
            }
            GUI.color = Color.white;
            var info = new Rect(area.x + 8, area.yMax - 56, area.width - 16, 54);
            GUI.Label(info, $"{(browsing ? "Vorschau" : "Aktueller Run")} · Stage {layout.Stage} · Seed {layout.Seed} · {layout.Rooms.Count} Räume · Boss-Distanz {layout.Boss.Distance}\n" +
                "F8 zufälliger Seed · F9/F10 Stage −/+ · F7 aus (zurück zum Run)");
        }
    }
}
#endif
