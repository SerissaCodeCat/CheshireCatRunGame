using Godot;
using System;

/// <summary>
/// The end of a level. When a body enters its detection box, the next level in the level list is loaded.
/// </summary>
public partial class LevelTransition : Node2D
{
	/// <summary>The child area ("ActivationDetectionBox") that triggers this object.</summary>
	private Area2D detectionBox;
	/// <summary>
	/// Godot lifecycle callback. Finds the detection box and connects its body_entered signal.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		detectionBox = GetNode<Area2D>($"ActivationDetectionBox");
        detectionBox.BodyEntered += (body) => PlayerEnteredDetectionBox(body);
	}

	/// <summary>
	/// Signal handler for the detection box. Asks the viewport to load the next level in its LevelPaths list.
	/// Any body triggers it, but the detection box's collision mask decides which bodies can enter.
	/// </summary>
	/// <param name="body">The body that entered the detection box.</param>
	private void PlayerEnteredDetectionBox(Node2D body)
    {
		GD.Print("Player entered LevelTransition detection box");
        MessageManager.instance.MoveToNextLevel();
    }
}
