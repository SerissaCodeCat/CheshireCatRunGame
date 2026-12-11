using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Autoloaded singleton that passes messages between systems that don't hold references to each
/// other: the player, enemies, buttons, camera, viewport, HUD and menus. Each registers itself
/// here in its _Ready, and other scripts call methods on <see cref="instance"/> to reach them.
/// It also handles the pause and back buttons for the menus, and keeps running while the game is paused.
/// </summary>
public partial class MessageManager : Node2D
{
    /// <summary>Which menu is open, used to decide what Escape and the controller's B button do.</summary>
    private enum MenuState
    {
        /// <summary>No menu is open and the game is being played.</summary>
        closed,
        /// <summary>The pause menu is open.</summary>
        pauseMenu,
        /// <summary>The settings menu is open, on top of the hidden pause menu.</summary>
        settingsMenu,
        /// <summary>The save / load screen is open, on top of the hidden pause menu.</summary>
        saveSlotMenu,
        /// <summary>The controls page is open, opened from the (now hidden) settings menu.</summary>
        controlsMenu,
        /// <summary>Intended for the main menu. Not used yet; there is no main menu.</summary>
        mainMenu,
    }
    /// <summary>The menu currently open.</summary>
    private MenuState currentMenuState;
    /// <summary>The single MessageManager, set in <see cref="_Ready"/> so any script can reach it.</summary>
    public static MessageManager instance { get; private set; }
    /// <summary>Enemies in the current level, by instance ID, so a bullet can stun the enemy it hit.</summary>
    private Dictionary<ulong, EnemyPatrol> enemies = new System.Collections.Generic.Dictionary<ulong, EnemyPatrol>();
    /// <summary>Buttons in the current level, by instance ID, so a bullet can press the button it hit.</summary>
    private Dictionary<ulong, Button> interactables = new System.Collections.Generic.Dictionary<ulong, Button>();
    /// <summary>The current level's player. Replaced when a new level's player registers.</summary>
    private PlayerCharacter playerMessagerLink = null;
    /// <summary>The current level's camera. Replaced when a new level's camera registers.</summary>
    private PixelPerfectCamera cameraLink = null;
    /// <summary>The viewport container that loads and displays levels.</summary>
    private SubViewportContainer viewportLink = null;
    /// <summary>The HUD, which also owns the player's health and lives.</summary>
    private UIControl UIControlLink = null;
    /// <summary>The settings menu.</summary>
    private SettingsMenu SettingsMenuLink = null;
    /// <summary>The pause menu.</summary>
    private PauseMenu pauseMenuLink = null;
    /// <summary>The save / load screen.</summary>
    private SaveSlotMenu saveSlotMenuLink = null;
    /// <summary>The controls (key binding) page.</summary>
    private ControlsMenu controlsMenuLink = null;

    /// <summary>Godot lifecycle callback. Stores the singleton and makes this node keep processing while the game is paused.</summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        instance = this; //store the singleton so any script can reach it
        this.ProcessMode = ProcessModeEnum.Always; //set the message manager to ALWAYS be active
    }
    // ---------- registration: systems add themselves here so messages can reach them ----------
    /// <summary>Registers an enemy so bullets can stun it.</summary>
    /// <param name="enemyInstance">The enemy to register.</param>
    /// <example>Called in EnemyPatrol._Ready(): MessageManager.instance.AddToEnemyDictionary(this);</example>
    public void AddToEnemyDictionary(EnemyPatrol enemyInstance)
    {
        enemies.Add(enemyInstance.GetInstanceId(), enemyInstance);
        GD.Print("added Enemy with ID of: " + enemyInstance.GetInstanceId());
    }
    /// <summary>
    /// Unregisters an enemy. Only forgets it; does not free it. Does nothing if the ID isn't registered.
    /// </summary>
    /// <param name="enemyInstanceID">The enemy's instance ID.</param>
    /// <example>Called in EnemyPatrol._ExitTree(), so entries are dropped whenever a level is unloaded or an enemy is freed.</example>
    public void RemoveFromEnemyDictionary(ulong enemyInstanceID)
    {
        if (enemies.Remove(enemyInstanceID))
        {
            GD.Print("Removed Enemy with ID of: " + enemyInstanceID);
        }
    }
    /// <summary>Registers a button so bullets can press it.</summary>
    /// <param name="buttonInstance">The button to register.</param>
    /// <example>Called in Button._Ready(): MessageManager.instance.AddToInteractableDictionary(this);</example>
    public void AddToInteractableDictionary(Button buttonInstance)
    {
        interactables.Add(buttonInstance.GetInstanceId(), buttonInstance);
        GD.Print("added Interactable with ID of: " + buttonInstance.GetInstanceId());
    }
    /// <summary>
    /// Unregisters a button. Only forgets it; does not free it. Does nothing if the ID isn't registered.
    /// </summary>
    /// <param name="buttonInstanceID">The button's instance ID.</param>
    /// <example>Called in Button._ExitTree(), so entries are dropped whenever a level is unloaded or a button is freed.</example>
    public void RemoveFromInteractableDictionary(ulong buttonInstanceID)
    {
        if (interactables.Remove(buttonInstanceID))
        {
            GD.Print("Removed interactable with ID of: " + buttonInstanceID);
        }
    }
    /// <summary>Registers the current level's camera, replacing the previous one.</summary>
    /// <param name="incomingCamera">The camera to register.</param>
    /// <example>Called in PixelPerfectCamera._Ready().</example>
    public void AddCameraToMessager(PixelPerfectCamera incomingCamera)
    {
        cameraLink = incomingCamera;
    }
    /// <summary>Registers the current level's player, replacing the previous one.</summary>
    /// <param name="player">The player to register.</param>
    /// <example>Called in PlayerCharacter._Ready().</example>
    public void AddPlayerToMessageManager(PlayerCharacter player)
    {
        if (playerMessagerLink == null)
        {
            playerMessagerLink = player;
        }
        else
        {
            playerMessagerLink = player;
        }
        GD.Print("player added to message manager with IDvalue of: " + playerMessagerLink.GetInstanceId());
    }
    /// <summary>
    /// Frees the registered player and camera immediately, before a level change. Only called by
    /// <see cref="LoadLevelWithPath"/>. Untested: the new level loads at the end of the frame, so
    /// until then anything that messages the player or camera (an enemy touching the player, the
    /// HUD) would reach a freed object and throw.
    /// </summary>
    public void FlushLevelData()
    {
        playerMessagerLink.Free();
        cameraLink.Free();
        // Enemies and interactables remove themselves from their dictionaries in _ExitTree
        // when the level is unloaded, so there is nothing to clear here.
    }
    /// <summary>Registers the viewport container that loads levels.</summary>
    /// <param name="incomingViewport">The viewport container.</param>
    /// <example>Called in SubViewportContainer._Ready().</example>
    public void AddViewportToMessager(SubViewportContainer incomingViewport)
    {
        viewportLink = incomingViewport;
    }
    /// <summary>Registers the HUD. Only the first one registered is kept.</summary>
    /// <param name="incomingUIControl">The HUD.</param>
    /// <example>Called in UIControl._Ready().</example>
    public void AddUIControlToMessageManager(UIControl incomingUIControl)
    {
        if (UIControlLink == null)
        {
            UIControlLink = incomingUIControl;
        }
    }
    /// <summary>Registers the pause menu. Only the first one registered is kept.</summary>
    /// <param name="incomingPauseMenu">The pause menu.</param>
    /// <example>Called in PauseMenu._Ready().</example>
    public void AddPauseMenuToMessageManager(PauseMenu incomingPauseMenu)
    {
        if(pauseMenuLink == null)
        {
            pauseMenuLink = incomingPauseMenu;
        }
    }
    /// <summary>Registers the settings menu. Only the first one registered is kept.</summary>
    /// <param name="incomingSettingsMenu">The settings menu.</param>
    /// <example>Called in SettingsMenu._Ready().</example>
    public void AddSettingsMenuToMessageManager(SettingsMenu incomingSettingsMenu)
    {
        if (SettingsMenuLink == null)
        {
            SettingsMenuLink = incomingSettingsMenu;
        }
    }
    /// <summary>Registers the save / load screen. Only the first one registered is kept.</summary>
    /// <param name="incomingSaveSlotMenu">The save / load screen.</param>
    /// <example>Called in SaveSlotMenu._Ready().</example>
    public void AddSaveSlotMenuToMessageManager(SaveSlotMenu incomingSaveSlotMenu)
    {
        if (saveSlotMenuLink == null)
        {
            saveSlotMenuLink = incomingSaveSlotMenu;
        }
    }
    /// <summary>Registers the controls page. Only the first one registered is kept.</summary>
    /// <param name="incomingControlsMenu">The controls page.</param>
    /// <example>Called in ControlsMenu._Ready().</example>
    public void AddControlsMenuToMessageManager(ControlsMenu incomingControlsMenu)
    {
        if (controlsMenuLink == null)
        {
            controlsMenuLink = incomingControlsMenu;
        }
    }

    // ---------- menu navigation ----------
    /// <summary>
    /// Godot input callback. Pressing the Escape action (the Escape key, or Start on a controller) opens, backs
    /// out of, or closes the menus. Godot's ui_cancel action (which adds the controller's B button) does the
    /// same but never opens them, because B is also a gameplay button. While a control is being remapped,
    /// the controls page sees every input first and consumes it, so nothing reaches here: there Escape
    /// and Start cancel the remapping, and B can be bound like any other button.
    /// </summary>
    /// <param name="event">The input event.</param>
    /// <example>
    /// Called automatically by the Godot engine for every input event.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Input(InputEvent @event)
    {
        bool backPressed = currentMenuState != MenuState.closed && @event.IsActionPressed("ui_cancel");
        if (@event.IsActionPressed("Escape") || backPressed)
        {
            MenuNavigationOnEscapeOrBack();
        }
    }

    /// <summary>
    /// Steps through the menus: with no menu open it pauses the game and opens the pause menu; in the
    /// pause menu it closes it and unpauses; in the settings menu it goes back to the pause menu; on
    /// the controls page it cancels a remapping, or goes back to the settings menu; in the save / load
    /// screen it closes the confirmation popup, or goes back to the pause menu.
    /// </summary>
    /// <example>Called by Escape, the controller's Start and B buttons, the pause menu's Resume button, and after a successful load or new game.</example>
    public void MenuNavigationOnEscapeOrBack()
    {
        if(currentMenuState == MenuState.closed)
        {
            if(pauseMenuLink != null)
            {
                GetTree().Paused = true;
                pauseMenuLink.Pause();
                currentMenuState = MenuState.pauseMenu;
                GD.Print("menu state set to PAUSE");
            }
        }
        else if(currentMenuState == MenuState.pauseMenu)
        {
            if (pauseMenuLink != null)
            {
                pauseMenuLink.Resume();
                currentMenuState = MenuState.closed;
                UnpauseOnceMenuInputHasPassed();
                GD.Print("menu state set to CLOSED");
            }
        }
        else if(currentMenuState == MenuState.settingsMenu)
        {
            if(SettingsMenuLink != null)
            {
                // goBackToPauseMenu() changes the state, through ShowPauseMenu.
                SettingsMenuLink.goBackToPauseMenu();
            }
        }
        else if(currentMenuState == MenuState.controlsMenu)
        {
            // The state is changed by ShowSettingsPage, because this may only cancel a remapping (normally the controls page handles that itself).
            controlsMenuLink?.GoBack();
        }
        else if(currentMenuState == MenuState.saveSlotMenu)
        {
            // The state is changed by ShowPauseMenu, because this may only close the confirmation popup.
            saveSlotMenuLink?.GoBack();
        }
    }
    /// <summary>
    /// Unpauses the game two physics ticks from now. The button that closed the menu can still count as
    /// "just pressed" until then, so unpausing straight away would make B also crouch the player, or A
    /// also make them jump. After a load or new game, LevelStartScript may unpause sooner than this.
    /// </summary>
    /// <example>Called by <see cref="MenuNavigationOnEscapeOrBack"/> when it closes the pause menu.</example>
    private async void UnpauseOnceMenuInputHasPassed()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        // The player may have paused again while this was waiting.
        if (currentMenuState == MenuState.closed)
        {
            GetTree().Paused = false;
        }
    }
    
    // ---------- messages to player node ----------

    /// <summary>Damages the player, knocking them away from where the damage came from. Ignored while the player is invulnerable.</summary>
    /// <param name="damageComingFrom">World position of the damage source.</param>
    /// <param name="damage">Amount of damage. Defaults to 1.</param>
    /// <example>Called by spike traps and enemies: MessageManager.instance.DamagePlayer(this.Position);</example>
    public void DamagePlayer(Godot.Vector2 damageComingFrom, int damage = 1)
    {
        playerMessagerLink.DamagePLayer(damageComingFrom.X, damageComingFrom.Y, damage);
    }
    /// <summary>Removes all of the player's health, costing them a life.</summary>
    /// <example>Called by kill zones and instant-kill enemies.</example>
    public void KillPlayer()
    {   
        UIControlLink.KillPlayer();
    }
    /// <summary>
    /// Damages the player without knock-back, by changing their health directly. Intended for
    /// environmental damage like gas, steam or heat. Nothing calls it yet.
    /// </summary>
    /// <param name="damage">Amount of damage. Defaults to 1.</param>
    public void SendPlayerNonePhysicalDamage(int damage = 1)
    {
        //skips the player body, effecting life dirrectly, and not triggering physical reactions / knockback
        UIControlLink.DecreaseCurrentHealthBy(damage);
    }
    /// <summary>Gets the player's remaining slingshot cooldown.</summary>
    /// <returns>From 0.0 (ready to fire) to 1.0 (just fired). 0.0 if no player has registered yet.</returns>
    /// <example>Read by UIControl._Ready() to draw the energy bar.</example>
    public double GetbulletTimePercentageOfPlayer()
    {
        // The HUD is ready before the first level loads, so there may be no player yet.
        return playerMessagerLink?.GetbulletTimePercentageDecimal() ?? 0.0d;
    }
    /// <summary>Reduces the player's health in the HUD, which handles losing a life.</summary>
    /// <param name="incomingDamage">Amount of damage. Defaults to 1.</param>
    /// <example>Called by PlayerCharacter.DamagePLayer().</example>
    public void DecreaseUICurrentHealthBy(int incomingDamage = 1)
    {
        UIControlLink.DecreaseCurrentHealthBy(incomingDamage);
    }
    /// <summary>Heals the player in the HUD, up to their max health. Nothing calls it yet.</summary>
    /// <param name="incomingHealing">Amount to heal. Defaults to 1.</param>
    public void IncreaseUICurrentHealthBy(int incomingHealing = 1)
    {
        UIControlLink.IncreaseCurrentHealthBy(incomingHealing);
    }
    /// <summary>
    /// Records the player's health on entering a level, so a later save stores that value.
    /// Only updates the in-memory snapshot; does not save.
    /// </summary>
    /// <example>Called by SubViewportContainer each time a level finishes loading.</example>
    public void SnapshotPlayerHealthOnLevelEntry()
    {
        UIControlLink?.SnapshotHealthOnLevelEntry();
    }
    /// <summary>Updates the HUD energy bar.</summary>
    /// <param name="incomingPercentage">Remaining slingshot cooldown, from 0.0 (ready) to 1.0 (just fired).</param>
    /// <example>Called by the player whenever the cooldown changes.</example>
    public void SendEnegyPercentageTotalToUI(double incomingPercentage)
    {
        UIControlLink.SetEnergyPercentageTo(incomingPercentage);
    }
    /// <summary>Sets where the player respawns after losing a life.</summary>
    /// <param name="incomingPosition">World position of the new spawn point.</param>
    /// <example>Called by checkpoints and the level start script.</example>
    public void SetPlayerSpawnPosition(Vector2 incomingPosition)
    {
        playerMessagerLink.SetSpawnPosition(incomingPosition);
    }
    /// <summary>Gets the player's world position, if a live player is registered.</summary>
    /// <param name="position">The player's world position, or Vector2.Zero if there is no player.</param>
    /// <returns>True if a player is registered and has not been freed.</returns>
    /// <example>Read by SoundManager._PhysicsProcess() to keep the sound listener on the player.</example>
    public bool TryGetPlayerPosition(out Vector2 position)
    {
        if (playerMessagerLink != null && IsInstanceValid(playerMessagerLink))
        {
            position = playerMessagerLink.GlobalPosition;
            return true;
        }
        position = Vector2.Zero;
        return false;
    }
    /// <summary>Sends the player back to their spawn point.</summary>
    /// <example>Called by UIControl when the player loses a life.</example>
    public void ResetPlayerToSpawnPosition()
    {
        playerMessagerLink.ResetPlayerToSpawnPosition();
    }
    /// <summary>Tells the player they have entered another stealth area.</summary>
    /// <example>Called by StealthItemDefault when the player enters it.</example>
    public void IncreasePlayerStealthLayerCount()
    {
        playerMessagerLink.IncreaseStealthLayerCount();
    }
    /// <summary>Tells the player they have left a stealth area.</summary>
    /// <example>Called by StealthItemDefault when the player leaves it.</example>
    public void DecreasePlayerStealthLayerCount()
    {
        playerMessagerLink.DecreaseStealthLayerCount();
    }
    // ---------- messages to NPCs ----------
    /// <summary>Stuns the registered enemy with this instance ID.</summary>
    /// <param name="enemyInstanceID">The enemy's instance ID. Throws if no enemy has this ID.</param>
    /// <example>Called by a bullet that hits a body whose name contains "Enemy".</example>
    public void StunEnemyWithID(ulong enemyInstanceID)
    {
        enemies[enemyInstanceID].SwitchToStunState();
    }
    // ---------- messages to interactable elements ----------
    /// <summary>Presses the registered button with this instance ID.</summary>
    /// <param name="buttonInstanceID">The button's instance ID. Throws if no button has this ID.</param>
    /// <example>Called by a bullet that hits a body whose name contains "Button".</example>
    public void ActivateInteractableWithID(ulong buttonInstanceID)
    {
        interactables[buttonInstanceID].Activate();
    }
    // ---------- messages to camera ----------

    /// <summary>Makes the camera follow the player, snapping straight to them. Prints a message if no player is registered.</summary>
    /// <example>Called by SubViewportContainer after each level loads.</example>
    public void SetPlayerAsCameraTarget()
    {
        if (playerMessagerLink != null)
            cameraLink.SetCameraTarget(playerMessagerLink);
        else
            GD.Print("No player character to link camera to!");
    }
    /// <summary>
    /// Makes the camera follow a node, snapping straight to it. Useful for showing a point of
    /// interest. With no node given, the camera follows the player.
    /// </summary>
    /// <param name="target">The node to follow, or null for the player.</param>
    /// <example>Called by the level start script: MessageManager.instance.SetCameraTarget();</example>
    public void SetCameraTarget(Node2D target = null)
    {
        if (target == null)
        {
            SetPlayerAsCameraTarget();
            GD.Print("No target to set camera to! Setting camera to player!");
        }
        else
        {
            cameraLink.SetCameraTarget(target);
        }
    }
    /// <summary>Moves the camera instantly to a world position and stops it following anything. Nothing calls it yet.</summary>
    /// <param name="incomingPosition">World position to move the camera to.</param>
    public void SetCameraPosition(Vector2 incomingPosition)
    {
        cameraLink.MoveCameraToPosition(incomingPosition);
    }
    /// <summary>Moves the camera to the player and makes it follow them.</summary>
    /// <example>Called by the level start script.</example>
    public void SetCameraStartPosition()
    {
        cameraLink.MoveCameraToPosition(playerMessagerLink.Position);
        cameraLink.SetCameraTarget(playerMessagerLink);
    }
    /// <summary>Gets the camera's position.</summary>
    /// <returns>The camera's world position.</returns>
    public Vector2 GetCameraCurrentPosition()
    {
        return cameraLink.GlobalPosition;
    }

    // ---------- shader updates ----------
    /// <summary>
    /// Passes the camera's sub-pixel remainder to the viewport shader. Nothing calls it yet; the
    /// camera calls SubViewportContainer.Instance directly.
    /// </summary>
    /// <param name="incomingPosition">The camera's sub-pixel remainder, in game pixels.</param>
    public void UpdateViewportWholePixelOnlyMovement(Vector2 incomingPosition)
    {
        viewportLink.ViewportWholePixelOnlyMovement(incomingPosition);
    }
    // ---------- opening menus ----------
    /// <summary>Opens the settings menu.</summary>
    /// <param name="returningFromControls">True when coming back from the controls page, so the Controls button gets the focus.</param>
    /// <example>Called by the pause menu's Options button, and by ControlsMenu.GoBack().</example>
    public void ShowSettingsPage(bool returningFromControls = false)
    {
        if(SettingsMenuLink != null)
        {
            SettingsMenuLink.showAndEnableMenu(returningFromControls);
            currentMenuState = MenuState.settingsMenu;
            GD.Print("menu state set to SETTINGS");
        }
    }
    /// <summary>Closes the settings menu without showing the pause menu. Nothing calls it yet.</summary>
    public void HideSettingsPage()
    {
        if(SettingsMenuLink != null)
        {
            SettingsMenuLink.hideAndDisableMenu();
            currentMenuState = MenuState.pauseMenu;
            GD.Print("menu state set to PAUSE");
        }
    }
    /// <summary>Opens the controls page. The settings menu hides itself first.</summary>
    /// <example>Called by the settings menu's Controls button.</example>
    public void ShowControlsMenu()
    {
        if(controlsMenuLink != null)
        {
            controlsMenuLink.ShowMenu();
            currentMenuState = MenuState.controlsMenu;
            GD.Print("menu state set to CONTROLS");
        }
    }
    /// <summary>Opens the save / load screen.</summary>
    /// <param name="mode">Whether clicking a slot saves to it or loads it.</param>
    /// <example>Called by the pause menu's Save and Load buttons.</example>
    public void ShowSaveSlotMenu(SaveSlotMenu.Mode mode)
    {
        if(saveSlotMenuLink != null)
        {
            saveSlotMenuLink.ShowMenu(mode);
            currentMenuState = MenuState.saveSlotMenu;
            GD.Print("menu state set to SAVE SLOTS");
        }
    }
    /// <summary>Shows the pause menu again.</summary>
    /// <example>Called when going back from the settings menu or the save / load screen, and after a successful load or new game.</example>
    public void ShowPauseMenu()
    {
        if(pauseMenuLink != null)
        {
            pauseMenuLink.ShowPauseMenu();
            currentMenuState = MenuState.pauseMenu;
            GD.Print("menu state set to PAUSE");
        }
    }
    // ---------- messages to viewport ----------
    /// <summary>
    /// Loads a level by resource path, for levels outside the level list such as level skips or secret
    /// levels. Nothing calls it yet, so it is untested. It calls <see cref="FlushLevelData"/> (see the
    /// warning there), and it does not update the current level index, so a save made in that level
    /// records the wrong level. The pause/unpause around the swap has no effect, because the swap
    /// itself is deferred to the end of the frame.
    /// </summary>
    /// <param name="levelPath">Resource path of the level scene.</param>
    public void LoadLevelWithPath(String levelPath)
    {
        //pause all physics based processes!
        GetTree().Paused = true;
        
        GD.Print("Freeing message manager lists & identifiers");
        FlushLevelData();
        GD.Print("LEVEL TO LOAD = "+levelPath);
        viewportLink.SetNextLevelPath(levelPath);
        viewportLink.LoadLevel();
        GetTree().Paused = false;
    }

    /// <summary>Loads the next level in the level list.</summary>
    /// <example>Called by LevelTransition at the end of a level.</example>
    public void MoveToNextLevel()
    {
        viewportLink.MoveToNextLevel();
    }

    /// <summary>Resizes the game view to a resolution using whole-number scaling. Nothing calls it yet; the settings menu's calls are commented out.</summary>
    /// <param name="incomingWidth">Width in screen pixels.</param>
    /// <param name="incomingHeight">Height in screen pixels.</param>
    public void SetViewportResolution(int incomingWidth = 1920, int incomingHeight = 1080)
    {
        viewportLink.SetResolution(incomingWidth, incomingHeight);
    }

    // ---------- debugging and crash handlers ----------
    /// <summary>Placeholder crash handler. Nothing calls it; it throws a NotImplementedException.</summary>
    private Exception NotImplementedException()
    {
        throw new NotImplementedException();
    }
    /// <summary>Placeholder crash handler for a missing player. Nothing calls it; it throws a NotImplementedException.</summary>
    private Exception PlayerNotFoundException()
    {
        throw new NotImplementedException();
    }
}
