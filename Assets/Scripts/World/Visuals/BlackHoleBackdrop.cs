using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>Camera-relative scenery only; never moves the camera or gameplay objects.</summary>
    [ExecuteAlways, DefaultExecutionOrder(1000)]
    public class BlackHoleBackdrop : MonoBehaviour
    {
        public enum Placement
        {
            /// <summary>Fixed in the world behind the current room; the camera moves past it and does not turn it.</summary>
            FixedInWorld,
            /// <summary>Original behaviour: follows the camera and drifts slightly with room and camera position.</summary>
            FollowCamera
        }

        [SerializeField] private Camera viewCamera;
        [Tooltip("Fixed In World: the black hole hangs still behind the current room's centre. Follow Camera: the old drifting behaviour.")]
        [SerializeField] private Placement placement = Placement.FixedInWorld;
        [Tooltip("Fixed In World only: share of the camera movement the black hole follows. 0 = moves exactly like the " +
                 "cave (looks close), higher values let it lag behind and stay longer in view.")]
        [SerializeField, Range(0f, 1f)] private float depthFollow = 0.25f;
        [Tooltip("Optional generated run. Its current room centre takes priority over the preview anchor.")]
        [SerializeField] private ProceduralGameplayDemo generatedRun;
        [Tooltip("Optional read-only room anchor. Without one, the camera's global position supplies the viewing angle.")]
        [SerializeField] private Transform roomAnchor;
        [SerializeField] private Vector2 worldReferencePoint;
        [Min(0), SerializeField] private float roomPositionToOffsetMultiplier = 0.02f;
        [Tooltip("Additional, very small motion within a room. Never moves the camera.")]
        [Min(0), SerializeField] private float parallaxFactor = 0.002f;
        [Tooltip("Maximum viewing-angle offset in camera-plane world units. Also limited to the visible view.")]
        [SerializeField] private Vector2 maximumOffset = new Vector2(3f, 1.5f);
        [Min(0), SerializeField] private float smoothingTime = 1.5f;
        [Tooltip("Height of the full black-hole artwork relative to the camera's visible height.")]
        [Min(0.1f), SerializeField] private float blackHoleViewHeight = 1.35f;
        [Min(0.01f), SerializeField] private float cameraDistance = 20f;
        [SerializeField] private SpriteRenderer sky;
        [SerializeField] private Transform blackHole;
        [SerializeField] private Transform farClouds;
        [Header("Background intensity")]
        [Range(0, 2), SerializeField] private float glowIntensity = 0.75f;
        [Range(0, 1), SerializeField] private float haloAlpha = 0.3f;
        [Range(0, 1), SerializeField] private float discBrightness = 0.65f;
        [Range(0, 1), SerializeField] private float discOpacity = 0.8f;
        [SerializeField] private Renderer haloRenderer;
        [SerializeField] private SpriteRenderer discRenderer;
        [Header("Run progression")]
        [Min(.05f), SerializeField] private float minScale = .44f, maxScale = 1.28f;
        [SerializeField] private AnimationCurve growth = new AnimationCurve(new Keyframe(0,0,0,0),new Keyframe(1,1,2,2));
        [Min(.01f), SerializeField] private float maxGrowthPerSecond = .23f;
        [SerializeField] private Color coldDisc = new Color(.52f,.68f,1);
        [SerializeField] private Color horizonDisc = new Color(1,.27f,.10f);
        [SerializeField] private AnimationCurve heat = AnimationCurve.Linear(0,0,1,1);
        [SerializeField] private Vector2 spinRates = new Vector2(.15f,.75f);
        [Range(0,.05f), SerializeField] private float lensing = .025f;
        [Header("Optional projectile pull")]
        [SerializeField] private bool blackHolePullEnabled;
        [Min(0), SerializeField] private float pullAcceleration = .65f;
        [Range(0,.2f), SerializeField] private float maxPullFraction = .08f;
        private BlackHoleProgress progress;
        private BlackHoleDebris debris;
        private MaterialPropertyBlock discProperties;
        private float sizeFactor, phase;
        private static BlackHoleBackdrop pullSource;

        internal static Vector2 ProjectilePull(float sectionAcceleration)
        {
            if (pullSource == null || pullSource.viewCamera == null) return Vector2.zero;
            Vector2 direction = pullSource.blackHole.position - pullSource.viewCamera.transform.position;
            return direction.normalized * Mathf.Min(pullSource.pullAcceleration, sectionAcceleration * pullSource.maxPullFraction);
        }
        internal static bool HasProjectilePull => pullSource != null;

        [Header("Dark run")]
        [Tooltip("Brightness of the sky, black hole, halo and clouds while a player is in the run (menus stay at 1). " +
                 "Keeps the bright purple from lighting up the dark caves.")]
        [Range(0, 1), SerializeField] private float runBrightness = 0.45f;
        [Tooltip("Seconds to fade between menu and run brightness.")]
        [Min(0), SerializeField] private float runFadeTime = 0.8f;
        private float dim = 1f;
        private PlayerController2D runPlayer;
        private float nextPlayerSearch;
        private Color skyColor;
        private SpriteRenderer[] clouds;
        private Color[] cloudColors;

        private Vector2 offset;
        private Vector2 offsetVelocity;
        private bool positioned;
        private MaterialPropertyBlock haloProperties;
        private bool appearanceDirty = true;

        private void OnEnable()
        {
            positioned = false;
            appearanceDirty = true;
            progress = GetComponent<BlackHoleProgress>();
            debris = GetComponent<BlackHoleDebris>();
            sizeFactor = progress != null ? Mathf.Lerp(minScale,maxScale,growth.Evaluate(progress.Proximity01)) : 1f;
        }

        private void OnDisable()
        {
            if (pullSource == this) pullSource = null;
            if (debris != null) debris.Hide();
        }
        private void OnValidate() => appearanceDirty = true;

        private void ApplyAppearance()
        {
            if (haloRenderer != null)
            {
                if (haloProperties == null) haloProperties = new MaterialPropertyBlock();
                haloRenderer.GetPropertyBlock(haloProperties);
                haloProperties.SetFloat("_GlowIntensity", Mathf.Min(.75f, glowIntensity) * dim);
                haloProperties.SetFloat("_HaloAlpha", Mathf.Min(.3f, haloAlpha) * dim);
                haloRenderer.SetPropertyBlock(haloProperties);
            }
            if (discRenderer != null)
            {
                float brightness = Mathf.Min(.65f, discBrightness) * dim;
                discRenderer.color = new Color(brightness, brightness, brightness, Mathf.Min(.8f, discOpacity));
            }
            if (sky != null)
            {
                if (clouds == null) // First call: remember the authored colours, dimming scales them.
                {
                    skyColor = sky.color;
                    clouds = farClouds != null ? farClouds.GetComponentsInChildren<SpriteRenderer>(true) : new SpriteRenderer[0];
                    cloudColors = new Color[clouds.Length];
                    for (int i = 0; i < clouds.Length; i++) cloudColors[i] = clouds[i].color;
                }
                sky.color = Dimmed(skyColor);
                for (int i = 0; i < clouds.Length; i++)
                    if (clouds[i] != null) clouds[i].color = Dimmed(cloudColors[i]);
            }
            if (Application.isPlaying && blackHolePullEnabled) pullSource = this;
            else if (pullSource == this) pullSource = null;
            appearanceDirty = false;
        }

        private Color Dimmed(Color original) => new Color(original.r * dim, original.g * dim, original.b * dim, original.a);

        // Fades the backdrop down while a run is on, like LightingDirector does with the global light.
        private void UpdateRunDim()
        {
            if (!Application.isPlaying) return; // The editor preview keeps full brightness.
            if (runPlayer == null && Time.unscaledTime >= nextPlayerSearch)
            {
                nextPlayerSearch = Time.unscaledTime + 0.25f;
                runPlayer = FindAnyObjectByType<PlayerController2D>();
            }
            bool inRun = runPlayer != null && runPlayer.isActiveAndEnabled;
            float step = runFadeTime > 0f ? Time.unscaledDeltaTime / runFadeTime * (1f - runBrightness) : 1f;
            float target = inRun ? runBrightness : 1f;
            float next = Mathf.MoveTowards(dim, target, step);
            if (!Mathf.Approximately(next, dim)) appearanceDirty = true;
            dim = next;
        }

        private void LateUpdate()
        {
            UpdateRunDim();
            if (appearanceDirty) ApplyAppearance();
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera == null || sky == null || blackHole == null) return;

            bool reduced = GravityRotator.Instance != null && GravityRotator.Instance.ReduceMotion;
            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            if (progress != null) progress.Sample(generatedRun, reduced, dt);
            float proximity = progress != null ? progress.Proximity01 : 0f;
            float targetSize = Mathf.Lerp(minScale, Mathf.Max(minScale,maxScale), growth.Evaluate(proximity));
            if (progress != null) sizeFactor = Mathf.MoveTowards(sizeFactor,targetSize,maxGrowthPerSecond*dt);
            if (discRenderer != null)
            {
                if (placement == Placement.FixedInWorld) phase = 0f;
                else if (!reduced) phase = Mathf.Repeat(phase + dt * Mathf.Lerp(spinRates.x,spinRates.y,proximity), 2*Mathf.PI);
                discProperties ??= new MaterialPropertyBlock();
                discProperties.SetFloat("_Depth", proximity);
                discProperties.SetFloat("_Phase", phase);
                discProperties.SetFloat("_Lensing", lensing);
                discProperties.SetColor("_DiscTint", Color.Lerp(coldDisc,horizonDisc,heat.Evaluate(proximity)));
                discRenderer.SetPropertyBlock(discProperties);
            }
            if (haloRenderer != null)
            {
                haloProperties.SetFloat("_ShimmerSpeed",reduced ? 0f : .25f);
                haloRenderer.SetPropertyBlock(haloProperties);
            }
            Transform cameraTransform = viewCamera.transform;
            float distance = Mathf.Clamp(cameraDistance, viewCamera.nearClipPlane + 0.1f,
                Mathf.Max(viewCamera.nearClipPlane + 0.1f, viewCamera.farClipPlane - 0.1f));
            float halfHeight = viewCamera.orthographic ? viewCamera.orthographicSize
                : Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * distance;
            float halfWidth = halfHeight * viewCamera.aspect;
            Vector2 cameraPosition = cameraTransform.position;
            Vector2 roomPosition = cameraPosition;
            bool hasRoom = generatedRun != null && generatedRun.TryGetCurrentRoomWorldPosition(out roomPosition);
            if (!hasRoom)
            {
                hasRoom = roomAnchor != null;
                roomPosition = hasRoom ? (Vector2)roomAnchor.position : cameraPosition;
            }
            Vector2 desired = -(roomPosition - worldReferencePoint) * roomPositionToOffsetMultiplier
                - (cameraPosition - (hasRoom ? roomPosition : worldReferencePoint)) * parallaxFactor;
            Vector3 worldOffset = desired;
            desired = new Vector2(Vector3.Dot(worldOffset, cameraTransform.right),
                Vector3.Dot(worldOffset, cameraTransform.up));
            desired *= sizeFactor;
            float limitX = Mathf.Min(Mathf.Abs(maximumOffset.x)*sizeFactor, halfWidth * 0.3f);
            float limitY = Mathf.Min(Mathf.Abs(maximumOffset.y)*sizeFactor, halfHeight * 0.22f);
            desired.x = Mathf.Clamp(desired.x, -limitX, limitX);
            desired.y = Mathf.Clamp(desired.y, -limitY, limitY);

            offset = positioned && Application.isPlaying && smoothingTime > 0
                ? Vector2.SmoothDamp(offset, desired, ref offsetVelocity, smoothingTime,
                    Mathf.Infinity, Time.unscaledDeltaTime)
                : desired;
            // Clamp after smoothing too, including when the viewport or camera size changes.
            offset.x = Mathf.Clamp(offset.x, -limitX, limitX);
            offset.y = Mathf.Clamp(offset.y, -limitY, limitY);
            transform.SetPositionAndRotation(cameraTransform.position + cameraTransform.forward * distance,
                cameraTransform.rotation);
            transform.localScale = Vector3.one;
            // Tiled sky is deliberately oversized; camera travel cannot uncover its edges.
            float diagonal = 2f * new Vector2(halfWidth,halfHeight).magnitude;
            sky.size = Vector2.one * (diagonal * 1.1f + 2.6f * new Vector2(limitX,limitY).magnitude);
            // Supplied artwork is 96 px at 16 PPU, i.e. six units high.
            blackHole.localScale = Vector3.one * (halfHeight * 2f * blackHoleViewHeight * sizeFactor / 6f);
            if (placement == Placement.FixedInWorld)
            {
                // Same depth as the rest of the backdrop, but at a fixed world spot and upright in the world:
                // walking and gravity turns move the view, not the black hole. A new room re-centres it.
                Vector2 anchor = hasRoom ? roomPosition : worldReferencePoint;
                // Parallax: far objects slide past slower than the cave, which reads as depth.
                anchor += (cameraPosition - anchor) * depthFollow;
                blackHole.SetPositionAndRotation(new Vector3(anchor.x, anchor.y, transform.position.z), Quaternion.identity);
            }
            else
            {
                blackHole.localRotation = Quaternion.identity;
                blackHole.localPosition = new Vector3(offset.x, offset.y + halfHeight * 0.08f, 0);
            }
            if (farClouds != null)
            {
                // Fixed In World: the clouds stay a plain screen layer without drift.
                Vector2 cloudOffset = placement == Placement.FixedInWorld ? Vector2.zero : offset * 1.3f;
                farClouds.localPosition = new Vector3(cloudOffset.x, cloudOffset.y, 0);
                farClouds.localScale = new Vector3(halfWidth, halfHeight, 1);
            }
            positioned = true;
            if (debris != null && Application.isPlaying)
                debris.Draw(viewCamera,sky,blackHole.localPosition,halfWidth,halfHeight,proximity,reduced,dt);
        }
    }
}
