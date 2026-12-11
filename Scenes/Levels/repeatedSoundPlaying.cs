using Godot;

/// <summary>
/// Test node for long positional sounds. Plays the "Siren" sound once at this node's position on
/// its first frame, so the panning can be checked by running past it. Not meant for real levels.
/// </summary>
public partial class repeatedSoundPlaying : Node2D
{
	/// <summary>True once the sound has been started, so it only plays once.</summary>
	public bool playing = false;

	/// <summary>Godot process callback. Starts the siren on the first frame, then does nothing.</summary>
	/// <param name="delta">Seconds since the previous frame. Not used.</param>
	/// <example>
	/// Called automatically by the Godot engine every frame.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Process(double delta)
	{
		if(!playing)
		{
			playing = true;
			SoundManager.instance.playPossitionalAudio("Siren", GlobalPosition.X, GlobalPosition.Y);
			GD.Print("Playing sound");
		}
	}
}
