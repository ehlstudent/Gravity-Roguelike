using GravityRoguelike.Economy;
using GravityRoguelike.World.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.World
{
    /// <summary>Starts a single encounter on the test scene's authored cave tilemap.</summary>
    [RequireComponent(typeof(RoomGrid))]
    public sealed class SlimeBossTestRoom : MonoBehaviour
    {
        [SerializeField] private PlayerController2D player;
        [SerializeField] private SlimeBossController boss;
        [SerializeField] private CameraFollow2D roomCamera;
        [SerializeField] private FractureSettings fracture = new FractureSettings();
        [SerializeField] private Material sectionFlowMaterial;
        [SerializeField] private ShopPoolDefinition economyPool;

        private const int RoomSeed = 1471;
        private RunEconomy economy;
        private bool restarting;

        private void Start()
        {
            var grid = GetComponent<RoomGrid>();
            var map = grid.solid;
            var cells = map.cellBounds;
            var bounds = new RectInt((Vector2Int)cells.min, (Vector2Int)cells.size);
            grid.ActiveRoom = bounds;
            Vector2 min = map.CellToWorld(cells.min);
            Vector2 max = map.CellToWorld(cells.max);
            var area = new Rect(min, max - min);

            var field = gameObject.AddComponent<RoomGravityField>();
            field.Initialize(area, 0, player.transform.position, fracture, RoomSeed);
            gameObject.AddComponent<SectionGravityDisplay>().Initialize(field, sectionFlowMaterial);
            var rotator = GravityRotator.Instance;
            if (rotator == null) rotator = new GameObject("Gravity Rotator").AddComponent<GravityRotator>();
            rotator.BindPlayer(player);
            roomCamera.SetTarget(player.transform);
            roomCamera.FrameRoom(area, false);

            RunEconomy.Begin(economyPool, RoomSeed);
            economy = RunEconomy.Current;
            economy.Bind(player, economyPool.ClassFor(player));
            economy.Enter(0, false);
            boss.Configure(grid, player.transform, bounds);
        }

        private void Update()
        {
            if (restarting || Keyboard.current == null || !Keyboard.current.rKey.wasPressedThisFrame) return;
            restarting = true;
            var scene = gameObject.scene;
#if UNITY_EDITOR
            // Standalone test scenes can be played directly without a Build Profile entry.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadSceneAsync(scene.buildIndex);
#endif
        }

        private void OnDestroy()
        {
            if (economy != null && economy == RunEconomy.Current) RunEconomy.End();
        }
    }
}
