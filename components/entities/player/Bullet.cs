using System;
using Godot;

/// <summary>
/// The slingshot shot fired by the player. It arcs under gravity, bounces off surfaces (losing
/// speed each time), stuns enemies and presses buttons it touches, comes to rest once it stops
/// moving, and removes itself after its lifespan.
/// </summary>
public partial class Bullet : CharacterBody2D
{
    /// <summary>The bullet's velocity, in pixels per second, carried between physics ticks.</summary>
    private Godot.Vector2 currentVelocity = new(0.0f, 0.0f);
    /// <summary>Position at the previous physics tick; if a collision happens and the bullet has barely moved since, it is treated as stopped.</summary>
    private Godot.Vector2 previousLocation = new(0.0f, 0.0f);
    /// <summary>Not used by the code yet. The bullet bounces until it stops or its lifespan ends.</summary>
    [Export]
    public short maxBounces = 3;
    /// <summary>Horizontal speed lost while rolling on the floor, in pixels per second per 1/60 of a second (scaled by <see cref="groundDecelerationMultiplier"/>).</summary>
    [Export]
    public float deceleration = 1.0f;
    /// <summary>Multiplier on <see cref="deceleration"/> while the bullet is on the floor.</summary>
    [Export]
    public float groundDecelerationMultiplier = 2.0f;
    /// <summary>Fraction of speed kept after each bounce (1.0 keeps all of it). Set by <see cref="Setup"/>.</summary>
    public float BounceDamping; 
    /// <summary>Default world gravity, read once from the project settings.</summary>
    private float gravity = ProjectSettings.GetSetting("physics/2d/default_gravity").AsSingle();
    /// <summary>Starting world position, set by <see cref="Setup"/> and applied in <see cref="_Ready"/>.</summary>
    private Godot.Vector2 spawn;
    /// <summary>Not used by the code yet.</summary>
    private bool goRight = true;
    /// <summary>Lifespan of the bullet in seconds. After this time it is removed from the scene.</summary>
    [Export]
    private double lifespan = 5.0d;
    /// <summary>Seconds since the bullet was set up.</summary>
    private double timeAlive;
    /// <summary>True while the bullet is moving. Once it stops, it no longer moves, collides, or activates anything.</summary>
    private bool canActivateThings = true;
    /// <summary>
    /// Intended minimum speed, in pixels per second, for a hit to play the impact sound. Not used by
    /// the code yet: the impact sound plays on every bounce.
    /// </summary>
    [Export]
    private float impactSoundSpeedThreshold = 10.0f;

    /// <summary>Godot lifecycle callback. Moves the bullet to the spawn position given to <see cref="Setup"/>.</summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        base._Ready();
        GlobalPosition = spawn;
    }

    /// <summary>
    /// Prepares a newly instantiated bullet. Call this before adding the bullet to the scene tree,
    /// because <see cref="_Ready"/> moves it to the spawn position.
    /// </summary>
    /// <param name="incomingSpawn">World position to start from.</param>
    /// <param name="incomingDirectionalVelocity">Direction to travel; only its direction is used, it is normalised.</param>
    /// <param name="incomingBulletSpeed">Launch speed in pixels per second.</param>
    /// <param name="incomingBounceDamping">Fraction of speed kept after each bounce.</param>
    /// <example>
    /// From PlayerCharacter.FireBullet():
    /// <code>
    /// Bullet shot = Bullet.Instantiate&lt;Bullet&gt;();
    /// shot.Setup(spawnPoint, aimVector, BulletSpeed, BulletBounceDamping);
    /// Owner.AddChild(shot);
    /// </code>
    /// </example>
    public void Setup(Godot.Vector2 incomingSpawn, Godot.Vector2 incomingDirectionalVelocity, float incomingBulletSpeed = 200.0f, float incomingBounceDamping = 0.4f)
    {
        spawn = incomingSpawn;
        currentVelocity = incomingDirectionalVelocity.Normalized() * incomingBulletSpeed;
        BounceDamping = incomingBounceDamping;
        timeAlive = 0.0d;
        previousLocation = spawn;
    }
    /// <summary>
    /// Godot physics callback. While moving: applies gravity and floor friction, moves, and for each
    /// collision stuns it if its name contains "Enemy" or presses it if its name contains "Button".
    /// After a collision the bullet stops if it has barely moved, otherwise it bounces off the first
    /// surface hit and plays the impact sound. The bullet is removed once its lifespan runs out.
    /// </summary>
    /// <param name="delta">Seconds elapsed since the previous physics tick.</param>
    /// <example>
    /// Called automatically by the Godot engine every physics tick.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _PhysicsProcess(double delta)
    {
        //apply gravity
        if( canActivateThings )
        {
            currentVelocity.Y += gravity * (float)delta;
        
            //calculate standard deceleration on ground
            if (IsOnFloor())
            {
                currentVelocity.X = Mathf.MoveToward(currentVelocity.X, 0, deceleration * groundDecelerationMultiplier * 60f * (float)delta);
            }

            Velocity = currentVelocity;
            MoveAndSlide();
            int tempCollisionCount = GetSlideCollisionCount();
            if (tempCollisionCount != 0)
            {
                for (int i = 0; i < tempCollisionCount; i++)
                {
                    KinematicCollision2D tmp = GetSlideCollision(i);
                    if (tmp.GetCollider() is Node2D collider)
                    {
                        string colliderName = collider.Name;
                        if (colliderName.Contains("Enemy"))
                            MessageManager.instance.StunEnemyWithID(tmp.GetColliderId());
                        else if (colliderName.Contains("Button"))
                            MessageManager.instance.ActivateInteractableWithID(tmp.GetColliderId());
                    }
                }

                if (previousLocation.DistanceTo(GlobalPosition) <= 0.2f)                
                {
                    //ball has come to a complete stop. disable further movement and collisions
                    currentVelocity = new Godot.Vector2(0.0f, 0.0f);
                    canActivateThings = false;
                }
                else
                {
                    Godot.Vector2 normal = GetSlideCollision(0).GetNormal();
                    currentVelocity = currentVelocity.Bounce(normal) * BounceDamping;
                    SoundManager.instance.playPossitionalAudio("bulletImpact", GlobalPosition.X, GlobalPosition.Y);
                }
                
            }
            previousLocation = GlobalPosition;

        }
        if ((timeAlive += delta) >= lifespan)
        {
            QueueFree();
        }

    }

}
