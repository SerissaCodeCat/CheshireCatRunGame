using Godot;
using System.Collections.Generic;

/// <summary>
/// A group of variations of the same sound effect (one <see cref="AudioQueue2D"/> child per
/// variation). Each play picks one at random, avoiding the one played last time, so repeated
/// sounds don't become tiring to hear.
/// </summary>
public partial class SoundPool2d : Node2D
{
	/// <summary>The AudioQueue2D children, one per sound variation.</summary>
	private List<AudioQueue2D> list = new List<AudioQueue2D>();
	/// <summary>Random number generator used to pick a variation.</summary>
	private RandomNumberGenerator rand = new RandomNumberGenerator();
	/// <summary>Index of the variation played last time, or -1 before anything has played.</summary>
	private int previousIndex = -1;
	/// <summary>Godot lifecycle callback. Collects every AudioQueue2D child into the variation list.</summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		foreach(var child in GetChildren())
		{
			if(child is AudioQueue2D audioQueue)
			list.Add(audioQueue);
		}
	}

	/// <summary>
	/// Plays a random variation at the given position, re-rolling while it matches the one played
	/// last time. If that takes 5 rolls, the first variation is played instead, even if the 5th roll
	/// was different (or the first variation was also played last time).
	/// </summary>
	/// <param name="x">World X position of the sound.</param>
	/// <param name="y">World Y position of the sound.</param>
	/// <example>Called by SoundManager.playPossitionalAudio("bulletImpact", x, y).</example>
	public void playAtLocation(float x, float y)
	{
		int index = 0;
		if(list.Count > 1) // if there is only 1 sound in the pool, just play that sound
		{
			int repeatGuard = 0;
			do
			{
				index = rand.RandiRange(0, list.Count-1);
				repeatGuard++;
			}while(index == previousIndex && repeatGuard < 5); //after 5 rolls, give up and play the first sound
			if(repeatGuard == 5)
			{
				index = 0;
			}
		} 
		list[index].playAtLocation(x,y);
		previousIndex = index;
	}

	/// <summary>Stops every variation in the pool and forgets which one played last.</summary>
	/// <example>Called by SoundManager.StopAllSoundEffects() when a level is unloaded.</example>
	public void StopAll()
	{
		foreach(var audioQueue in list)
		{
			audioQueue.StopAll();
		}
		previousIndex = -1;
	}
}
