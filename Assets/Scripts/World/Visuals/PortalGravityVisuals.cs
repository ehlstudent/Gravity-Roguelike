using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GravityRoguelike.World.Visuals
{
    [DisallowMultipleComponent, RequireComponent(typeof(Portal))]
    public sealed class PortalGravityVisuals : MonoBehaviour
    {
        private enum PortalDesign { ClassicOrbs, IllustratedRifts, IllustratedRiftsC }
        [SerializeField] private PortalDesign portalDesign;
        [SerializeField] private Material riftMaterial;
        [SerializeField] private Sprite classicOrb;
        [SerializeField] private PortalTypeDefinition normal, hard, market, boss;
        [SerializeField] private SpriteRenderer opening;
        [SerializeField] private Material sigilMaterial;
        [SerializeField] private Sprite sigil;
        [SerializeField] private Material mistMaterial;
        [SerializeField] private bool reduceMotion;
        [Tooltip("Darkens the portal except where light scatters through a short arc of its rim.")]
        [SerializeField] private bool shadowedRim = true;
        [SerializeField, Min(.1f)] private float proximityRadius = 4f;

        private readonly SpriteRenderer[] runes = new SpriteRenderer[4];
        private readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[PortalTypeDefinition.MaxFogParticles];
        private readonly PortalFieldProbe probe = new PortalFieldProbe();
        private MaterialPropertyBlock block;
        private Portal portal;
        private PortalTypeDefinition style;
        private SortingGroup group;
        private Camera view;
        private PlayerController2D player;
        private SpriteRenderer[] playerSprites;
        private Light2D lamp;
        private ParticleSystem motes, haze;
        private float clock, angle, startAngle, targetAngle, turnTime, nextTurn, nextPlayerLookup, lift;
        private bool placed, locked;
        private PortalDesign appliedDesign;
        private static readonly int Phase = Shader.PropertyToID("_GateTime"), Bias = Shader.PropertyToID("_Bias");

        private void Awake()
        {
            portal = GetComponent<Portal>();
            block = new MaterialPropertyBlock();
            group = opening.transform.parent.GetComponent<SortingGroup>();
            for (int i=0;i<runes.Length;i++) runes[i] = MakeSprite("Orbiting inscription " + (i+1),sigil,4);
            motes = MakeParticles("Void motes",group.transform,1);
            haze = MakeParticles("Low mist",transform,-30);
            lamp = GetOrCreateChild<Light2D>(transform, "Gate light");
            lamp.lightType = Light2D.LightType.Point;
            lamp.shadowsEnabled = false;
        }

        // The generator can clone a portal after its effects have already been initialized.
        private static T GetOrCreateChild<T>(Transform parent, string label) where T : Component
        {
            Transform existing = parent.Find(label);
            if (existing != null) return existing.GetComponent<T>();
            var child = new GameObject(label);
            child.transform.SetParent(parent,false);
            return child.AddComponent<T>();
        }

        private SpriteRenderer MakeSprite(string label, Sprite sprite, int order)
        {
            var sr = GetOrCreateChild<SpriteRenderer>(group.transform,label);
            sr.sprite = sprite;
            sr.sharedMaterial = sigilMaterial;
            sr.sortingOrder = order;
            return sr;
        }

        private ParticleSystem MakeParticles(string label, Transform parent,int order)
        {
            var ps = GetOrCreateChild<ParticleSystem>(parent,label);
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.maxParticles = particles.Length;
            main.startSize3D = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission; emission.enabled = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mistMaterial;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sortingOrder = order;
            ps.Play(); ps.Pause();
            return ps;
        }

        private void OnEnable() { if (portal != null) SetAppearance(portal.Destination,portal.Locked); }
        private void OnDisable() { probe.Dispose(); placed = false; }

        public void SetAppearance(EncounterType type, bool isLocked)
        {
            if (block == null) return; // Configured while inactive; OnEnable reads the final destination.
            locked = isLocked;
            style = type switch { EncounterType.Hard => hard, EncounterType.Merchant => market, EncounterType.Boss => boss, _ => normal };
            appliedDesign = portalDesign;
            Sprite rift = portalDesign == PortalDesign.IllustratedRiftsC && style.riftSpriteC != null
                ? style.riftSpriteC : style.riftSprite;
            bool useRift = portalDesign != PortalDesign.ClassicOrbs && rift != null && riftMaterial != null;
            opening.sprite = useRift ? rift : classicOrb;
            opening.sharedMaterial = useRift ? riftMaterial : style.surface;
            opening.color = locked ? new Color(.52f,.52f,.6f) : Color.white;
            block.SetColor("_Primary",style.primary);
            block.SetColor("_Secondary",style.secondary);
            block.SetColor("_EdgeColor",style.rim);
            block.SetFloat("_Fracture",style.fracture);
            lamp.color = style.primary;
            lamp.pointLightOuterRadius = style.lightRadius;
            lamp.pointLightInnerRadius = style.lightRadius*.18f;
            lamp.intensity = style.lightIntensity * (locked ? .5f : 1f);
            for (int i=0;i<runes.Length;i++) { runes[i].enabled=i<style.orbitingRunes; runes[i].color=style.rim; }
            placed = false;
            if (isActiveAndEnabled) Draw(0);
        }

        private void LateUpdate()
        {
            if (style == null) return;
            if (portalDesign != appliedDesign) SetAppearance(portal.Destination,portal.Locked);
            if (view == null) view = Camera.main;
            if (view != null && view.orthographic)
            {
                Vector3 p = view.WorldToViewportPoint(transform.position);
                float margin = style.fogCap > 0 ? style.fogRadiusInWidths*2.2f : 2f;
                float my = margin/(2*view.orthographicSize), mx = my/view.aspect;
                if (p.z<0 || p.x < -mx || p.x>1+mx || p.y < -my || p.y>1+my) return;
            }
            Draw(Time.deltaTime);
        }

        private void Draw(float dt)
        {
            Vector2 center = opening.bounds.center;
            Vector2 gravity = probe.Sample(center);
            SortBehindPlayer();
            float proximity = 0f;
            if (player != null && player.isActiveAndEnabled)
            {
                float distance = Vector2.Distance(player.transform.position, center);
                proximity = Mathf.SmoothStep(1f, 0f, distance / proximityRadius);
            }
            bool still = reduceMotion || probe.Reduced;
            Vector2 local = transform.InverseTransformDirection(gravity.normalized);
            float wanted = Mathf.Atan2(local.y,local.x)*Mathf.Rad2Deg;
            if (!placed || still)
            {
                startAngle = targetAngle = angle = wanted;
                turnTime = style.reactionTime;
            }
            else if (Time.time >= nextTurn && Mathf.Abs(Mathf.DeltaAngle(targetAngle,wanted))>.5f)
            {
                startAngle = angle; targetAngle = wanted; turnTime = 0;
                nextTurn = Time.time+1f;
            }
            placed = true;
            turnTime += dt;
            angle = Mathf.LerpAngle(startAngle,targetAngle,Mathf.SmoothStep(0,1,turnTime/Mathf.Max(.01f,style.reactionTime)));
            Vector2 down = new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
            Vector2 side = new Vector2(-down.y,down.x);
            float strength = Mathf.Clamp(gravity.magnitude/9.81f,.5f,2f);
            if (!still) clock += dt * (1f + .25f * proximity);
            float breath = style.orbitingRunes > 0 && !still ? .96f + .04f * Mathf.Cos(clock * .9f) : 1f;
            lamp.intensity = style.lightIntensity * (locked ? .5f : 1f) * breath * (1f + .45f * proximity);
            float charge = Time.time >= nextTurn && !still ? probe.Charge : 0;
            lift = still ? 0 : Mathf.MoveTowards(lift,charge,dt*4);
            block.SetFloat(Phase,clock);
            block.SetFloat("_Motion",still ? 0 : 1);
            block.SetFloat("_Proximity",proximity);
            block.SetFloat("_ShadowScatter",shadowedRim ? 1f : 0f);
            block.SetVector(Bias,(Vector4)(Vector3)(down*style.gravityBias));
            opening.SetPropertyBlock(block);
            for (int i=0;i<style.orbitingRunes && i<runes.Length;i++)
            {
                float t=i*2*Mathf.PI/style.orbitingRunes+clock*.18f;
                runes[i].transform.localPosition = new Vector2(Mathf.Cos(t),Mathf.Sin(t))*1.89f;
                runes[i].transform.localRotation = Quaternion.Euler(0,0,t*Mathf.Rad2Deg-90);
            }
            DrawMotes(down,side,proximity,strength);
            DrawMist(down,side,proximity);
        }

        private void SortBehindPlayer()
        {
            if ((player == null || !player.isActiveAndEnabled) && Time.unscaledTime >= nextPlayerLookup)
            {
                nextPlayerLookup = Time.unscaledTime+1f;
                player = FindAnyObjectByType<PlayerController2D>();
                if (player != null) playerSprites = player.GetComponentsInChildren<SpriteRenderer>(true);
            }
            int order = 3;
            if (player != null && playerSprites != null)
                foreach (var sr in playerSprites)
                    if (sr != null && sr.enabled && sr.bounds.Intersects(opening.bounds)) order=Mathf.Min(order,sr.sortingOrder-1);
            group.sortingOrder = order;
        }

        private void DrawMotes(Vector2 down, Vector2 side, float proximity, float strength)
        {
            int count = Mathf.Clamp(style.moteCount,0,16);
            for (int i=0;i<count;i++)
            {
                float u = Mathf.Repeat(clock*.11f+i*.618034f,1);
                float lane = Mathf.Sin(i*27.3f)*1.2f;
                float travel = (u - .5f) * (style.smokeCount > 0 ? -2.8f : 2.8f);
                Vector2 p = side*(lane+.12f*Mathf.Sin(u*5+i))+down*(travel-.25f*lift/strength);
                Color c = Color.Lerp(style.primary,style.rim,.65f);
                c.a = Mathf.Sin(Mathf.PI*u)*(.6f+.28f*proximity);
                SetParticle(i,p,Vector3.one*(.065f+.035f*(i%3))*(1f+.4f*proximity),c,0);
            }
            motes.SetParticles(particles,count);
        }

        private void DrawMist(Vector2 down, Vector2 side, float proximity)
        {
            bool fog = style.fogLayers>0;
            int count = fog ? Mathf.Clamp(style.fogCap,0,particles.Length) : Mathf.Clamp(style.smokeCount,0,6);
            float radius = fog ? style.fogRadiusInWidths*opening.sprite.bounds.size.x*group.transform.localScale.x : 1.15f;
            for (int i=0;i<count;i++)
            {
                int layer = fog ? i % style.fogLayers : 0;
                float u=Mathf.Repeat(clock*(fog?.054f:.14f)+i*.618034f,1);
                float lane=(Mathf.Repeat(i*.75488f,1)*2-1);
                Vector2 p = down*.68f+side*(lane*radius*.68f);
                if (!fog || i%6==0) p = side*(lane*.8f)+down*(.7f-1.8f*u);
                else if (layer==0) p += down*((u-.5f)*.6f);
                else if (layer==1) p += side*((u-.5f)*radius*.45f);
                else p *= 1f-.62f*u;
                // Keep the extra boss wisps pooled around the gate itself.
                if (fog && i >= 24) p *= .45f;
                float fade = Mathf.Sin(Mathf.PI*u)*Mathf.Clamp01(1-p.magnitude/radius);
                Color c = i%5==0 ? new Color(.39f,.21f,.31f) : new Color(.47f,.44f,.56f);
                c.a = fade*style.fogAlpha*(fog ? .83f+.17f*proximity : 1f);
                float thickness = fog ? .14f : .085f;
                Vector3 size = new Vector3(radius*.47f,radius*(i%6==0?.17f:thickness),1);
                SetParticle(i,p,size,c,Mathf.Atan2(side.y,side.x)*Mathf.Rad2Deg+lane*9);
            }
            haze.SetParticles(particles,count);
        }

        private void SetParticle(int index,Vector2 position,Vector3 size,Color color,float rotation)
        {
            particles[index].position=position;
            particles[index].startSize3D=size;
            particles[index].startColor=color;
            particles[index].rotation=rotation;
            particles[index].startLifetime=particles[index].remainingLifetime=10f;
        }
    }
}
