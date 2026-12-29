using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.World
{
    // Certify a constructive rotation-only route in a separate Box2D world. Nothing in the live scene is stepped.
    internal sealed class SectionRouteReplay : IDisposable
    {
        private readonly Scene scene;
        private readonly PhysicsScene2D physics;
        private readonly Tilemap source;
        private readonly Rigidbody2D body;
        private readonly BoxCollider2D box, target;
        private readonly PlayerController2D movement;
        private readonly ContactFilter2D ground;
        private readonly Collider2D[] overlaps = new Collider2D[8];
        private readonly float influence, cooldown, switchDelay;
        private static int sequence;

        public SectionRouteReplay(Tilemap source, BoxCollider2D footprint)
        {
            this.source = source;
            scene = SceneManager.CreateScene("Gravity validation " + ++sequence, new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            physics = scene.GetPhysicsScene2D();
            GameObject terrain = ObjectInScene("Generated collision");
            var originalGrid = source.layoutGrid;
            var grid = terrain.AddComponent<Grid>();
            grid.cellSize = originalGrid.cellSize;
            grid.cellGap = originalGrid.cellGap;
            grid.cellLayout = originalGrid.cellLayout;
            grid.cellSwizzle = originalGrid.cellSwizzle;
            terrain.transform.SetPositionAndRotation(originalGrid.transform.position, originalGrid.transform.rotation);
            terrain.transform.localScale = originalGrid.transform.lossyScale;
            GameObject tiles = ObjectInScene("Tiles");
            tiles.layer = source.gameObject.layer;
            tiles.transform.SetParent(terrain.transform, false);
            tiles.transform.localPosition = source.transform.localPosition;
            tiles.transform.localRotation = source.transform.localRotation;
            tiles.transform.localScale = source.transform.localScale;
            var map = tiles.AddComponent<Tilemap>();
            map.tileAnchor = source.tileAnchor;
            map.orientation = source.orientation;
            map.SetTilesBlock(source.cellBounds, source.GetTilesBlock(source.cellBounds));
            var terrainCollider = tiles.AddComponent<TilemapCollider2D>();
            terrainCollider.sharedMaterial = source.GetComponent<TilemapCollider2D>().sharedMaterial;
            terrainCollider.ProcessTilemapChanges();
            movement = footprint.GetComponent<PlayerController2D>();
            var originalBody = footprint.attachedRigidbody;
            influence = footprint.TryGetComponent<GravityBody>(out var gravityBody) ? gravityBody.gravityInfluence : originalBody.gravityScale;
            cooldown = GravityRotator.Instance != null ? GravityRotator.Instance.TurnCooldown : GravityRotator.DefaultRotationCooldown;
            switchDelay = GravityRotator.Instance != null ? GravityRotator.Instance.SwitchDelay : GravityRotator.DefaultSwitchDelay;
            var probe = ObjectInScene("Player footprint");
            probe.layer = footprint.gameObject.layer;
            probe.transform.localScale = footprint.transform.lossyScale;
            body = probe.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.mass = originalBody.mass;
            body.linearDamping = originalBody.linearDamping;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            box = probe.AddComponent<BoxCollider2D>();
            box.size = footprint.size;
            box.offset = footprint.offset;
            box.edgeRadius = footprint.edgeRadius;
            box.sharedMaterial = footprint.sharedMaterial;
            movement.ConfigureCorners(box);
            target = ObjectInScene("Exit footprint").AddComponent<BoxCollider2D>();
            target.isTrigger = true;
            ground = new ContactFilter2D { useTriggers = false };
            ground.SetLayerMask(1 << tiles.layer);
        }

        private GameObject ObjectInScene(string name)
        {
            var obj = new GameObject(name);
            SceneManager.MoveGameObjectToScene(obj, scene);
            return obj;
        }

        // Wait at stable landings for the real cooldown. Reaching the target requires physical overlap.
        public bool Accept(RoomGravityField field, RoomData room, Vector2 spawn, BoxCollider2D marker,
            IReadOnlyList<PlayerState> path, IReadOnlyList<GravityTurn> turns, ref int remaining,
            List<Vector2> trace = null)
        {
            trace?.Clear();
            if (influence <= 0 || path.Count != turns.Count + 1) return false;
            field.SetEntry(spawn);
            target.transform.SetPositionAndRotation(source.GetCellCenterWorld((Vector3Int)room.LocalToWorld(path[path.Count-1].Position)),
                marker.transform.rotation);
            target.transform.localScale = marker.transform.lossyScale;
            target.size = marker.size;
            target.offset = marker.offset;
            body.simulated = false;
            body.transform.SetPositionAndRotation(spawn, Quaternion.identity);
            body.position = spawn;
            body.rotation = 0;
            body.simulated = true;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0;
            body.WakeUp();
            Physics2D.SyncTransforms();
            int config = field.Configuration, section = field.SectionAt(spawn);
            Vector2 previousDown = Vector2.down;
            var adjustment = new PlayerGravityAdjustment();
            var borderDelay = new BorderGravityDelay();
            float dt = Time.fixedDeltaTime, now = 0f;
            int gravitySection = -1;
            float deadline = float.PositiveInfinity;
            for (int leg = 0; leg < path.Count; leg++)
            {
                int requestedSection = section;
                int delayTicks = leg > 0 ? Mathf.CeilToInt(switchDelay / dt) : 0;
                int stable = 0;
                int wait = Mathf.Max(3, Mathf.CeilToInt(cooldown / dt) + 2);
                for (int tick = 0; ; tick++)
                {
                    if (--remaining < 0 || tick > delayTicks + wait + 360 || !field.Bounds.Contains(body.position)) return false;
                    if (leg > 0 && tick == delayTicks)
                    {
                        config = RoomGravityField.Turn(config, requestedSection, turns[leg-1]);
                        // Conservative witness: finish before even the first possible revert.
                        // Never extend this bound for repeated turns or the telegraph delay.
                        if (field.IsHorizon && float.IsPositiveInfinity(deadline))
                            deadline = now + field.Settings.horizonTurnDuration - 2*dt;
                        body.WakeUp();
                    }
                    if (now+dt >= deadline) return false;
                    int next = field.SectionAt(body.position, section);
                    // Same border delay as GravityBody: a crossed section's gravity takes over only after the delay.
                    int nextGravity = borderDelay.Step(config, next, field.Settings.borderGravityDelay, now);
                    now += dt;
                    Vector2 down = RoomGravityField.Axis(RoomGravityField.DirectionAt(config, nextGravity));
                    if (gravitySection >= 0 && nextGravity != gravitySection && movement.GravityAdjustmentTime <= 0f && Vector2.Dot(previousDown, down) < -.9f)
                        body.linearVelocity -= previousDown * (Vector2.Dot(body.linearVelocity, previousDown) * field.Settings.opposingBorderDamping);
                    gravitySection = nextGravity;
                    section = next;
                    previousDown = down;
                    adjustment.Step(down, movement.GravityAdjustmentTime, dt);
                    float angle = adjustment.Angle;
                    if (Mathf.Abs(Mathf.DeltaAngle(body.rotation, angle)) > .01f)
                    {
                        body.rotation = angle;
                        body.transform.rotation = Quaternion.Euler(0,0,angle);
                        if (movement.ResolvesTurns) PlayerController2D.ResolveWallOverlap(body, box, ground, overlaps);
                    }
                    float strength = field.Strength(body.position);
                    float ratio = strength / field.Settings.minStrength;
                    Vector2 up = body.transform.up, right = body.transform.right;
                    float pull = strength * influence * adjustment.Pull;
                    float upSpeed = Vector2.Dot(body.linearVelocity, up);
                    if (upSpeed < 0) upSpeed = movement.FallingVelocity(upSpeed, pull,
                        1 + (ratio - 1) * field.Settings.terminalSpeedFactor, dt);
                    float sideSpeed = adjustment.Steer(Vector2.Dot(body.linearVelocity, right), 0f);
                    body.linearVelocity = right * sideSpeed + up * upSpeed;
                    body.AddForce(down * (pull * body.mass));
                    Vector2 before = body.position;
                    if (!physics.Simulate(dt)) return false;
                    if (trace != null && (trace.Count == 0 || (body.position - trace[^1]).sqrMagnitude >= .04f))
                        trace.Add(body.position);
                    bool resting = (body.position-before).sqrMagnitude < .0000001f && body.linearVelocity.sqrMagnitude < .0001f;
                    if (tick < delayTicks)
                    {
                        // Only certify requests the player can wait out at this landing.
                        if (!resting || section != requestedSection) return false;
                        continue;
                    }
                    if (leg == path.Count-1 && box.Distance(target).isOverlapped) return true;
                    // Not settled while a crossed section's gravity is still waiting to take over.
                    stable = adjustment.Pull >= 1f && resting && !borderDelay.Waiting ? stable+1 : 0;
                    if (stable < wait) continue;
                    if ((Vector2Int)source.WorldToCell(body.position) != room.LocalToWorld(path[leg].Position) ||
                        section != field.SectionAt(source.GetCellCenterWorld((Vector3Int)room.LocalToWorld(path[leg].Position)))) return false;
                    break;
                }
            }
            return false;
        }
        public void Dispose() => SceneManager.UnloadSceneAsync(scene);
    }
}
