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
        private readonly float influence, cooldown;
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
            cooldown = GravityRotator.Instance != null ? GravityRotator.Instance.TurnCooldown : 1f;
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
            IReadOnlyList<PlayerState> path, IReadOnlyList<bool> turns, ref int remaining)
        {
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
            float dt = Time.fixedDeltaTime;
            for (int leg = 0; leg < path.Count; leg++)
            {
                if (leg > 0)
                {
                    config = RoomGravityField.Turn(config, section, turns[leg-1]);
                    body.WakeUp();
                }
                int stable = 0;
                int wait = Mathf.Max(3, Mathf.CeilToInt(cooldown / dt) + 2);
                for (int tick = 0; ; tick++)
                {
                    if (--remaining < 0 || tick > wait + 360 || !field.Bounds.Contains(body.position)) return false;
                    int next = field.SectionAt(body.position, section);
                    Vector2 down = RoomGravityField.Axis(RoomGravityField.DirectionAt(config, next));
                    if (next != section && Vector2.Dot(previousDown, down) < -.9f)
                        body.linearVelocity -= previousDown * (Vector2.Dot(body.linearVelocity, previousDown) * field.Settings.opposingBorderDamping);
                    section = next;
                    previousDown = down;
                    float angle = Vector2.SignedAngle(Vector2.down, down);
                    if (Mathf.Abs(Mathf.DeltaAngle(body.rotation, angle)) > .01f)
                    {
                        body.rotation = angle;
                        body.transform.rotation = Quaternion.Euler(0,0,angle);
                        if (movement.ResolvesTurns) PlayerController2D.ResolveWallOverlap(body, box, ground, overlaps);
                    }
                    float strength = field.Strength(body.position);
                    float ratio = strength / field.Settings.minStrength;
                    float upSpeed = Vector2.Dot(body.linearVelocity, -down);
                    if (upSpeed < 0) upSpeed = movement.FallingVelocity(upSpeed, strength * influence,
                        1 + (ratio - 1) * field.Settings.terminalSpeedFactor, dt);
                    body.linearVelocity = -down * upSpeed;
                    body.AddForce(down * (strength * influence * body.mass));
                    Vector2 before = body.position;
                    if (!physics.Simulate(dt)) return false;
                    if (leg == path.Count-1 && box.Distance(target).isOverlapped) return true;
                    stable = (body.position-before).sqrMagnitude < 0.0000001f && body.linearVelocity.sqrMagnitude < .0001f ? stable+1 : 0;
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
