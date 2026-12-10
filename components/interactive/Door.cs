using Godot;

/// <summary>
/// A door that opens and closes when its linked <see cref="Button"/> is pressed. A closed door
/// is visible and solid; an open door is hidden and has no collision.
/// </summary>
public partial class Door : iButtonActivation
{

    /// <summary>The door's sprite. Its visibility doubles as the open/closed state: visible means closed.</summary>
    private Sprite2D doorSprite;
    /// <summary>The door's solid body. Its collision layer is cleared while the door is open.</summary>
    private StaticBody2D doorCollision;
    /// <summary>Godot lifecycle callback. Caches the door's sprite and collision body.</summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        doorSprite = GetNode<Sprite2D>($"Sprite2D");
        doorCollision = GetNode<StaticBody2D>($"StaticBody2D");

        //GD.Print("door collision is: " + doorCollision);
    }
    /// <summary>
    /// Toggles the door. Closing it shows the sprite and sets the collision layer value to 9
    /// (physics layers 1 and 4); opening it hides the sprite and clears the layer.
    /// </summary>
    /// <returns>Always true.</returns>
    /// <example>Called by the linked Button: buttonLinksTo.Activate();</example>
    public override bool Activate()
    {
        doorSprite.Visible = !doorSprite.Visible;
        if (doorSprite.Visible == true)
            doorCollision.CollisionLayer = 9;
        else
            doorCollision.CollisionLayer = 0;
        return true;
    }

    /// <summary>Reserved for reporting the door's state. Nothing calls it yet.</summary>
    /// <returns>Always 0.</returns>
    public override int feedback()
    {
        return 0;
    }
}
