using Godot;
/// <summary>
/// Top-level controller for the player avatar. Owns a small state machine and runs the
/// matching movement physics each frame, plus shooting and stealth visibility.
/// </summary>
public partial class PlayerCharacter : CharacterBody2D
{
    /// <summary>
    /// Every discrete behaviour the player can be in. The current value selects which
    /// physics routine runs inside <see cref="_PhysicsProcess"/>.
    /// </summary>
    public enum PlayerStates
    {
        /// <summary>Standing or walking on the floor.</summary>
        grounded,
        /// <summary>Jumping or falling.</summary>
        airborn,
        /// <summary>Holding onto or sliding down a wall.</summary>
        clinging,
        /// <summary>Mid teleport dash.</summary>
        teleporting,
        /// <summary>Crouched: slower, shorter, and hidden when inside a stealth area.</summary>
        crouching,
        /// <summary>Knocked back after a hit, with no player control until recovery ends.</summary>
        damaged
    }
    /// <summary>The player's current state machine value. Other systems may read this to react to what the player is doing.</summary>
    public PlayerStates PlayerState = PlayerStates.grounded;
    // ---------- scene / resource references ----------
    /// <summary>Scene instantiated whenever the player fires. Loaded in <see cref="_Ready"/>.</summary>
    public PackedScene Bullet { get; set; }
    /// <summary>Sprite modulate used while hidden in stealth and for the "off" frames of the damage flash.</summary>
    private readonly Godot.Color semiTransparent = new(1, 1, 1, 0.5f);
    /// <summary>Sprite modulate used when the player is fully visible.</summary>
    private readonly Godot.Color solid = new(1, 1, 1, 1f);
    /// <summary>Velocity built up by the current state's physics routine and applied at the end of the physics tick.</summary>
    private Godot.Vector2 finalVelocity;
    /// <summary>The movement input vector read this physics tick (left/right/up/down).</summary>
    private Godot.Vector2 direction;
    /// <summary>The player's animated sprite; also used for facing direction (FlipH) and transparency.</summary>
    private AnimatedSprite2D sprite_2d;
    /// <summary>Pivot node that is rotated to aim. Faces 0 degrees when the player faces right and 180 degrees when facing left.</summary>
    private Node2D aimingLynchpin;
    /// <summary>Child of <see cref="aimingLynchpin"/> marking the aim direction; bullets spawn halfway between the two and travel toward it.</summary>
    private Node2D aimingDirrection;
    /// <summary>Dotted arc showing where a bullet will travel while the fire button is held.</summary>
    private TrajectoryPreview trajectory;
    /// <summary>Direction of the aim sweep: true while the aim is moving upward, false while moving back down.</summary>
    private bool aimingRise = true;
    /// <summary>Collision shape used while standing, airborne, clinging, or dashing.</summary>
    private CollisionShape2D StandingCollision;
    /// <summary>Shorter collision shape used while crouching.</summary>
    private CollisionShape2D CrouchingCollision;
    /// <summary>Checks for a ceiling above the crouching player so they only stand up when there is headroom.</summary>
    private ShapeCast2D ShapeCastCeilingCheck;
    /// <summary>Checks that the wall being clung to is still there; it is pointed at the wall's side in <see cref="DetermineDirrectionOfWall"/>.</summary>
    private ShapeCast2D ShapeCastWallCheck;
    /// <summary>How many stealth areas the player currently overlaps. The player is hidden while crouching with this above zero.</summary>
    private int StealthLayerCount = 0;
    // ---------- movement tuning ----------
    /// <summary>Top horizontal speed, in pixels per second. Crouch-walking uses half of this.</summary>
    [Export] public float Speed = 450.0f;
    /// <summary>How much horizontal speed is gained per physics tick while walking on the ground.</summary>
    [Export(PropertyHint.Range, "0,5.0")] public float Acceleration = 1.0f;
    /// <summary>
    /// How much horizontal speed is lost per physics tick on the ground with no input. Also used as
    /// the steering rate in the air, and (divided by 3) as the crouch-walking acceleration.
    /// </summary>
    [Export(PropertyHint.Range, "0,20.0")] public float Deceleration = 15.0f;
    /// <summary>How much horizontal speed is lost per physics tick in the air with no input.</summary>
    [Export(PropertyHint.Range, "0,10.0")] public float AirDeceleration = 3.3f;
    /// <summary>Vertical velocity applied on a jump, in pixels per second. Negative is upward. A double jump uses 90% of this; a crouch jump uses 150%.</summary>
    [Export(PropertyHint.Range, "0,-1000.0")] public float JumpVelocity = -600.0f;
    /// <summary>Not used by the code yet; kept for future jump tuning.</summary>
    [Export(PropertyHint.Range, "0,10.0")] public float JumpAscentionTimer = 3.0f;
    /// <summary>Seconds the player hangs in place at the top of a jump before falling.</summary>
    [Export(PropertyHint.Range, "0,5.0")] public float JumpHangingTime = 1.0f;
    /// <summary>Multiplier on world gravity while airborne or crouching. Clinging and the damaged state use their own gravity.</summary>
    [Export(PropertyHint.Range, "0,5.0")] public float PlayerGravityMultiplier = 1.0f;
    /// <summary>Counts down the remaining apex hang time for the current jump.</summary>
    private float JumpHangingTimeTimer = 0.0f;
    /// <summary>Horizontal speed of the teleport dash, in pixels per second.</summary>
    [Export] private float dashSpeed = 1000.0f;
    /// <summary>How fast the aim sweeps up and down while the fire button is held, in degrees per second.</summary>
    [Export(PropertyHint.Range, "50.0,150.0")] private float aimingRotationSpeed = 120.0f;
    /// <summary>Seconds of invulnerability (and lost control) after taking a hit.</summary>
    [Export(PropertyHint.Range, "0,5.0")] private float DamageRecoveryReset = 2.0f;
    /// <summary>Horizontal knock-back speed applied when the player is hit, in pixels per second.</summary>
    private const int HorizontalDamageReboundForce = 150;
    /// <summary>Vertical knock-back speed applied when the player is hit, in pixels per second.</summary>
    private const int VerticalDamageReboundForce = 300;
    /// <summary>Default world gravity, read once from the project settings.</summary>
    public float gravity = ProjectSettings.GetSetting("physics/2d/default_gravity").AsSingle();
    // ---------- timers (seconds) ----------
    /// <summary>Coyote time: seconds the player can still jump after walking off a ledge.</summary>
    [Export(PropertyHint.Range, "0.0,1.0")] private double CyoteTime = 0.05d;
    /// <summary>Duration of the teleport dash.</summary>
    [Export(PropertyHint.Range, "0,1.0")] private double teleportTimerReset = 0.3d;
    /// <summary>Seconds the player holds still on a wall before starting to slide down it.</summary>
    [Export(PropertyHint.Range, "0,10.0")] private double clingTimerReset = 1.0d;
    /// <summary>Cooldown between shots. Also drives the energy bar in the UI.</summary>
    [Export(PropertyHint.Range, "0,10.0")] private double BulletResetTime = 2.5d;
    /// <summary>Seconds after leaving the ground before the player is allowed to cling to a wall, so jumping next to a wall doesn't grab it instantly.</summary>
    [Export(PropertyHint.Range, "0,1.0")] private double FirstClingReset = 0.5d;
    /// <summary>Launch speed of fired bullets, in pixels per second. Also used for the trajectory preview.</summary>
    [Export (PropertyHint.Range, "200.0f, 400.0f")] public float BulletSpeed = 200.0f;
    /// <summary>
    /// Fraction of a bullet's speed kept after each bounce (1.0 keeps all of it). Passed to each
    /// bullet when fired. Note: <see cref="UpdateTrajectory"/> does not pass it to the preview,
    /// which always uses its default of 0.4.
    /// </summary>
    [Export (PropertyHint.Range, "0.4f, 1.0f")] public float BulletBounceDamping = 0.4f;

    /// <summary>Counts down the remaining invulnerability after a hit.</summary>
    private double damageTimer = 0.0d;
    /// <summary>Counts down to the next toggle of the damage flash.</summary>
    private double flashTimer = 0.0d;
    /// <summary>Counts down the remaining coyote time once the player is off the floor.</summary>
    private double cyoteTimer;
    /// <summary>Counts down the remaining teleport dash time.</summary>
    private double teleportTimer;
    /// <summary>Counts down the remaining hold time before the player slides down a wall.</summary>
    private double clingTimer;
    /// <summary>Counts down the delay before a wall cling is allowed after leaving the ground.</summary>
    private double firstClingTimer;
    /// <summary>Counts down the remaining bullet cooldown. Zero means the player can fire.</summary>
    private double bulletTimer = 0.0d;
    // ---------- collision layers ----------
    /// <summary>Collision layer that enemy detection areas and hurt boxes look for. Turned off while the player is hidden in stealth, so enemies can neither spot nor touch-damage them.</summary>
    private const int PlayerStealthDetectionLayer = 9; // bit value 256
    // ---------- ability / state flags ----------
    /// <summary>True while the player can still double jump in the air.</summary>
    private bool doubleJumpAvailiable = true;
    /// <summary>True while the player can still teleport dash in the air.</summary>
    private bool teleportAvailiable = true;
    /// <summary>True when the wall being clung to is on the player's right; decides which way a wall jump goes.</summary>
    private bool wallToRight = false;
    /// <summary>False during the invulnerability window after a hit.</summary>
    private bool damagable;
    /// <summary>World position the player returns to when they lose a life. Set by the level start script and by checkpoints.</summary>
    private Vector2 spawnPosition = new(0, 0);
    /// <summary>The last energy fraction sent to the UI, so the UI is only updated when the value changes.</summary>
    private double previousPercentage;
    /// <summary>
    /// Godot lifecycle hook. Caches child node references, loads the bullet scene,
    /// and registers with the message system.
    /// </summary>
    /// <example>Invoked automatically by the engine when the node enters the tree; never call it directly.</example>
    public override void _Ready()
    {
        base._Ready();
        sprite_2d = GetNode<AnimatedSprite2D>("Sprite2D");
        StandingCollision = GetNode<CollisionShape2D>("CollisionShapeStanding");
        CrouchingCollision = GetNode<CollisionShape2D>("CollisionShapeCrouching");
        ShapeCastCeilingCheck = GetNode<ShapeCast2D>("ShapeCast2DCeilingCheck");
        ShapeCastWallCheck = GetNode<ShapeCast2D>("ShapeCast2DWallCheck");
        Bullet = GD.Load<PackedScene>("res://components/entities/player/Bullet.tscn");
        aimingLynchpin = GetNode<Node2D>("aimingLynchpin");
        aimingDirrection = GetNode<Node2D>("aimingLynchpin/aimingDirection");
        trajectory = GetNode<TrajectoryPreview>("TrajectoryPreview");
        trajectory.Visible = false;
        damagable = true;
        cyoteTimer = CyoteTime;
        teleportTimer = teleportTimerReset;
        clingTimer = clingTimerReset;
        MessageManager.instance.AddPlayerToMessageManager(this);
    }
    /// <summary>
    /// Godot lifecycle hook. Logs that this player instance has been removed from the scene tree.
    /// </summary>
    /// <example>Invoked automatically by the engine when the node leaves the tree; never call it directly.</example>
    public override void _ExitTree()
    {
        base._ExitTree();
        GD.Print("player with ID of " + GetInstanceId() + " has been removed");
    }
    /// <summary>
    /// Godot physics tick. Advances damage-recovery flashing, runs the physics routine
    /// for the current <see cref="PlayerState"/>, ticks the bullet cooldown, reports the
    /// energy percentage to the UI, and finally moves the body.
    /// </summary>
    /// <param name="delta">Seconds elapsed since the previous physics frame, supplied by the engine.</param>
    /// <example>Invoked automatically by the engine every physics frame; never call it directly.</example>
    public override void _PhysicsProcess(double delta)
    {
        finalVelocity = Velocity;
        // Damage recovery spans two states, so it runs before the state switch.
        UpdateDamageRecovery(delta);
        switch (PlayerState)
        {
            case PlayerStates.grounded:    DoGroundedPhysics(ref finalVelocity, delta);  break;
            case PlayerStates.airborn:     DoAirbornPhysics(ref finalVelocity, delta);   break;
            case PlayerStates.clinging:    DoClingingPhysics(ref finalVelocity, delta);  break;
            case PlayerStates.teleporting: DoTeleportingPhysics(delta);                  break;
            case PlayerStates.crouching:   DoCrouchingPhysics(ref finalVelocity, delta); break;
            case PlayerStates.damaged:     DoDamagedPhysics(ref finalVelocity, delta);   break;
            default:                       PlayerState = PlayerStates.grounded;          break;
        }
        Velocity = finalVelocity;
        UpdateBulletCooldown(delta);
        MoveAndSlide();
    }
    /// <summary>
    /// While the player is recovering from a hit, counts the invulnerability timer down
    /// and flashes the sprite. When it expires, control is returned and the player is put
    /// back into the grounded or airborn state.
    /// </summary>
    /// <param name="delta">Seconds elapsed since the previous physics tick.</param>
    private void UpdateDamageRecovery(double delta)
    {
        if (damagable)
            return;
        if (damageTimer <= 0.0d)
        {
            damagable = true;
            sprite_2d.Modulate = solid;
            flashTimer = 0.0d;
            PlayerState = IsOnFloor() ? PlayerStates.grounded : PlayerStates.airborn;
            return;
        }
        damageTimer -= delta;
        flashTimer -= delta;
        if (flashTimer <= 0.0d)
        {
            flashTimer = damageTimer / 8;
            FlashPlayer();
        }
    }
    /// <summary>Drains the bullet cooldown and pushes the energy percentage to the UI when it changes.</summary>
    /// <param name="delta">Seconds elapsed since the previous physics tick.</param>
    private void UpdateBulletCooldown(double delta)
    {
        bulletTimer = bulletTimer > 0.0d ? bulletTimer - delta : 0.0d;
        double percentage = GetbulletTimePercentageDecimal();
        if (percentage != previousPercentage)
        {
            previousPercentage = percentage;
            MessageManager.instance.SendEnegyPercentageTotalToUI(percentage);
        }
    }
    /// <summary>Runs one physics frame of grounded movement: walking, turning, jumping, teleporting, shooting, and crouching.</summary>
    /// <param name="incomingVelocity">The player's velocity for this tick, modified in place.</param>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoGroundedPhysics(ref Godot.Vector2 incomingVelocity, double incomingDelta)
    {
        // Refresh coyote time while on the floor, otherwise drain it. When it runs out
        // the player has walked off a ledge, so restore air abilities and fall.
        cyoteTimer = IsOnFloor() ? CyoteTime : cyoteTimer - incomingDelta;
        if (cyoteTimer <= 0.0d)
        {
            RefreshAirAbilities();
            PlayerState = PlayerStates.airborn;
            return;
        }
        direction = Input.GetVector("left", "right", "up", "down");
        if (direction != Godot.Vector2.Zero)
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, direction.X * Speed, Acceleration);
            FaceHorizontalInput(direction.X);
        }
        else
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, 0, Deceleration);
        }
        if (Input.IsActionJustPressed("jump"))
        {
            EnterAirbornState();
            RefreshAirAbilities();
            if (!Input.IsActionPressed("down"))
            {
                incomingVelocity.Y = JumpVelocity;
                PlayerState = PlayerStates.airborn;
            }
            else
            {
                // Nudge down a few pixels to drop through a one-way platform.
                Position = new Godot.Vector2(Position.X, Position.Y + 10);
            }
            cyoteTimer = 0.0d;
            return;
        }
        if (Input.IsActionJustPressed("teleport"))
        {
            teleportAvailiable = false;
            doubleJumpAvailiable = true;
            clingTimer = clingTimerReset;
            PlayerState = PlayerStates.teleporting;
            teleportTimer = teleportTimerReset;
            return;
        }
        if (Input.IsActionPressed("fire"))
        {
            if (bulletTimer <= 0.0d)
            {
                direction = Godot.Vector2.Zero;
                UpdateAimSweep(incomingDelta);
                UpdateTrajectory();
            }
        }
        else if (Input.IsActionJustReleased("fire"))
        {
            FireBullet();
        }
        else if (Input.IsActionJustPressed("crouch"))
        {
            EnterCrouchingState();
        }
        sprite_2d.Animation = incomingVelocity.X != 0.0f ? "running" : "default";
    }
    /// <summary>Runs one physics frame of crouching movement: reduced-speed walking, standing up, jumping, and teleporting.</summary>
    /// <param name="incomingVelocity">The player's velocity for this tick, modified in place.</param>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoCrouchingPhysics(ref Godot.Vector2 incomingVelocity, double incomingDelta)
    {
        incomingVelocity.Y += gravity * PlayerGravityMultiplier * (float)incomingDelta;
        // Refresh coyote time while on the floor, otherwise drain it and fall once empty.
        cyoteTimer = IsOnFloor() ? CyoteTime : cyoteTimer - incomingDelta;
        if (cyoteTimer <= 0.0d)
        {
            RefreshAirAbilities();
            RestoreStandingCollision();
            PlayerState = PlayerStates.airborn;
            return;
        }
        if (Input.IsActionJustPressed("jump"))
        {
            EnterAirbornState();
            RefreshAirAbilities();
            RestoreStandingCollision();
            PlayerState = PlayerStates.airborn;
            incomingVelocity.Y = JumpVelocity * 1.5f;
            cyoteTimer = 0.0d;
            return;
        }
        if (Input.IsActionJustPressed("teleport"))
        {
            teleportAvailiable = false;
            doubleJumpAvailiable = true;
            clingTimer = clingTimerReset;
            RestoreStandingCollision();
            PlayerState = PlayerStates.teleporting;
            teleportTimer = teleportTimerReset;
            return;
        }
        direction = Input.GetVector("left", "right", "up", "down");
        if (direction != Godot.Vector2.Zero)
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, direction.X * (Speed / 2.0f), Deceleration / 3.0f);
            sprite_2d.FlipH = direction.X < 0;
        }
        else
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, 0, Deceleration);
        }
        // Only stand back up when the crouch input is released and there is headroom.
        if (!Input.IsActionPressed("crouch") && !ShapeCastCeilingCheck.IsColliding())
        {
            EnterGroundedState();
        }
        sprite_2d.Animation = "crouching";
    }
    /// <summary>
    /// Runs one physics frame of airborne movement: gravity, apex hang, variable jump
    /// height, double jump, teleport, and wall-cling detection.
    /// </summary>
    /// <param name="incomingVelocity">The player's velocity for this tick, modified in place.</param>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoAirbornPhysics(ref Godot.Vector2 incomingVelocity, double incomingDelta)
    {
        direction = Input.GetVector("left", "right", "up", "down");
        firstClingTimer -= incomingDelta;
        if (IsOnFloor())
        {
            EnterGroundedState();
            return;
        }
        // Grab onto a wall, unless the player is holding "down" to slide past it.
        if (IsOnWall() && firstClingTimer <= 0.0d && !Input.IsActionPressed("down"))
        {
            EnterClingingState();
            return;
        }
        // While the apex-hang timer is running and the player has started falling,
        // hold them in place; otherwise apply gravity as normal.
        if (JumpHangingTimeTimer > 0.0f && incomingVelocity.Y > 0.0f)
        {
            JumpHangingTimeTimer -= (float)incomingDelta;
            incomingVelocity.Y = 0.0f;
        }
        else
        {
            incomingVelocity.Y += gravity * PlayerGravityMultiplier * (float)incomingDelta;
        }
        // Releasing jump while still rising cuts the jump short for variable height.
        if (Input.IsActionJustReleased("jump") && incomingVelocity.Y < 0.0f)
        {
            incomingVelocity.Y = 0.0f;
        }
        if (Input.IsActionJustPressed("teleport") && teleportAvailiable)
        {
            PlayerState = PlayerStates.teleporting;
            teleportAvailiable = false;
            teleportTimer = teleportTimerReset;
            return;
        }
        if (Input.IsActionJustPressed("jump") && doubleJumpAvailiable)
        {
            incomingVelocity.Y = JumpVelocity * 0.9f;
            doubleJumpAvailiable = false;
        }
        if (direction != Godot.Vector2.Zero)
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, direction.X * Speed, Deceleration);
            sprite_2d.FlipH = direction.X < 0;
        }
        else
        {
            incomingVelocity.X = Mathf.MoveToward(Velocity.X, 0, AirDeceleration);
        }
        sprite_2d.Animation = doubleJumpAvailiable ? "jumping" : "doubleJump";
    }
    /// <summary>Runs one physics frame of wall clinging: a slow slide after the grace period and a directional wall jump.</summary>
    /// <param name="incomingVelocity">The player's velocity for this tick, modified in place.</param>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoClingingPhysics(ref Godot.Vector2 incomingVelocity, double incomingDelta)
    {
        if (IsOnFloor())
        {
            EnterGroundedState();
            return;
        }
        if (!ShapeCastWallCheck.IsColliding())
        {
            EnterAirbornState();
            return;
        }
        // Hold still for the grace period, then slide at a third of normal gravity.
        if (clingTimer <= 0)
            incomingVelocity.Y += gravity / 3 * (float)incomingDelta;
        else
            clingTimer -= incomingDelta;
        if (!Input.IsActionJustPressed("jump"))
            return;
        EnterAirbornState();
        direction = Input.GetVector("left", "right", "up", "down");
        if (Input.IsActionPressed("left"))
        {
            incomingVelocity.Y = JumpVelocity;
            incomingVelocity.X = wallToRight ? -Speed : Speed / 2;
        }
        else if (Input.IsActionPressed("right"))
        {
            incomingVelocity.Y = JumpVelocity;
            incomingVelocity.X = wallToRight ? -(Speed / 2) : Speed;
        }
        // Holding "down" (or no horizontal input) just drops off the wall.
    }
    /// <summary>Runs one physics frame of the teleport dash: a fixed horizontal burst that ignores gravity until the timer expires.</summary>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoTeleportingPhysics(double incomingDelta)
    {
        // Gravity does not apply while teleporting.
        finalVelocity = new Godot.Vector2(sprite_2d.FlipH ? -dashSpeed : dashSpeed, 0.0f);
        teleportTimer -= incomingDelta;
        if (teleportTimer > 0.0d)
            return;
        finalVelocity = Godot.Vector2.Zero;
        if (IsOnFloor())
            EnterGroundedState();
        else if (IsOnWall())
            EnterClingingState();
        else
            EnterAirbornState();
    }
    /// <summary>Runs one physics frame of the damaged state: only gravity is applied; the player has no control until recovery finishes.</summary>
    /// <param name="incomingVelocity">The player's velocity for this tick, modified in place.</param>
    /// <param name="incomingDelta">Seconds elapsed since the previous physics tick.</param>
    private void DoDamagedPhysics(ref Godot.Vector2 incomingVelocity, double incomingDelta)
    {
        incomingVelocity.Y += gravity * (float)incomingDelta;
    }
    /// <summary>Resets timers and abilities for standing on the ground and enters the grounded state.</summary>
    private void EnterGroundedState()
    {
        cyoteTimer = CyoteTime;
        clingTimer = clingTimerReset;
        firstClingTimer = FirstClingReset;
        doubleJumpAvailiable = true;
        teleportAvailiable = true;
        RestoreStandingCollision();
        PlayerState = PlayerStates.grounded;
        RefreshStealth();
    }
    /// <summary>Swaps to the crouching collision shape and enters the crouching state.</summary>
    private void EnterCrouchingState()
    {
        CrouchingCollision.Disabled = false;
        StandingCollision.Disabled = true;
        PlayerState = PlayerStates.crouching;
        RefreshStealth();
    }
    /// <summary>Works out which side the wall is on, stops the player, and enters the clinging state.</summary>
    private void EnterClingingState()
    {
        DetermineDirrectionOfWall();
        finalVelocity = Godot.Vector2.Zero;
        PlayerState = PlayerStates.clinging;
        RefreshStealth();
    }
    /// <summary>Starts the apex-hang timer and enters the airborn state.</summary>
    private void EnterAirbornState()
    {
        JumpHangingTimeTimer = JumpHangingTime;
        PlayerState = PlayerStates.airborn;
        RefreshStealth();
    }
    /// <summary>Restores the abilities that become available again once the player is in the air.</summary>
    private void RefreshAirAbilities()
    {
        doubleJumpAvailiable = true;
        teleportAvailiable = true;
        clingTimer = clingTimerReset;
    }
    /// <summary>Swaps the crouching collision shape back out for the standing one.</summary>
    private void RestoreStandingCollision()
    {
        StandingCollision.Disabled = false;
        CrouchingCollision.Disabled = true;
    }
    /// <summary>
    /// Recomputes whether the player should currently be hidden (crouched inside a stealth
    /// area), updates the sprite transparency, and toggles the stealth-detection layer.
    /// </summary>
    private void RefreshStealth()
    {
        bool shouldBeHidden = PlayerState == PlayerStates.crouching && StealthLayerCount > 0;
        sprite_2d.Modulate = shouldBeHidden ? semiTransparent : solid;
        SetCollisionLayerValue(PlayerStealthDetectionLayer, !shouldBeHidden);
    }
    /// <summary>
    /// Records that the player has entered another overlapping stealth area and refreshes
    /// whether they should currently be hidden.
    /// </summary>
    /// <example>Called by StealthItemDefault when the player enters it, through MessageManager.instance.IncreasePlayerStealthLayerCount();</example>
    public void IncreaseStealthLayerCount()
    {
        StealthLayerCount++;
        RefreshStealth();
    }
    /// <summary>
    /// Records that the player has left a stealth area (never dropping below zero) and
    /// refreshes whether they should currently be hidden.
    /// </summary>
    /// <example>Called by StealthItemDefault when the player leaves it, through MessageManager.instance.DecreasePlayerStealthLayerCount();</example>
    public void DecreaseStealthLayerCount()
    {
        StealthLayerCount--;
        if (StealthLayerCount < 0)
            StealthLayerCount = 0;
        RefreshStealth();
    }
    /// <summary>
    /// Applies a hit to the player: begins the invulnerability and flash window, knocks the
    /// player away from the damage source, and asks the UI to reduce the health bar. Does
    /// nothing while the player is already invulnerable.
    /// </summary>
    /// <param name="DamageOriginX">World-space X the damage came from; selects the horizontal knock-back direction.</param>
    /// <param name="DamageOriginY">World-space Y the damage came from; selects the vertical knock-back direction (ignored while on the floor).</param>
    /// <param name="damage">How many points to subtract from the UI health bar. Defaults to 1.</param>
    /// <example>
    /// Called by spike traps and enemies through MessageManager:
    /// <code>MessageManager.instance.DamagePlayer(this.Position);</code>
    /// </example>
    public void DamagePLayer(float DamageOriginX = 0.0f, float DamageOriginY = 0.0f, int damage = 1)
    {
        if (!damagable)
            return;
        damagable = false;
        damageTimer = DamageRecoveryReset;
        PlayerState = PlayerStates.damaged;
        // Recoil to the opposite quadrant from the damage source; X +1 is right, Y -1 is up.
        int reboundX = GlobalPosition.X > DamageOriginX ? 1 : -1;
        int reboundY = GlobalPosition.Y > DamageOriginY ? 1 : -1;
        if (IsOnFloor())
            reboundY = -1;   // always bounce upward when standing on the ground
        Velocity = new Godot.Vector2(reboundX * HorizontalDamageReboundForce, reboundY * VerticalDamageReboundForce);
        MessageManager.instance.DecreaseUICurrentHealthBy(damage);
    }
    /// <summary>Toggles the sprite between fully opaque and semi-transparent for the damage-flash effect.</summary>
    private void FlashPlayer()
    {
        // Modulate.A is the alpha channel of the RGBA colour.
        sprite_2d.Modulate = sprite_2d.Modulate.A == semiTransparent.A ? solid : semiTransparent;
    }
    /// <summary>
    /// Inspects this frame's slide collisions to find a tilemap wall, records which side
    /// it is on, and aims the wall-check shape cast at that side.
    /// </summary>
    private void DetermineDirrectionOfWall()
    {
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision2D collision = GetSlideCollision(i);
            if (collision.GetCollider() is not TileMapLayer)
                continue;
            wallToRight = collision.GetNormal().X <= 0;
            // Point the wall-detection cast at whichever side the wall is on.
            ShapeCastWallCheck.TargetPosition = new Vector2(wallToRight ? 15.0f : -15.0f, 0.0f);
        }
    }
    /// <summary>
    /// Spawns a bullet between the aim pivot and aim point if the bullet cooldown has elapsed,
    /// restarts the cooldown, resets the aim to face forward, and hides the trajectory preview.
    /// </summary>
    private void FireBullet()
    {
        if (bulletTimer > 0.0d)
            return;
        Bullet shot = Bullet.Instantiate<Bullet>();
        Godot.Vector2 spawnPoint = aimingLynchpin.GlobalPosition.Lerp(aimingDirrection.GlobalPosition, 0.5f);
        Godot.Vector2 aimVector = aimingDirrection.GlobalPosition - aimingLynchpin.GlobalPosition;
        shot.Setup(spawnPoint, aimVector, BulletSpeed, BulletBounceDamping);
        Owner.AddChild(shot);
        bulletTimer = BulletResetTime;
        aimingLynchpin.RotationDegrees = sprite_2d.FlipH ? 180.0f : 0.0f;
        trajectory.Visible = false;
    }
    /// <summary>
    /// Returns the player to the stored spawn position, ends the damage timer, clears velocity,
    /// and forces the grounded state. Invulnerability is lifted on the next physics tick by
    /// <see cref="UpdateDamageRecovery"/>.
    /// </summary>
    /// <example>Called by UIControl when the player loses a life, through MessageManager.instance.ResetPlayerToSpawnPosition();</example>
    public void ResetPlayerToSpawnPosition()
    {
        GlobalPosition = spawnPosition;
        damageTimer = 0.0d; // not damaged
        PlayerState = PlayerStates.grounded;
        Velocity = Godot.Vector2.Zero;
        RefreshStealth();
    }
    /// <summary>Stores the world position the player will return to when <see cref="ResetPlayerToSpawnPosition"/> is called.</summary>
    /// <param name="incomingPosition">The world-space position to use as the new spawn point.</param>
    /// <example>Called by checkpoints and the level start script: MessageManager.instance.SetPlayerSpawnPosition(GlobalPosition);</example>
    public void SetSpawnPosition(Vector2 incomingPosition)
    {
        spawnPosition = incomingPosition;
    }
    /// <summary>Reports how much of the bullet cooldown is still remaining, as a fraction.</summary>
    /// <returns>A value from 0.0 (ready to fire) up to 1.0 (just fired). Never negative.</returns>
    /// <example>Read by UIControl on startup through MessageManager.instance.GetbulletTimePercentageOfPlayer().</example>
    public double GetbulletTimePercentageDecimal()
    {
        return bulletTimer > 0.0d ? bulletTimer / BulletResetTime : 0.0d;
    }
    /// <summary>
    /// Unless the player is holding fire, flips the sprite to match horizontal input and snaps
    /// the aim to point the same way. While aiming, facing is left unchanged.
    /// </summary>
    /// <param name="directionX">The horizontal component of the movement input; negative faces left, positive faces right.</param>
    private void FaceHorizontalInput(float directionX)
    {
        if (Input.IsActionPressed("fire"))
            return;
        sprite_2d.FlipH = directionX < 0;
        if (directionX < 0 && aimingLynchpin.RotationDegrees != 180.0f)
            aimingLynchpin.Rotate((float)Mathf.DegToRad(180.0d));
        else if (directionX > 0 && aimingLynchpin.RotationDegrees != 0.0f)
            aimingLynchpin.Rotate((float)Mathf.DegToRad(-180.0d));
    }
    /// <summary>
    /// Advances the aim's up-and-down sweep for this frame. The arc depends on
    /// whether the player faces left or right; <c>aimingRise</c> tracks the sweep direction.
    /// </summary>
    /// <param name="delta">Seconds elapsed this frame; scales how far the reticle rotates.</param>
    private void UpdateAimSweep(double delta)
    {
        float step = (float)Mathf.DegToRad(aimingRotationSpeed * delta);
        if (!sprite_2d.FlipH)
            SweepAimFacingRight(step);
        else
            SweepAimFacingLeft(step);
    }
    /// <summary>Moves the aim through its arc while the player faces right (0 degrees, level, up to -80 degrees, nearly straight up).</summary>
    /// <param name="step">Radians to rotate this frame.</param>
    private void SweepAimFacingRight(float step)
    {
        if (aimingRise)
        {
            if (aimingLynchpin.RotationDegrees >= -80.0f)
            {
                aimingLynchpin.Rotate(-step);
            }
            else
            {
                aimingLynchpin.RotationDegrees = -80.0f;
                aimingRise = !aimingRise;
            }
        }
        else
        {
            if (aimingLynchpin.RotationDegrees < 0.0f)
            {
                aimingLynchpin.Rotate(step);
            }
            else
            {
                aimingLynchpin.RotationDegrees = 0.0f;
                aimingRise = !aimingRise;
            }
        }
    }
    /// <summary>Moves the aim through its arc while the player faces left (180 degrees, level, up to 260 degrees, nearly straight up).</summary>
    /// <param name="step">Radians to rotate this frame.</param>
    private void SweepAimFacingLeft(float step)
    {
        if (aimingRise)
        {
            if (aimingLynchpin.RotationDegrees <= 260.0f)
            {
                aimingLynchpin.Rotate(step);
            }
            else
            {
                aimingLynchpin.RotationDegrees = 260.0f;
                aimingRise = !aimingRise;
            }
        }
        else
        {
            if (aimingLynchpin.RotationDegrees >= 180.0f)
            {
                aimingLynchpin.Rotate(-step);
            }
            else
            {
                aimingLynchpin.RotationDegrees = 180.0f;
                aimingRise = !aimingRise;
            }
        }
    }
    /// <summary>
    /// Computes the launch velocity the bullet will use and redraws the predicted arc. Bounce
    /// damping is not passed, so the preview uses TrajectoryPreview's default rather than
    /// <see cref="BulletBounceDamping"/>.
    /// </summary>
    private void UpdateTrajectory()
    {
        Vector2 spawn = aimingLynchpin.GlobalPosition.Lerp(aimingDirrection.GlobalPosition, 0.5f);
        Vector2 aimDir = (aimingDirrection.GlobalPosition - aimingLynchpin.GlobalPosition).Normalized();
        Vector2 launchVelocity = aimDir * BulletSpeed;
        trajectory.Visible = true;
        trajectory.UpdateArc(spawn, launchVelocity, gravity);
    }
}