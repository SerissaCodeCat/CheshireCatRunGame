using Godot;


/// <summary>
/// Placed in every level scene. When the level is ready it sets the player's spawn point,
/// places the camera on the player, starts the level music, and unpauses the game.
/// </summary>
public partial class LevelStartScript : Node
{
    /// <summary>
    /// Godot lifecycle callback. Sets the player spawn position, snaps the camera to the player
    /// and makes it follow them, plays the test music track, and unpauses the scene tree.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        MessageManager.instance.SetPlayerSpawnPosition(new Vector2(20, 190));
        MessageManager.instance.SetCameraStartPosition();
        MessageManager.instance.SetCameraTarget(); //set camera to player by default
        SoundManager.instance.playMusicByName("testMusic");
        
        //allow physics processes to begin!
        GetTree().Paused = false;
    }
}
