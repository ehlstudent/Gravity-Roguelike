using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    // One dynamic mesh per room. Its fixed vertex arrays hold the four tints, flow arrows and border pulse.
    public sealed class SectionGravityDisplay : MonoBehaviour
    {
        private RoomGravityField field;
        private Mesh mesh;
        private MeshRenderer meshRenderer;
        private Vector3[] vertices;
        private Color32[] colors;
        private int density;
        private readonly float[] flash = new float[4];
        private readonly float[] angles = new float[4];
        private float[] travel;
        private GravityBody player;
        private Camera view;
        private Vector2 crossing, borderAxis;
        private Vector2 borderStart, borderEnd;
        private static float nextPulse;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPulseLimit() => nextPulse = 0f;
        private bool Reduced => GravityRotator.Instance != null && GravityRotator.Instance.ReduceMotion;
        private bool ClaimPulse()
        {
            if (Reduced || Time.time < nextPulse) return false;
            nextPulse = Time.time + Mathf.Max(.5f, field.Settings.pulseInterval);
            return true;
        }
        private float crossedAt = -10;
        private float compassAngle;
        private string readout;
        private int lastStrength = -1;
        private Vector2 lastDirection;
        private Material ownedMaterial;
        private bool showChargeArrow;
        private static readonly Color[] Tints = {
            new Color(.36f,.56f,1), new Color(.65f,.4f,1), new Color(.18f,.85f,.8f), new Color(1,.58f,.28f)
        };

        public void Initialize(RoomGravityField source, Material material)
        {
            field = source;
            density = Mathf.Clamp(field.Settings.flowDensity, 1, 32);
            travel = new float[density * 4];
            for (int i = 0; i < travel.Length; i++) travel[i] = Mathf.Repeat(i * .618034f, 1f);
            int count = 4 + 4 * density + 2;
            vertices = new Vector3[count * 4];
            colors = new Color32[count * 4];
            int[] indices = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                int v = 4*i, t = 6*i;
                indices[t] = v; indices[t+1] = v+1; indices[t+2] = v+2;
                indices[t+3] = v; indices[t+4] = v+2; indices[t+5] = v+3;
            }
            mesh = new Mesh { name = "Section flow" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.triangles = indices;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            if (material == null) material = ownedMaterial = new Material(Shader.Find("Sprites/Default"));
            meshRenderer.sharedMaterial = material;
            meshRenderer.sortingOrder = -150;
            field.OnSectionEntered += Enter;
            field.OnSectionGravityChanged += Turn;
            GravityRotator.OnGravitySwitchRequested += PreviewTurn;
            for (int i = 0; i < 4; i++) angles[i] = ShowcaseRouteClearance.Angle(field.GetSection(i).Direction);
        }
        private void Enter(GravityBody entity, int from, int to)
        {
            if (!entity.TryGetComponent<PlayerController2D>(out _)) return;
            player = entity;
            if (from < 0) return;
            Rect a = field.GetSection(from).Bounds, b = field.GetSection(to).Bounds;
            Vector2 start = Vector2.Max(a.min,b.min), end = Vector2.Min(a.max,b.max);
            Vector2 edge = end-start;
            if (edge.x < 0 || edge.y < 0 || edge.sqrMagnitude == 0 || !ClaimPulse()) return;
            borderStart = start;
            borderEnd = end;
            borderAxis = edge.normalized;
            crossing = borderStart + borderAxis * Mathf.Clamp(Vector2.Dot((Vector2)entity.transform.position-borderStart,borderAxis),0,edge.magnitude);
            crossedAt = Time.time;
        }
        private void Turn(int section, GravityDirection direction)
        {
            if (ClaimPulse()) flash[section] = .25f;
        }
        private void PreviewTurn(RoomGravityField target, int section, Vector2Int direction)
        {
            if (target == field && GravityRotator.Instance.SwitchDelay > 0f)
                showChargeArrow = Reduced || ClaimPulse();
        }

        private void LateUpdate()
        {
            if (field == null) return;
            var settings = field.Settings;
            meshRenderer.enabled = settings.showFlow;
            if (player != null && player.Field == field)
            {
                if (view == null) view = Camera.main;
                Vector2 down = view != null ? (Vector2)view.transform.InverseTransformDirection(player.Down) : player.Down;
                compassAngle = Mathf.LerpAngle(compassAngle, Mathf.Atan2(-down.y, down.x)*Mathf.Rad2Deg,
                    1 - Mathf.Exp(-9 * Time.deltaTime));
                int strength = Mathf.RoundToInt(player.Strength * 10);
                if (strength != lastStrength || player.Down != lastDirection)
                {
                    lastStrength = strength; lastDirection = player.Down;
                    string direction = player.Down.x < 0 ? "West" : player.Down.x > 0 ? "East" : player.Down.y > 0 ? "North" : "South";
                    readout = $"{direction}   {strength / 10f:F1} m/s²";
                }
            }
            if (!settings.showFlow) return;
            var rotator = GravityRotator.Instance;
            int charging = rotator != null && rotator.PendingField == field ? rotator.PendingSection : -1;
            for (int i = 0; i < 4; i++)
            {
                var section = field.GetSection(i);
                Rect r = section.Bounds;
                Color c = Tints[(int)section.Direction];
                flash[i] = Mathf.Max(0, flash[i] - Time.deltaTime);
                c.a = Mathf.Clamp(settings.tintAlpha + (Reduced ? 0f : flash[i] * .06f),0,.07f);
                Quad(i, r.min, new Vector2(r.xMin,r.yMax), r.max, new Vector2(r.xMax,r.yMin), c);
                float target = ShowcaseRouteClearance.Angle(section.Direction);
                if (field.IsHorizon && !Reduced)
                {
                    float baseline = ShowcaseRouteClearance.Angle(RoomGravityField.DirectionAt(field.ConvergingConfiguration,i));
                    target = Mathf.LerpAngle(target,baseline,Mathf.SmoothStep(0,1,field.ReturnPreview(i)));
                }
                angles[i] = Mathf.MoveTowardsAngle(angles[i], target, 540 * Time.deltaTime);
                Vector2 d = Quaternion.Euler(0,0,angles[i]) * Vector2.down;
                Vector2 side = new Vector2(-d.y, d.x);
                for (int j = 0; j < density; j++)
                {
                    int n = i*density+j;
                    Vector2 center = r.min + new Vector2(
                        Mathf.Repeat(j*.7548777f+.21f,1)*r.width, Mathf.Repeat(j*.5698403f+.31f,1)*r.height);
                    float ratio = field.Strength(center) / Mathf.Max(.01f,settings.minStrength);
                    float chargeSpeed = i == charging ? 1f - rotator.ChargeProgress : 1f;
                    travel[n] += Time.deltaTime * Mathf.Min(.6f * ratio,1.2f) * (Reduced ? .35f : 1f) * chargeSpeed;
                    Vector2 drift = d;
                    if (field.IsHorizon && section.Direction == RoomGravityField.DirectionAt(field.ConvergingConfiguration,i))
                        drift = Vector2.Lerp(d,(field.Bounds.center-center).normalized,.32f).normalized;
                    Vector2 p = center + drift * travel[n];
                    p = r.min + new Vector2(.35f + Mathf.Repeat(p.x-r.xMin,r.width-.7f),
                        .35f + Mathf.Repeat(p.y-r.yMin,r.height-.7f));
                    c.a = Reduced && j % 4 != 0 ? 0f : Mathf.Clamp(settings.flowAlpha * (ratio + .5f) * .55f,0,.16f);
                    Quad(4+n, p+d*.28f, p-d*.16f+side*.12f, p-d*.04f, p-d*.16f-side*.12f, c);
                }
            }
            float age = Mathf.Clamp01((Time.time-crossedAt)/.35f);
            Vector2 length = borderAxis * (0.25f + 2.5f * age);
            Vector2 width = new Vector2(-borderAxis.y,borderAxis.x) * .06f;
            Vector2 start = Vector2.Max(borderStart,crossing-length), end = Vector2.Min(borderEnd,crossing+length);
            Quad(4+4*density, start-width,start+width,end+width,end-width,
                new Color(.66f,.78f,1,Reduced ? 0f : (1-age)*.18f));
            int preview = 5+4*density;
            if (charging >= 0 && showChargeArrow)
            {
                Rect bounds = field.GetSection(charging).Bounds;
                Vector2 center = bounds.center;
                Vector2 forward = (Vector2)rotator.PendingDirection * Mathf.Min(1f, bounds.width*.35f, bounds.height*.35f);
                Vector2 side = new Vector2(-forward.y,forward.x)*.5f;
                Quad(preview, center+forward, center-forward+side, center-forward*.45f, center-forward-side,
                    new Color(.8f,.9f,1f,settings.previewArrowAlpha));
            }
            else Quad(preview,field.Bounds.center,field.Bounds.center,field.Bounds.center,field.Bounds.center,Color.clear);
            mesh.vertices = vertices; mesh.colors32 = colors;
            mesh.RecalculateBounds();
        }
        private void Quad(int index, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int v = index*4;
            vertices[v] = transform.InverseTransformPoint(a);
            vertices[v+1] = transform.InverseTransformPoint(b);
            vertices[v+2] = transform.InverseTransformPoint(c);
            vertices[v+3] = transform.InverseTransformPoint(d);
            for (int i=0;i<4;i++) colors[v+i] = color;
        }
        private void OnGUI()
        {
            if (player == null || !player.isActiveAndEnabled || player.Field != field || !field.Settings.showCompass ||
                GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
            Vector2 p = field.Settings.compassPosition;
            var rotator = GravityRotator.Instance;
            bool charging = rotator != null && rotator.PendingField == field;
            GUI.Box(new Rect(p.x,p.y,charging ? 224 : 184,40), "");
            GUI.Label(new Rect(p.x+40,p.y+9,145,28), readout);
            Matrix4x4 old = GUI.matrix;
            Vector2 pivot = p + new Vector2(20,20);
            int ticks = Mathf.RoundToInt((rotator != null ? rotator.CooldownProgress : 1f)*24);
            Color original = GUI.color;
            for (int i=0; i<24; i++)
            {
                GUI.color = i < ticks ? original : original * new Color(1,1,1,.18f);
                float angle = (i / 24f * 2f - .5f) * Mathf.PI;
                Vector2 dot = pivot + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*16f;
                GUI.DrawTexture(new Rect(dot.x-1,dot.y-1,2,2),Texture2D.whiteTexture);
            }
            GUI.color = original;
            if (rotator != null && Time.time-rotator.LastRejectedAt < .15f)
                GUI.color = original * new Color(.75f,.75f,.75f,1);
            GUIUtility.RotateAroundPivot(compassAngle, p + new Vector2(20,20));
            GUI.DrawTexture(new Rect(p.x+9,p.y+19,19,2), Texture2D.whiteTexture);
            GUI.Label(new Rect(p.x+21,p.y+9,15,20), ">");
            GUI.matrix = old;
            GUI.color = original;
            if (charging)
            {
                Vector2 ghost = p + new Vector2(202,20);
                int filled = Mathf.RoundToInt(rotator.ChargeProgress * 24);
                for (int i=0; i<filled; i++)
                {
                    float a = (i / 24f * 2f - .5f) * Mathf.PI;
                    Vector2 dot = ghost + new Vector2(Mathf.Cos(a),Mathf.Sin(a))*16f;
                    GUI.DrawTexture(new Rect(dot.x-1,dot.y-1,2,2),Texture2D.whiteTexture);
                }
                Vector2 dir = rotator.PendingDirection;
                if (view != null) dir = view.transform.InverseTransformDirection(dir);
                GUI.color = original * new Color(.7f,.85f,1f,.75f);
                GUIUtility.RotateAroundPivot(Mathf.Atan2(-dir.y,dir.x)*Mathf.Rad2Deg,ghost);
                GUI.DrawTexture(new Rect(ghost.x-9,ghost.y-1,17,2),Texture2D.whiteTexture);
                GUI.Label(new Rect(ghost.x+2,ghost.y-11,14,20),">");
                GUI.matrix = old;
                GUI.color = original;
            }
            if (!Reduced && Time.time-crossedAt < .75f) GUI.Label(new Rect(p.x,p.y+42,175,25),"Gravity section crossed");
        }
        private void OnDestroy()
        {
            GravityRotator.OnGravitySwitchRequested -= PreviewTurn;
            if (field != null) { field.OnSectionEntered -= Enter; field.OnSectionGravityChanged -= Turn; }
            if (mesh != null) Destroy(mesh);
            if (ownedMaterial != null) Destroy(ownedMaterial);
        }
    }
}
