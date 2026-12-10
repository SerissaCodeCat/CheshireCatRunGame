using Godot;
using Godot.Collections;
/// <summary>Draws the predicted bullet path as a series of dots, stopping at the first obstacle.</summary>
public partial class TrajectoryPreview : Node2D
{
    /// <summary>Number of dots in the arc.</summary>
    [Export] public int Resolution = 30;
    /// <summary>Seconds of bullet flight between one dot and the next (rounded to whole physics ticks).</summary>
    [Export] public float TimeStep = 0.05f;
    /// <summary>Radius of each dot, in pixels.</summary>
    [Export] public float DotRadius = 2.0f;
    /// <summary>Colour of the dots. They fade out toward the end of the arc.</summary>
    [Export] public Color DotColor = new(1, 1, 1, 0.9f);
    /// <summary>Physics layers that stop the arc (walls, floors, etc.).</summary>
    [Export(PropertyHint.Layers2DPhysics)] public uint ObstacleCollisionMask = 1;
    /// <summary>World positions of the dots, recalculated by <see cref="UpdateArc"/>.</summary>
    private Vector2[] dotPositions = [];
    /// <summary>How many dots to draw; fewer than <see cref="Resolution"/> when the arc ends at an obstacle.</summary>
    private int visibleDotCount = 0;
    /// <summary>
    /// Godot lifecycle callback. Detaches the preview from its parent's transform so it draws in
    /// world space, and draws it above most other things.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        // Draw in global coordinates so the dots don't move with the player's
        // parent transform. ToLocal() is used in _Draw to convert back.
        TopLevel = true;
        ZIndex = 10;
    }

    /// <summary>Fraction of speed kept after a bounce. Overwritten on every <see cref="UpdateArc"/> call by its incomingBounceDamping argument.</summary>
    private float BounceDamping = 0.4f;
    /// <summary>When showing the arc after a bounce, the arc ends at this impact.</summary>
    private const int MaxImpactsWhenShowingAfterBounce = 2;
    /// <summary>Distance, in pixels, the arc is pushed off a surface after a bounce so the next ray doesn't start inside it.</summary>
    private const float SurfaceSeparationDistance = 0.5f;

    /// <summary>
    /// Recalculates the arc from a start point, launch velocity, and gravity, stepping one physics
    /// tick at a time in the same order as Bullet (gravity, then movement) and casting a ray each
    /// step. Rolling friction on the floor is not simulated. Requests a redraw when done.
    /// </summary>
    /// <param name="startGlobal">Where the bullet is launched from, in global coordinates.</param>
    /// <param name="launchVelocity">Initial velocity of the bullet.</param>
    /// <param name="gravity">Downward acceleration, in pixels per second squared.</param>
    /// <param name="incomingBounceDamping">The amount that the momentum is lost on a bounce. 1.0f carry ALL momentum on a bounce, 0.0f stop dead.</param>
    /// <param name="showAfterBounce">If true, the arc continues through the first bounce and ends at the second impact; if false, it ends at the first impact.</param>
    /// <example>
    /// From PlayerCharacter.UpdateTrajectory():
    /// <code>trajectory.UpdateArc(spawn, launchVelocity, gravity);</code>
    /// </example>
    public void UpdateArc(
        Vector2 startGlobal,
        Vector2 launchVelocity,
        float gravity,
        float incomingBounceDamping = 0.4f,
        bool showAfterBounce = true)
    {
        if (dotPositions.Length != Resolution)
            dotPositions = new Vector2[Resolution];
        float secondsPerPhysicsTick = 1.0f / Engine.PhysicsTicksPerSecond;
        int physicsTicksPerDot = Mathf.Max(1, Mathf.RoundToInt(TimeStep / secondsPerPhysicsTick));
        int totalPhysicsTicks = Resolution * physicsTicksPerDot;
        int maxImpacts = showAfterBounce ? MaxImpactsWhenShowingAfterBounce : 1;
        int impactCount = 0;
        PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;
        Vector2 currentPosition = startGlobal;
        Vector2 currentVelocity = launchVelocity;
        visibleDotCount = Resolution;
        BounceDamping = incomingBounceDamping;
        for (int tick = 0; tick < totalPhysicsTicks; tick++)
        {
            int dotIndex = tick / physicsTicksPerDot;
            // Record a dot at the start of each dot interval.
            if (tick % physicsTicksPerDot == 0)
                dotPositions[dotIndex] = currentPosition;
            // Same order as Bullet._PhysicsProcess: gravity first, then movement.
            currentVelocity.Y += gravity * secondsPerPhysicsTick;
            Vector2 nextPosition = currentPosition + currentVelocity * secondsPerPhysicsTick;
            PhysicsRayQueryParameters2D query =
                PhysicsRayQueryParameters2D.Create(currentPosition, nextPosition, ObstacleCollisionMask);
            Dictionary hit = spaceState.IntersectRay(query);
            if (hit.Count == 0)
            {
                currentPosition = nextPosition;
                continue;
            }
            impactCount++;
            Vector2 impactPoint = (Vector2)hit["position"];
            Vector2 impactNormal = (Vector2)hit["normal"];
            // Final impact for this arc: end the dots here.
            if (impactCount >= maxImpacts)
            {
                visibleDotCount = dotIndex + 1;
                QueueRedraw();
                return;
            }
            // Bounce: reflect the velocity and continue from the impact point.
            currentVelocity = currentVelocity.Bounce(impactNormal) * BounceDamping;
            currentPosition = impactPoint + impactNormal * SurfaceSeparationDistance;
        }
        QueueRedraw();
    }

    /// <summary>Godot draw callback. Draws the visible dots, fading them out toward the end of the arc.</summary>
    /// <example>Called by the engine after <see cref="UpdateArc"/> requests a redraw; it is not intended to be called directly.</example>
    public override void _Draw()
    {
        for (int dotIndex = 0; dotIndex < visibleDotCount; dotIndex++)
        {
            // Fade the dots out toward the end of the arc.
            float fade = 1.0f - (float)dotIndex / visibleDotCount;
            Color color = new(DotColor.R, DotColor.G, DotColor.B, DotColor.A * fade);
            DrawCircle(ToLocal(dotPositions[dotIndex]), DotRadius, color);
        }
    }
}