using Godot;

/// <summary>
/// A switch the player activates by shooting it. When hit it hides its sprite, triggers its
/// linked <see cref="iButtonActivation"/> object, and can be pressed again after a delay.
/// </summary>
public partial class Button : CharacterBody2D
{
    /// <summary>The object this button triggers, such as a <see cref="Door"/>. May be left empty.</summary>
    [Export]
    public iButtonActivation buttonLinksTo { get; set; }
    /// <summary>Seconds after being pressed before the button can be pressed again.</summary>
    [Export]
    public double reactivationDelay { get; set; } = 5.0d;
    /// <summary>The button's "unpressed" sprite; hidden while the button is waiting to reset.</summary>
    private Sprite2D buttonSprite;
    /// <summary>False while the button is waiting for <see cref="reactivationTimer"/> to run out.</summary>
    private bool canBeActivated = true;
    /// <summary>Counts down the remaining time until the button resets.</summary>
    private double reactivationTimer = 0;

    /// <summary>
    /// Godot lifecycle callback. Caches the button sprite and registers this button with
    /// <see cref="MessageManager"/> so bullets can activate it by instance ID.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        buttonSprite = GetNode<Sprite2D>($"buttonDefault");
        MessageManager.instance.AddToInteractableDictionary(this);
    }
    /// <summary>
    /// Godot lifecycle callback. Unregisters this button from <see cref="MessageManager"/> so it
    /// doesn't keep a stale entry after the level is unloaded or the button is freed.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node leaves the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _ExitTree()
    {
        base._ExitTree();
        MessageManager.instance?.RemoveFromInteractableDictionary(GetInstanceId());
    }
    /// <summary>
    /// Presses the button if it is ready: hides the sprite, starts the reset timer, and activates
    /// the linked object. Does nothing while the button is still resetting.
    /// </summary>
    /// <returns>Always true.</returns>
    /// <example>Called when a bullet hits the button, through MessageManager.instance.ActivateInteractableWithID(id);</example>
    public bool Activate()
    {
        if (canBeActivated)
        {
            buttonSprite.Visible = false;
            canBeActivated = false;
            reactivationTimer = reactivationDelay;
            if (buttonLinksTo != null)
            {
                buttonLinksTo.Activate();
            }
        }
        return true;
    }
    /// <summary>
    /// Godot lifecycle callback. While the button is resetting, counts the timer down and shows
    /// the sprite again once it runs out.
    /// </summary>
    /// <param name="delta">Seconds elapsed since the previous frame.</param>
    /// <example>
    /// Called automatically by the Godot engine every rendered frame.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Process(double delta)
    {
        base._Process(delta);
        if (!canBeActivated)
        {
            reactivationTimer -= delta;
            if (reactivationTimer <= 0.0d)
            {
                buttonSprite.Visible = true;
                canBeActivated = true;
            }
        }
    }
    /// <summary>Reserved for reporting the button's state. Nothing calls it yet.</summary>
    /// <returns>Always 0.</returns>
    public int feedback()
    {
        return 0;
    }

}
