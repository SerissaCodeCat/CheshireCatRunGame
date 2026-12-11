using Godot;
using System.Collections.Generic;

/// <summary>
/// Autoloaded singleton that owns the game's sound effects and music and the volume of each
/// audio bus (Master, Music, SoundEffects, Dialogue, Quips). Sounds are registered by name in
/// <see cref="_Ready"/> and played by name from anywhere through <see cref="instance"/>.
/// </summary>
public partial class SoundManager : Node2D
{
	/// <summary>The single SoundManager, set in <see cref="_Ready"/> so any script can reach it.</summary>
	public static SoundManager instance { get; private set; }
	/// <summary>
	/// Positional sound effect pools, by name. Pools give a variety of noises for the same event,
	/// such as different bullet impact sounds, to reduce listener fatigue.
	/// </summary>
	private Dictionary<string, SoundPool2d> SoundEffectPoolByName = new Dictionary<string, SoundPool2d>();

	/// <summary>
	/// Pools of varied dialogue quips, by name. Kept separate so quips have their own volume.
	/// Nothing is registered or played from it yet.
	/// </summary>
	private Dictionary<string, SoundPool2d> QuipsPoolByName = new Dictionary<string, SoundPool2d>();
	/// <summary>
	/// Significant dialogue lines, by name, with no random variations. Nothing is registered or
	/// played from it yet.
	/// </summary>
	private Dictionary<string, AudioStreamPlayer> DialogueByName = new Dictionary<string, AudioStreamPlayer>();
	/// <summary>Music tracks, by name.</summary>
	private Dictionary<string, AudioStreamPlayer> musicByName = new Dictionary<string, AudioStreamPlayer>();

	/// <summary>
	/// Scales every positional sound's distance from the player, making sounds seem further away
	/// (quieter, and panned harder) than they are. Godot pans fully to one side at an offset of one
	/// screen width (640), so at 5 anything more than ~128px to the side is close to fully panned.
	/// Shared by all sounds because they share one listener; use each AudioStreamPlayer2D's
	/// MaxDistance / Attenuation to make individual sounds carry further or less far.
	/// </summary>
	[Export]
	public float percievedDistanceMultiplier = 5f;
	/// <summary>
	/// The listener every positional sound is heard from. Follows the player (scaled by
	/// <see cref="percievedDistanceMultiplier"/>) each physics tick.
	/// </summary>
	private AudioListener2D soundListener;

	/// <summary>Index of the Master audio bus.</summary>
	int MasterBusIndex = AudioServer.GetBusIndex("Master");
	/// <summary>Index of the SoundEffects audio bus.</summary>
	int SoundEffectsBusIndex = AudioServer.GetBusIndex("SoundEffects");
	/// <summary>Index of the Quips audio bus.</summary>
	int QuipsBusIndex = AudioServer.GetBusIndex("Quips");
	/// <summary>Index of the Dialogue audio bus.</summary>
	int DialogueBusIndex = AudioServer.GetBusIndex("Dialogue");
	/// <summary>Index of the Music audio bus.</summary>
	int MusicBusIndex = AudioServer.GetBusIndex("Music");
	/// <summary>
	/// Godot lifecycle callback. Stores the singleton and registers each sound pool and music track
	/// by name. Add new sounds here.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		instance = this;

		// The sound players below live in the root viewport's World2D, not the level's SubViewport,
		// so they can't hear the level's listener. Instead this listener mirrors the player: it is
		// moved to the player's position each physics tick, and AudioQueue2D places each sound at
		// its level position. Both are scaled by percievedDistanceMultiplier, so the offset Godot
		// pans with is (sound - player) * multiplier, as heard from the player.
		soundListener = GetNode<AudioListener2D>("SoundListener");
		soundListener.MakeCurrent();

		//add sound effect pools here
		SoundEffectPoolByName.Add("bulletImpact", GetNode<SoundPool2d>("bulletImpactSoundPool"));
		SoundEffectPoolByName.Add("Siren", GetNode<SoundPool2d>("SirenSoundPool"));

		//add quips sound pool here
		//QuipsPoolByName.Add("exampleDialogueTitle", GetNode<SoundPool2d>("exampleCharacterEventPoolName"));

		//add significant dialogue here
		//DialogueByName.Add("exampleDialogueTitle", GetNode<AudioStreamPlayer>("exampleDialogueNodeName"));
		//add music here
		musicByName.Add("testMusic", GetNode<AudioStreamPlayer>("AudioStreamPlayerTestMusic"));
	}

	/// <summary>
	/// Godot physics callback. Moves the listener to the player's (scaled) position. Runs on the
	/// physics tick because that is when Godot recalculates 2D audio panning. With no player
	/// (mid level-load) the listener stays where it is.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine every physics tick.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _PhysicsProcess(double delta)
	{
		if(MessageManager.instance.TryGetPlayerPosition(out Vector2 playerPosition))
		{
			soundListener.GlobalPosition = playerPosition * percievedDistanceMultiplier;
		}
	}

	/// <summary>
	/// Stops every positional sound effect and quip, and returns the listener to the origin. Music
	/// and dialogue are left playing. Sounds from the old level keep that level's coordinates, which
	/// mean nothing in the next level, so this is called whenever a level is unloaded.
	/// </summary>
	/// <example>Called by SubViewportContainer.PerformLevelSwap() before the old level is freed.</example>
	public void StopAllSoundEffects()
	{
		foreach(var pool in SoundEffectPoolByName.Values)
		{
			pool.StopAll();
		}
		foreach(var pool in QuipsPoolByName.Values)
		{
			pool.StopAll();
		}
		soundListener.GlobalPosition = Vector2.Zero;
	}

	/// <summary>Plays a random variation from the named sound effect pool at a world position. Prints a warning if the name is not registered.</summary>
	/// <param name="name">The pool's registered name, e.g. "bulletImpact".</param>
	/// <param name="x">World X position of the sound, in level coordinates.</param>
	/// <param name="y">World Y position of the sound, in level coordinates.</param>
	/// <example>SoundManager.instance.playPossitionalAudio("bulletImpact", GlobalPosition.X, GlobalPosition.Y);</example>
	public void playPossitionalAudio(string name, float x, float y)
	{
		if(SoundEffectPoolByName.ContainsKey(name))
		{
			SoundEffectPoolByName[name].playAtLocation(x,y);
			//GD.Print("Playing: " + name );
		}
		else
		{
			GD.Print("WARNING: " + name + " not found in list of possitional Audio");
		}
	}
	/// <summary>Starts the named music track. Prints a warning if the name is not registered.</summary>
	/// <param name="name">The track's registered name, e.g. "testMusic".</param>
	/// <example>SoundManager.instance.playMusicByName("testMusic");</example>
	public void playMusicByName(string name)
	{
		if(musicByName.ContainsKey(name))
		{
			musicByName[name].Play();
		}
		else
		{
			GD.Print("WARNING: " + name + "Not found in list of music");
		}
	}
	/// <summary>Stops every music track that is playing. Nothing calls it yet.</summary>
	public void stopAllMusic()
	{
		foreach(var x in musicByName.Values)
		{
			if(x.Playing == true)
			x.Stop();
		}
	}
	/// <summary>Stops the named music track. Prints a warning if the name is not registered. Nothing calls it yet.</summary>
	/// <param name="name">The track's registered name.</param>
	public void stopMusicByName(string name)
	{
		if(musicByName.ContainsKey(name))
		{
			musicByName[name].Stop();
		}
		else
		{
			GD.Print("WARNING: " + name + "Not found in list of music");
		}
	}

	/// <summary>Sets the Master bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume. Converted to decibels for the audio server.</param>
	/// <example>Called by the settings menu's Master slider.</example>
	public void changeMasterVolume(double incomingValue)
	{
		AudioServer.SetBusVolumeDb(MasterBusIndex, (float)Mathf.LinearToDb(incomingValue));
		//GD.Print("Master Volume set to: " + incomingValue);
	}
	/// <summary>Gets the Master bus volume.</summary>
	/// <returns>Linear volume, where 0 is silent and 1 is full volume.</returns>
	/// <example>Read by the settings menu to set its Master slider's starting position.</example>
	public double getMasterVolume()
	{
		return AudioServer.GetBusVolumeLinear(MasterBusIndex);
	}
	/// <summary>Sets the Music bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume. Converted to decibels for the audio server.</param>
	/// <example>Called by the settings menu's Music slider.</example>
	public void changeMusicVolume(double incomingValue)
	{
		AudioServer.SetBusVolumeDb(MusicBusIndex, (float)Mathf.LinearToDb(incomingValue));
		//GD.Print("Music Volume set to: " + incomingValue);
	}
	/// <summary>Gets the Music bus volume.</summary>
	/// <returns>Linear volume, where 0 is silent and 1 is full volume.</returns>
	/// <example>Read by the settings menu to set its Music slider's starting position.</example>
	public double getMusicVolume()
	{
		return AudioServer.GetBusVolumeLinear(MusicBusIndex);
	}
	/// <summary>Sets the SoundEffects bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume. Converted to decibels for the audio server.</param>
	/// <example>Called by the settings menu's SoundEffects slider.</example>
	public void changeSoundEffectsVolume(double incomingValue)
	{
		AudioServer.SetBusVolumeDb(SoundEffectsBusIndex, (float)Mathf.LinearToDb(incomingValue));
		//GD.Print("SoundFX Volume set to: " + incomingValue);
	}
	/// <summary>Gets the SoundEffects bus volume.</summary>
	/// <returns>Linear volume, where 0 is silent and 1 is full volume.</returns>
	/// <example>Read by the settings menu to set its SoundEffects slider's starting position.</example>
	public double getSoundEffectsVolume()
	{
		return AudioServer.GetBusVolumeLinear(SoundEffectsBusIndex);
	}
	/// <summary>Sets the Dialogue bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume. Converted to decibels for the audio server.</param>
	/// <example>Called by the settings menu's Dialogue slider.</example>
	public void changeDialogueVolume(double incomingValue)
	{
		AudioServer.SetBusVolumeDb(DialogueBusIndex, (float)Mathf.LinearToDb(incomingValue));
		//GD.Print("Dialogue Volume set to: " + incomingValue);
	}
	/// <summary>Gets the Dialogue bus volume.</summary>
	/// <returns>Linear volume, where 0 is silent and 1 is full volume.</returns>
	/// <example>Read by the settings menu to set its Dialogue slider's starting position.</example>
	public double getDialogueVolume()
	{
		return AudioServer.GetBusVolumeLinear(DialogueBusIndex);
	}
	/// <summary>Sets the Quips bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume. Converted to decibels for the audio server.</param>
	/// <example>Called by the settings menu's Quips slider.</example>
	public void changeQuipsVolume(double incomingValue)
	{
		AudioServer.SetBusVolumeDb(QuipsBusIndex, (float)Mathf.LinearToDb(incomingValue));
		//GD.Print("Quips Volume set to: " + incomingValue);
	}
	/// <summary>Gets the Quips bus volume.</summary>
	/// <returns>Linear volume, where 0 is silent and 1 is full volume.</returns>
	/// <example>Read by the settings menu to set its Quips slider's starting position.</example>
	public double getQuipVolume()
	{
		return AudioServer.GetBusVolumeLinear(QuipsBusIndex);
	}

}
