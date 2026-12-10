using Godot;
using System;

/// <summary>
/// A hiding spot. While the player overlaps its detection area and is crouching they count as being in stealth,
/// hides them from enemies. Overlapping several hiding spots is supported.
/// </summary>
public partial class StealthItemDefault : Node2D
{
	/// <summary>The area the player must stand in to be in stealth. Assigned in the inspector.</summary>
	[Export]
	private Area2D detectionBox;
	/// <summary>Godot lifecycle callback. Connects the detection area's body_entered and body_exited signals.</summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		detectionBox.BodyEntered += (body) => PlayerEnteredDetectionBox(body);
		detectionBox.BodyExited += (body) => PlayerLeftDetectionBox(body);
	}

	/// <summary>Signal handler. If the body is the player (a node named "Player"), adds one to their stealth area count.</summary>
	/// <param name="body">The body that entered the detection area.</param>
	private void PlayerEnteredDetectionBox(Node2D body)
	{
		if (body.Name.ToString() == "Player")
		{
			GD.Print ("Player entered Stealth zone");
			MessageManager.instance.IncreasePlayerStealthLayerCount();
		}
	}
	/// <summary>Signal handler. If the body is the player (a node named "Player"), removes one from their stealth area count.</summary>
	/// <param name="body">The body that left the detection area.</param>
	private void PlayerLeftDetectionBox(Node2D body)
    {
		if (body.Name.ToString() == "Player")
		{
			GD.Print("Player Left Stealth Zone");
			MessageManager.instance.DecreasePlayerStealthLayerCount();
		}
    }
}
