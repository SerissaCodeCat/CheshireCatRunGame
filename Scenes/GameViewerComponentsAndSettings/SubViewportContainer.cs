using System;
using System.Collections.Generic;
using Godot;
/// <summary>
/// Hosts the currently loaded level inside a low-resolution <see cref="SubViewport"/>,
/// handles level swapping, integer-scaled resolution changes, and pixel-perfect rendering.
/// </summary>
public partial class SubViewportContainer : Godot.SubViewportContainer
{
    /// <summary>
    /// Globally accessible instance of the level viewport container (set in <see cref="_Ready"/>).
    /// </summary>
    public static SubViewportContainer Instance { get; private set; }
    /// <summary>
    /// The native (unscaled) resolution the game is drawn at. The integer
    /// <see cref="Godot.SubViewportContainer.StretchShrink"/> is derived from this.
    /// </summary>
    [Export]
    public Vector2I BaseResolution { get; set; } = new Vector2I(640, 360);
    /// <summary>
    /// When true, the camera's sub-pixel remainder is applied as a screen-space offset,
    /// giving smooth scrolling while all sprites stay locked to the game-pixel grid.
    /// When false, the view moves strictly in whole game pixels.
    /// </summary>
    [Export]
    public bool SmoothSubPixelScrolling { get; set; } = true;
    /// <summary>
    /// The SubViewport that renders the active level. If left empty in the editor,
    /// the first child of this container is used.
    /// </summary>
    [Export]
    public SubViewport ViewportLink { get; set; } = null;
    /// <summary>
    /// Every level in play order, set in the editor. The first entry is the starting level;
    /// <see cref="MoveToNextLevel"/> steps through the list and saves store an index into it.
    /// </summary>
    [Export]
    public Godot.Collections.Array<string> LevelPaths { get; set; } = [];
    /// <summary>Index in <see cref="LevelPaths"/> of the level currently loaded (or about to be). Saved by <see cref="Save"/>.</summary>
    private int currentLevelIndex = 0;
    /// <summary>The first entry of <see cref="LevelPaths"/>; loaded when no <see cref="NextLevelPath"/> is set.</summary>
    private string StartingLevelPath = null;
    /// <summary>
    /// Resource path of the level the next <see cref="LoadLevel"/> call will load. Cleared once that
    /// level is loaded. Set by <see cref="SetNextLevelPath"/> (for levels outside the list, such as
    /// level skips or secret levels) or <see cref="SetNextLevelPathByIndex"/>.
    /// </summary>
    public string NextLevelPath { get; set; } = null;
    /// <summary>Name of the shader uniform that receives the sub-pixel scroll offset.</summary>
    private const string SubPixelOffsetParam = "subpixel_offset";
    /// <summary>The container's ViewportWholePixelOnlyMovement shader material, or null if none is assigned.</summary>
    private ShaderMaterial pixelMaterial = null;
    /// <summary>The level scene currently loaded in the SubViewport.</summary>
    private Node currentLevel = null;
    /// <summary>
    /// Godot lifecycle callback. Registers the singleton instance, configures pixel-perfect
    /// rendering on the SubViewport, applies the edge margin, and loads the starting level.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when the node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        Instance = this;
        if (LevelPaths.Count >0 && LevelPaths[0] != null)
        {
            StartingLevelPath = LevelPaths[0];
            currentLevelIndex = 0;
        }
        else
        {
            GD.PushError("SubViewportContainer: no starting level path set");
            return;
        }
        ViewportLink ??= GetChild<SubViewport>(0);
        pixelMaterial = Material as ShaderMaterial;
        if (pixelMaterial == null)
        {
            GD.PushWarning("SubViewportContainer: no ShaderMaterial assigned; sub-pixel smoothing disabled.");
        }
        ConfigurePixelPerfectRendering();
        ApplyEdgeMargin();
        MessageManager.instance.AddViewportToMessager(Instance);
        LoadLevel();
    }
    /// <summary>
    /// Applies the camera's sub-pixel remainder to the display shader. The camera itself
    /// must already be positioned on a whole game pixel; this only shifts the final image
    /// by the leftover fraction, converted to screen pixels.
    /// </summary>
    /// <param name="subPixelRemainder">
    /// The camera's true (unrounded) position minus its rounded position, in game pixels.
    /// Each component should be in the range -0.5 to 0.5.
    /// </param>
    /// <example>
    /// Called once per frame by the active camera, after it snaps itself:
    /// <code>
    /// Vector2 snapped = truePosition.Round();
    /// GlobalPosition = snapped;
    /// SubViewportContainer.Instance.ViewportWholePixelOnlyMovement(truePosition - snapped);
    /// </code>
    /// </example>
    public void ViewportWholePixelOnlyMovement(Vector2 subPixelRemainder)
    {
        if (pixelMaterial == null)
        {
            return;
        }
        // Camera further right than drawn => world must shift further left, hence the negation.
        Vector2 screenOffset = SmoothSubPixelScrolling
            ? -subPixelRemainder * StretchShrink
            : Vector2.Zero;
        pixelMaterial.SetShaderParameter(SubPixelOffsetParam, screenOffset);
    }
    /// <summary>
    /// Sets the path of the level that will be loaded by the next call to <see cref="LoadLevel"/>.
    /// </summary>
    /// <param name="incomingPath">Resource path of the level scene, e.g. "res://Scenes/Level2.tscn".</param>
    /// <example>
    /// Intended for level skips or secret levels; currently only called by
    /// MessageManager.LoadLevelWithPath(), which nothing calls yet:
    /// <code>
    /// SubViewportContainer.Instance.SetNextLevelPath("res://Scenes/Level2.tscn");
    /// SubViewportContainer.Instance.LoadLevel();
    /// </code>
    /// </example>
    public void SetNextLevelPath(string incomingPath)
    {
        NextLevelPath = incomingPath;
        GD.Print("Setting level path to load to: " + NextLevelPath);
    }
    /// <summary>
    /// Sets the index of the level that will be loaded by the next call to <see cref="LoadLevel"/>.
    /// Also records it as the current level index. Logs an error and changes nothing if the index is out of range.
    /// </summary>
    /// <param name="incomingIndex">Position of the level in the <see cref="LevelPaths"/> list.</param>
    /// <example>
    /// Called by <see cref="MoveToNextLevel"/>, when loading a save, and when starting a new game:
    /// <code>
    /// SubViewportContainer.Instance.SetNextLevelPathByIndex(1);
    /// SubViewportContainer.Instance.LoadLevel();
    /// </code>
    /// </example>
    public void SetNextLevelPathByIndex(int incomingIndex)
    {
        if (incomingIndex >= 0 && incomingIndex < LevelPaths.Count)
        {
            NextLevelPath = LevelPaths[incomingIndex];
            currentLevelIndex = incomingIndex;
        }
        else
        {
            GD.PushError("SubViewportContainer: invalid level index");
            return;
        }
    }
    // ---------- save / load ----------
    /// <summary>Identifies this node to the <see cref="Savemanager"/> so its saved data is routed back here on load.</summary>
    public string SaveId => "level";
    /// <summary>Key the level index is stored under in the save data.</summary>
    private const string LevelIndexKey = "levelIndex";
    /// <summary>
    /// Collects the index of the level the player has reached, for the <see cref="Savemanager"/>
    /// to write to the save file.
    /// </summary>
    /// <returns>A dictionary holding this node's SaveId and the current level index.</returns>
    /// <example>Called by Savemanager.SaveGame() on every node in the persistThroughSave group.</example>
    public Godot.Collections.Dictionary<string, Variant> Save()
    {
        return new Godot.Collections.Dictionary<string, Variant>()
        {
            { "saveId", SaveId },
            { LevelIndexKey, currentLevelIndex },
        };
    }
    /// <summary>
    /// Loads the level stored in a save file. The swap is deferred like any other
    /// <see cref="LoadLevel"/> call, so it is safe to call from a button press.
    /// </summary>
    /// <param name="data">A dictionary previously produced by <see cref="Save"/>.</param>
    /// <returns>True if the saved index was valid and the level is loading; false otherwise.</returns>
    /// <example>Called by Savemanager.LoadGame() with the line saved under the "level" SaveId.</example>
    public bool Load(Godot.Collections.Dictionary<string, Variant> data)
    {
        int savedIndex = Savemanager.ReadInt(data, LevelIndexKey, -1);
        if (savedIndex < 0 || savedIndex >= LevelPaths.Count)
        {
            GD.PushWarning($"SubViewportContainer.Load: saved level index {savedIndex} is not in LevelPaths.");
            return false;
        }
        SetNextLevelPathByIndex(savedIndex);
        LoadLevel();
        return true;
    }
    /// <summary>Describes this node's saved data for the save slot list, counting levels from 1.</summary>
    /// <param name="data">A dictionary previously produced by <see cref="Save"/>.</param>
    /// <returns>Text such as "Level 2", or "Level ?" if the saved level is missing or invalid.</returns>
    /// <example>Called by Savemanager.DescribeSlot() when the save / load screen opens.</example>
    public string DescribeSave(Godot.Collections.Dictionary<string, Variant> data)
    {
        int savedIndex = Savemanager.ReadInt(data, LevelIndexKey, -1);
        return savedIndex >= 0 && savedIndex < LevelPaths.Count ? $"Level {savedIndex + 1}" : "Level ?";
    }
    /// <summary>Loads the first level in <see cref="LevelPaths"/>. The swap is deferred, like any other <see cref="LoadLevel"/> call.</summary>
    /// <example>Called by Savemanager.StartNewGame() on every node in the persistThroughSave group.</example>
    public void ResetForNewGame()
    {
        SetNextLevelPathByIndex(0);
        LoadLevel();
    }
    /// <summary>
    /// Loads the next level in <see cref="LevelPaths"/>, going back to the first level after the last one.
    /// </summary>
    /// <example>Called by LevelTransition at the end of a level, through MessageManager.instance.MoveToNextLevel();</example>
    public void MoveToNextLevel()
    {
        currentLevelIndex++;
        if (currentLevelIndex >= LevelPaths.Count)
        {
            currentLevelIndex = 0;
        }
        SetNextLevelPathByIndex(currentLevelIndex);
        LoadLevel();
    }
    /// <summary>
    /// Requests a level swap. Unloads the current level and loads <see cref="NextLevelPath"/>
    /// if set, otherwise <see cref="StartingLevelPath"/>. The swap is deferred to the end of
    /// the frame so it is safe to call from physics callbacks (e.g. a door's body_entered).
    /// </summary>
    /// <example>
    /// <code>
    /// SubViewportContainer.Instance.LoadLevel();
    /// </code>
    /// </example>
    public void LoadLevel()
    {
        Callable.From(PerformLevelSwap).CallDeferred();
    }
    /// <summary>
    /// Resizes the game to the given window resolution, choosing the largest integer scale
    /// of <see cref="BaseResolution"/> that fits, so game pixels remain perfectly square.
    /// </summary>
    /// <param name="incomingX">Target width in screen pixels.</param>
    /// <param name="incomingY">Target height in screen pixels.</param>
    /// <example>
    /// Intended for the settings menu, but currently only reachable through
    /// MessageManager.SetViewportResolution(), whose calls are commented out:
    /// <code>
    /// SubViewportContainer.Instance.SetResolution(1280, 720); // StretchShrink becomes 2
    /// </code>
    /// </example>
    public void SetResolution(int incomingX = 1920, int incomingY = 1080)
    {
        int scale = Math.Max(1, Math.Min(incomingX / BaseResolution.X, incomingY / BaseResolution.Y));
        GetParent<Control>().Size = new Vector2(incomingX, incomingY);
        StretchShrink = scale;
        ApplyEdgeMargin();
        GetTree().Root.ContentScaleSize = new Vector2I(incomingX, incomingY);
    }
    /// <summary>
    /// Stops positional sound effects, frees the old level, instantiates the new one, resets the
    /// shader offset, re-targets the camera, and snapshots the player's health on entering the
    /// level. Runs deferred via <see cref="LoadLevel"/>.
    /// </summary>
    private void PerformLevelSwap()
    {
        // Playing sounds keep the old level's coordinates, which mean nothing in the new level.
        SoundManager.instance.StopAllSoundEffects();
        if (currentLevel != null && IsInstanceValid(currentLevel))
        {
            GD.Print("Freeing current level...");
            // Remove first so the old player/camera can't be found during the same frame.
            ViewportLink.RemoveChild(currentLevel);
            currentLevel.QueueFree();
        }
        string levelToLoad = !string.IsNullOrEmpty(NextLevelPath) ? NextLevelPath : StartingLevelPath;
        NextLevelPath = null;
        PackedScene levelScene = GD.Load<PackedScene>(levelToLoad);
        if (levelScene == null)
        {
            GD.PushError("SubViewportContainer: failed to load level at " + levelToLoad);
            return;
        }
        currentLevel = levelScene.Instantiate();
        ViewportLink.AddChild(currentLevel);
        ViewportWholePixelOnlyMovement(Vector2.Zero);
        GD.Print("Level loaded successfully: " + levelToLoad);
        MessageManager.instance.SetPlayerAsCameraTarget();
        // Every level entry (first load, next level, loading a save, or a new game) records the health the
        // player arrived with; that is the health a save made on this level will store.
        MessageManager.instance.SnapshotPlayerHealthOnLevelEntry();
    }
    /// <summary>
    /// Enables whole-pixel snapping and nearest-neighbour filtering on the SubViewport
    /// and on the container that displays it.
    /// </summary>
    private void ConfigurePixelPerfectRendering()
    {
        Stretch = true;
        TextureFilter = TextureFilterEnum.Nearest;
        ViewportLink.Snap2DTransformsToPixel = true;
        ViewportLink.Snap2DVerticesToPixel = true;
        ViewportLink.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
    }
    /// <summary>
    /// Grows the container by one game pixel on every side (clipped by the parent) so that
    /// shifting the image by the sub-pixel offset never reveals an empty edge.
    /// </summary>
    private void ApplyEdgeMargin()
    {
        if (GetParent() is Control parent)
        {
            parent.ClipContents = true;
        }
        int margin = SmoothSubPixelScrolling ? StretchShrink : 0;
        SetAnchorsPreset(LayoutPreset.FullRect);
        OffsetLeft = -margin;
        OffsetTop = -margin;
        OffsetRight = margin;
        OffsetBottom = margin;
    }
}