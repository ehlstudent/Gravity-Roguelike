using UnityEngine;

// The animated body keeps its original clips. A separate sprite pivots about the visible
// centre of Run_1 while flying, independently of the physics body and its foot pivot.
public sealed class SlimeBossVisuals : MonoBehaviour
{
    [SerializeField] private SpriteRenderer pose;
    [SerializeField] private AnimationClip exhaustedClip;
    private SpriteRenderer body, cue;
    private Sprite apex, cueSprite;
    private static readonly int Cue = Shader.PropertyToID("_Cue"), Cold = Shader.PropertyToID("_Cold");
    private bool StillMode => GravityRotator.Instance != null && GravityRotator.Instance.ReduceMotion;
    private ParticleSystem motes;
    private MaterialPropertyBlock block;
    private static readonly int Telegraph = Shader.PropertyToID("_Telegraph"), Enrage = Shader.PropertyToID("_Enrage"),
        Exhausted = Shader.PropertyToID("_Exhausted"), Dissolve = Shader.PropertyToID("_Dissolve"),
        Still = Shader.PropertyToID("_Still"), Aura = Shader.PropertyToID("_Aura");
    // Opaque bounds of Run_1 in its 80 px slice, expressed relative to the imported pivot at 16 PPU.
    private static readonly Vector2 PoseCenter = new Vector2(-1.5f, 13f) / 16f;
    private static readonly Vector2 PoseSize = new Vector2(15, 22) / 16f;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        body = GetComponent<SpriteRenderer>();
        apex = pose.sprite;
        cue = new GameObject("Attack warning").AddComponent<SpriteRenderer>();
        cue.transform.SetParent(transform, false);
        var white = Texture2D.whiteTexture;
        cueSprite = Sprite.Create(white,new Rect(0,0,white.width,white.height),Vector2.one*.5f,white.width,0,SpriteMeshType.FullRect);
        cue.sprite = cueSprite;
        cue.sharedMaterial = body.sharedMaterial;
        cue.sortingLayerID = body.sortingLayerID;
        cue.enabled = false;
        var child = new GameObject("Shadow motes");
        child.transform.SetParent(transform, false);
        motes = child.AddComponent<ParticleSystem>();
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = motes.main;
        main.maxParticles = 12;
        main.startLifetime = 1.8f;
        main.startSpeed = .22f;
        main.startSize = new ParticleSystem.MinMaxCurve(.25f,.6f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.Pause;
        var shape = motes.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = .39f;
        shape.position = new Vector3(0,.3f,0);
        var emission = motes.emission;
        emission.rateOverTime = 4;
        var renderer = motes.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = body.sharedMaterial;
        renderer.sortingOrder = body.sortingOrder - 1;
        block.SetFloat(Aura, 1);
        renderer.SetPropertyBlock(block);
    }

    public void ShowFlight(Vector2 center, Vector2 direction, Vector2 lengthAndWidth, float squash)
    {
        body.enabled = false;
        pose.enabled = true;
        pose.sprite = apex;
        pose.transform.up = direction;
        Vector2 worldScale = new Vector2(lengthAndWidth.y / PoseSize.x / squash,
            lengthAndWidth.x / PoseSize.y * squash);
        float parentScale = transform.lossyScale.x;
        pose.transform.localScale = new Vector3(worldScale.x / parentScale, worldScale.y / parentScale, 1);
        pose.transform.position = (Vector3)center - pose.transform.TransformVector(PoseCenter);
    }

    public void Warning(int kind, Vector2 center, Vector2 axis, Vector2 size)
    {
        cue.enabled = true;
        cue.sortingOrder = kind == 3 ? body.sortingOrder + 1 : -1;
        cue.transform.position = center;
        cue.transform.right = axis;
        cue.transform.localScale = new Vector3(size.x/transform.lossyScale.x,size.y/transform.lossyScale.y,1);
        block.Clear();
        block.SetFloat(Cue,kind);
        block.SetFloat(Still,StillMode ? 1 : 0);
        cue.SetPropertyBlock(block);
    }

    public void ClearWarning() => cue.enabled = false;

    public void RestPose(float elapsed, float recovery)
    {
        BodyPose();
        exhaustedClip.SampleAnimation(pose.gameObject,StillMode ? 0 : Mathf.Repeat(elapsed,exhaustedClip.length));
        pose.transform.localScale = new Vector3(1+.12f*(1-recovery),.72f+.28f*recovery,1);
        Vector2 up = transform.up;
        float bob = StillMode ? 0 : .035f*Mathf.Sin(elapsed*4);
        Warning(3,(Vector2)transform.position+up*(.88f+bob)*transform.lossyScale.y,transform.right,
            Vector2.one*.26f*transform.lossyScale.x);
    }

    public void InhalePose(float progress)
    {
        BodyPose();
        pose.sprite = body.sprite;
        pose.transform.localScale = new Vector3(1+.22f*progress,1-.16f*progress,1);
    }

    private void BodyPose()
    {
        body.enabled = false;
        pose.enabled = true;
        pose.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
        pose.flipX = body.flipX;
    }

    private void OnDestroy() { if (cueSprite != null) Destroy(cueSprite); }

    public void ShowBody()
    {
        pose.enabled = false;
        body.enabled = true;
    }

    public void Shade(float telegraph, float enrage, float exhausted, float dissolve, bool dying, bool suction)
    {
        bool still = GravityRotator.Instance != null && GravityRotator.Instance.ReduceMotion;
        var sprite = pose.enabled ? pose : body;
        sprite.GetPropertyBlock(block);
        block.SetFloat(Cold, suction ? 1 : 0);
        block.SetFloat(Telegraph, telegraph);
        block.SetFloat(Enrage, enrage);
        block.SetFloat(Exhausted, exhausted);
        block.SetFloat(Dissolve, dissolve);
        block.SetFloat(Still, still ? 1 : 0);
        sprite.SetPropertyBlock(block);
        if (still || dying)
        {
            if (motes.isPlaying) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        else if (!motes.isPlaying) motes.Play();
    }
}

