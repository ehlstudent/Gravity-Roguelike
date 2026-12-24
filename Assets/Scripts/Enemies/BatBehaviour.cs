using UnityEngine;
using GravityRoguelike.Combat;   // for DamageInfo

public class BatBehaviour : Enemy
{
    EnemyChase chase;

    // Extends the Enemy setup: base sets health and rigidbody, then we cache the chase component
    protected override void Awake()
    {
        base.Awake();   // must come first: runs the Enemy setup (health, rb)
        chase = GetComponent<EnemyChase>();
        chase.enabled = false;
    }

    // Starts listening for gravity changes when the bat becomes active.
    void OnEnable()
    {
        GravityRotator.OnGravitySwitchRequested += Wake;
    }

    // Stops listening when the bat is disabled or destroyed.
    void OnDisable()
    {
        GravityRotator.OnGravitySwitchRequested -= Wake;
    }

    // Gravity event handler: just forwards to WakeUp (the parameter is required by the event signature)
    void Wake(GravityRoguelike.World.RoomGravityField field, int section, Vector2Int newGravity)
    {
        WakeUp();
    }

    // Switches the bat from hanging to chasing. Safe to call more than once
    void WakeUp()
    {
        if (chase.enabled) return;   // already awake, nothing to do
        chase.enabled = true;
    }

    // Called by Enemy.TakeDamage: a hit wakes the sleeping bat
    protected override void OnDamaged(DamageInfo info)
    {
        WakeUp();
    }

    // Passes the injected references on to the chase component.
    protected override void OnInitialized()
    {
        chase.Init(roomGrid, player);
    }

    // Bat: needs a solid cell on the "up" side (opposite of gravity) to hang from.
    public override bool CanSpawnAt(RoomGrid grid, Vector2Int cell) => 
        grid.IsSolid(cell - grid.GravityAt(cell));
}