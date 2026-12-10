// based on : https://www.youtube.com/watch?v=bdsHf08QmZ4

using Godot;
using System.Collections.Generic;

/// <summary>
/// Plays one sound effect with several overlapping copies, so the same sound can play again
/// before the previous one finishes. Needs a single AudioStreamPlayer2D as its first child,
/// which is duplicated on ready. Marked [Tool] so the editor shows a warning when that child is missing.
/// </summary>
[Tool]
public partial class AudioQueue2D : Node
{
	/// <summary>
	/// How many copies of the sound can play at once. <see cref="_Ready"/> adds this many duplicates
	/// alongside the original, but <see cref="playAtLocation"/> only cycles through the first
	/// this-many players, so the last one is never used.
	/// </summary>
	[Export]
	public int maxNumberOfConcurrentSounds { get; set; } = 1;
	/// <summary>Scales the distance between the sound and the camera, making sounds seem further away (and quieter) than they are.</summary>
	[Export]
	public int percievedDistanceMultiplier = 5;
	/// <summary>Not used by the code yet.</summary>
	[Export]
	public int volume = 100;
	
	/// <summary>Index of the player that the next sound will use.</summary>
	private int _nextToPlay = 0;
	/// <summary>The original AudioStreamPlayer2D child followed by its duplicates.</summary>
	private List<AudioStreamPlayer2D> _audioStreamPlayers = new List<AudioStreamPlayer2D>();

	/// <summary>
	/// Godot lifecycle callback. If the first child is an AudioStreamPlayer2D, adds it and
	/// <see cref="maxNumberOfConcurrentSounds"/> duplicates of it to the player list.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		if(GetChildCount() == 0)
		{
			//GD.Print("no AudioStreamPlayer2D pressent.");
			return;
		}
		var child = GetChild(0);
		if(child is AudioStreamPlayer2D audioStream)
		{
			_audioStreamPlayers.Add(audioStream); 
			for(int i = 0; i < maxNumberOfConcurrentSounds; i++)
			{
				AudioStreamPlayer2D duplicate = audioStream.Duplicate() as AudioStreamPlayer2D;
				AddChild(duplicate);
				_audioStreamPlayers.Add(duplicate); 
			}
		}
	}

	/// <summary>
	/// Godot editor callback. Shows a warning on the node when it has no children or its first
	/// child is not an AudioStreamPlayer2D.
	/// </summary>
	/// <returns>The warnings to show, or the base class's warnings when the setup is valid.</returns>
	/// <example>Called automatically by the Godot editor; it is not intended to be called directly.</example>
	public override string[] _GetConfigurationWarnings()
	{
		if(GetChildCount() == 0)
		{
			return new string[]{"no Children found, expected 1 AudiostreamPlayer2D"};
		}
		if(GetChild(0) is not AudioStreamPlayer2D)
		{
			return new string[]{"first child must be a AudioStreamPlayer2D"};
		}
		return base._GetConfigurationWarnings();
	}

	/// <summary>
	/// Plays the sound on the next player in the queue, unless that player is still busy (that sound
	/// is then skipped). The player is moved to the absolute X and Y distance between the sound and the
	/// camera, multiplied by <see cref="percievedDistanceMultiplier"/>. That position is measured from
	/// the world origin rather than the camera, and loses which side the sound was on, so the panning
	/// and loudness heard don't reliably match where the sound happened.
	/// </summary>
	/// <param name="x">World X position of the sound.</param>
	/// <param name="y">World Y position of the sound.</param>
	/// <example>Called by SoundPool2d.playAtLocation(x, y).</example>
	public void playAtLocation(float x, float y)
	{
		if(!_audioStreamPlayers[_nextToPlay].Playing)
		{
			var cameraWorldPos = new Vector2(MessageManager.instance.GetCameraCurrentPosition().X, MessageManager.instance.GetCameraCurrentPosition().Y);
			
			var tmp = new Vector2(
                x > cameraWorldPos.X ? x - cameraWorldPos.X : cameraWorldPos.X - x,
                y > cameraWorldPos.Y ? y - cameraWorldPos.Y : cameraWorldPos.Y - y);
            _audioStreamPlayers[_nextToPlay].GlobalPosition = tmp * percievedDistanceMultiplier;
            _audioStreamPlayers[_nextToPlay].Play();

		}
		_nextToPlay++;
		if(_nextToPlay == maxNumberOfConcurrentSounds)
		{
			_nextToPlay = 0;
		}
	}
}
