using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// The settings menu, opened from the pause menu: volume sliders for each audio bus, window
/// resolution, fullscreen and borderless toggles, and a Controls button that opens the
/// <see cref="ControlsMenu"/> page for remapping. All controls are disabled and the menu is made
/// invisible while it is closed. The volumes and the control bindings are saved in each save
/// slot through the <see cref="Savemanager"/>: loading a slot restores that slot's settings, and
/// launching the game restores the settings from the most recently saved slot. The display settings
/// are not part of the save slots: they are kept in a single display_settings.json, written when the
/// menu is closed after one of them changed, and applied at launch if the file exists.
/// </summary>
public partial class SettingsMenu : Control
{
	// ---------- scene references ----------
	/// <summary>Master volume slider. Assigned in the inspector.</summary>
	[Export]
	private HSlider master;
	/// <summary>Music volume slider. Assigned in the inspector.</summary>
	[Export]
	private HSlider music;
	/// <summary>Dialogue volume slider. Assigned in the inspector.</summary>
	[Export]
	private HSlider dialogue;
	/// <summary>Sound effects volume slider. Assigned in the inspector.</summary>
	[Export]
	private HSlider soundEffects;
	/// <summary>Quips volume slider. Assigned in the inspector.</summary>
	[Export]
	private HSlider quips;
	/// <summary>Window resolution picker. Assigned in the inspector.</summary>
	[Export]
	private OptionButton resolution;
	/// <summary>Returns to the pause menu. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button backButton;
	/// <summary>Fullscreen toggle. Assigned in the inspector.</summary>
	[Export]
	private Godot.CheckButton fullScreenCheckButton;
	/// <summary>Borderless window toggle. Assigned in the inspector.</summary>
	[Export]
	private Godot.CheckButton borderlessCheckButton;
	/// <summary>Plays "Transition" forwards to show the menu and backwards to hide it. Assigned in the inspector.</summary>
	[Export]
	private AnimationPlayer AnimationPlayer;
	/// <summary>Opens the controls page. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button controlsButton;
	// ---------- state ----------
	/// <summary>Intended to record which menu opened the settings, so Back returns there. Not used yet; Back always returns to the pause menu.</summary>
	private enum settingsMenuAccessedFrom
	{
		/// <summary>Opened from the pause menu.</summary>
		pause,
		/// <summary>Opened from the main menu, which doesn't exist yet.</summary>
		main,
	}
	/// <summary>False while hidden or fading out, so the menu is only made invisible after a fade out, not a fade in.</summary>
	private bool isOpen = false;
	/// <summary>Identifies this node to the <see cref="Savemanager"/> so its saved data is routed back here on load.</summary>
	public string SaveId => "settings";
	/// <summary>
	/// Each volume slider's volume when the game launched, before any save was applied. A save with a
	/// missing or invalid volume gets this instead, so a slot always loads the same volumes.
	/// </summary>
	private readonly Dictionary<HSlider, double> defaultVolumes = [];
	/// <summary>File, shared by every save slot, that the display settings are kept in.</summary>
	private const string DisplaySettingsFileName = "display_settings.json";
	/// <summary>True once a display setting has been changed, so the display settings file is written when the menu closes.</summary>
	private bool displaySettingsChanged = false;
	/// <summary>
	/// Godot lifecycle callback. Connects every control, sets the sliders and toggles to the current
	/// settings, disables everything and hides the menu, registers with <see cref="MessageManager"/>,
	/// restores the volumes and controls from the most recent save, and applies the display settings file.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		master.Editable = false;
		master.ValueChanged += changeMasterVolume;
		master.SetValueNoSignal(SoundManager.instance.getMasterVolume());
		
		music.Editable = false;
		music.ValueChanged += changeMusicVolume;
		music.SetValueNoSignal(SoundManager.instance.getMusicVolume());
		
		dialogue.Editable = false;
		dialogue.ValueChanged += changeDialogueVolume;
		dialogue.SetValueNoSignal(SoundManager.instance.getDialogueVolume());
		
		soundEffects.Editable = false;
		soundEffects.ValueChanged += changeSoundEffectsVolume;
		soundEffects.SetValueNoSignal(SoundManager.instance.getSoundEffectsVolume());
		
		quips.Editable = false;
		quips.ValueChanged += changeQuipsVolume;
		quips.SetValueNoSignal(SoundManager.instance.getQuipVolume());

		resolution.Disabled = true;
		resolution.ItemSelected += resolutionChanged;

		fullScreenCheckButton.Disabled = true;
		fullScreenCheckButton.Pressed += EnableDisableFullScreen;
		fullScreenCheckButton.SetPressedNoSignal(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen);

		borderlessCheckButton.Disabled = true;
		borderlessCheckButton.Pressed += EnableBorderlessWindow;
		borderlessCheckButton.SetPressedNoSignal (GetWindow().Borderless == true);

		foreach (HSlider slider in new HSlider[] { master, music, dialogue, soundEffects, quips })
		{
			defaultVolumes[slider] = slider.Value;
		}

		backButton.Disabled = true;
		backButton.Pressed += goBackToPauseMenu;

		controlsButton.Disabled = true;
		controlsButton.Pressed += openControlsMenu;

		// Fully hidden while closed, so the other menus' navigation can't land on its transparent controls.
		Visible = false;
		AnimationPlayer.AnimationFinished += onAnimationFinished;

		// Allow the message manager to reach this settings menu.
		MessageManager.instance.AddSettingsMenuToMessageManager(this);

		// Start with the settings the player last saved, if there is a save.
		if (Savemanager.instance.TryReadFromMostRecentSave(SaveId, out var savedSettings))
		{
			Load(savedSettings);
		}
		loadDisplaySettings();
	}

	// ---------- save / load ----------
	/// <summary>
	/// Collects the volumes and every action's keyboard and controller binding for the
	/// <see cref="Savemanager"/>. The display settings are not included.
	/// </summary>
	/// <returns>A dictionary holding this node's SaveId, the five volumes, and a "controls" dictionary of action name to its "keyboard" and "controller" bindings.</returns>
	/// <example>Called by Savemanager.SaveGame() on every node in the persistThroughSave group.</example>
	public Godot.Collections.Dictionary<string, Variant> Save()
	{
		return new Godot.Collections.Dictionary<string, Variant>()
		{
			{ "saveId", SaveId },
			{ "masterVolume", SoundManager.instance.getMasterVolume() },
			{ "musicVolume", SoundManager.instance.getMusicVolume() },
			{ "dialogueVolume", SoundManager.instance.getDialogueVolume() },
			{ "soundEffectsVolume", SoundManager.instance.getSoundEffectsVolume() },
			{ "quipsVolume", SoundManager.instance.getQuipVolume() },
			{ "controls", InputBindings.SaveControls() },
		};
	}
	/// <summary>
	/// Restores the volumes and controls from a save. Controls start from the defaults, then each
	/// saved binding replaces its default. A missing or invalid volume or binding gets its default (the
	/// launch volume, or the project's binding), and volumes outside 0 to 1 are clamped into it, so
	/// a hand-edited or corrupt save can't break the settings.
	/// </summary>
	/// <param name="data">A dictionary previously produced by <see cref="Save"/>.</param>
	/// <returns>Always true; bad values are skipped rather than rejected.</returns>
	/// <example>Called by Savemanager.LoadGame() with the line saved under the "settings" SaveId, and by <see cref="_Ready"/> at launch.</example>
	public bool Load(Godot.Collections.Dictionary<string, Variant> data)
	{
		loadVolume(master, data, "masterVolume", SoundManager.instance.changeMasterVolume);
		loadVolume(music, data, "musicVolume", SoundManager.instance.changeMusicVolume);
		loadVolume(dialogue, data, "dialogueVolume", SoundManager.instance.changeDialogueVolume);
		loadVolume(soundEffects, data, "soundEffectsVolume", SoundManager.instance.changeSoundEffectsVolume);
		loadVolume(quips, data, "quipsVolume", SoundManager.instance.changeQuipsVolume);

		// The controls page shows the new bindings next time it opens.
		InputBindings.LoadControls(data.TryGetValue("controls", out Variant controls) ? controls : default);
		return true;
	}
	/// <summary>
	/// Sets a volume slider and its audio bus to a saved volume. The volume is clamped to the slider's
	/// range (0 to 1) and rounded to its step; a missing or non-numeric volume gets the launch volume.
	/// </summary>
	/// <param name="slider">The volume slider.</param>
	/// <param name="data">The saved settings.</param>
	/// <param name="key">The key the volume is saved under.</param>
	/// <param name="applyVolume">The <see cref="SoundManager"/> method that sets the bus volume.</param>
	private void loadVolume(HSlider slider, Godot.Collections.Dictionary<string, Variant> data, string key, Action<double> applyVolume)
	{
		double volume = Savemanager.ReadDouble(data, key, defaultVolumes[slider]);
		if (volume < slider.MinValue || volume > slider.MaxValue)
		{
			GD.PushWarning($"SettingsMenu.Load: {key} of {volume} is outside {slider.MinValue} to {slider.MaxValue}; clamping it.");
		}
		slider.SetValueNoSignal(Mathf.Clamp(volume, slider.MinValue, slider.MaxValue));
		applyVolume(slider.Value);
	}

	// ---------- display settings ----------
	/// <summary>
	/// Collects the display settings for the display settings file. These are shared by every save
	/// slot rather than saved in them, because they belong to the computer, not the playthrough.
	/// </summary>
	/// <returns>A dictionary holding "fullscreen", "borderless" and "resolutionIndex".</returns>
	private Godot.Collections.Dictionary<string, Variant> saveDisplaySettings()
	{
		return new Godot.Collections.Dictionary<string, Variant>()
		{
			{ "fullscreen", fullScreenCheckButton.ButtonPressed },
			{ "borderless", borderlessCheckButton.ButtonPressed },
			{ "resolutionIndex", resolution.Selected },
		};
	}
	/// <summary>
	/// Applies the display settings file, if there is one. Each missing or invalid value (a non
	/// true/false toggle, or a resolution that isn't in the picker) keeps the launch value.
	/// </summary>
	/// <example>Called once by <see cref="_Ready"/> at launch.</example>
	private void loadDisplaySettings()
	{
		if (!Savemanager.instance.TryReadSettingsFile(DisplaySettingsFileName, out var data))
		{
			return;
		}
		bool fullscreen = Savemanager.ReadBool(data, "fullscreen", fullScreenCheckButton.ButtonPressed);
		bool borderless = Savemanager.ReadBool(data, "borderless", borderlessCheckButton.ButtonPressed);
		int resolutionIndex = Savemanager.ReadInt(data, "resolutionIndex", resolution.Selected);
		if (resolutionIndex < 0 || resolutionIndex >= resolution.ItemCount)
		{
			GD.PushWarning($"SettingsMenu: display setting resolutionIndex {resolutionIndex} is not a listed resolution; ignoring it.");
			resolutionIndex = resolution.Selected;
		}
		resolution.Select(resolutionIndex);
		if (fullscreen)
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
			GetWindow().Borderless = true;
			fullScreenCheckButton.SetPressedNoSignal(true);
			borderlessCheckButton.SetPressedNoSignal(false);
		}
		else
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
			GetWindow().Borderless = borderless;
			fullScreenCheckButton.SetPressedNoSignal(false);
			borderlessCheckButton.SetPressedNoSignal(borderless);
			resolutionChanged(resolutionIndex);
		}
		// Applying the file isn't a change made by the player.
		displaySettingsChanged = false;
	}

	// ---------- opening and closing ----------
	/// <summary>Controls button handler. Hides this menu and opens the controls page.</summary>
	private void openControlsMenu()
	{
		hideAndDisableMenu();
		MessageManager.instance.ShowControlsMenu();
	}

	/// <summary>
	/// Makes the menu visible, plays the show animation, enables every control, and focuses the master
	/// volume slider, or the Controls button when coming back from the controls page.
	/// </summary>
	/// <param name="returningFromControls">True when coming back from the controls page.</param>
	/// <example>Called by MessageManager.ShowSettingsPage() when Options is pressed in the pause menu, or Back on the controls page.</example>
	public void showAndEnableMenu(bool returningFromControls = false)
	{
		isOpen = true;
		Visible = true;
		AnimationPlayer.Play("Transition");
		master.Editable = true;
		music.Editable = true;
		dialogue.Editable = true;
		soundEffects.Editable = true;
		quips.Editable = true;
		resolution.Disabled = false;
		fullScreenCheckButton.Disabled = false;
		borderlessCheckButton.Disabled = false;
		backButton.Disabled = false;
		controlsButton.Disabled = false;
		if (returningFromControls)
		{
			controlsButton.GrabFocus();
		}
		else
		{
			master.GrabFocus();
		}
	}
	/// <summary>
	/// Writes the display settings file if a display setting was changed, plays the hide animation and
	/// disables every control. <see cref="onAnimationFinished"/> then makes the menu invisible.
	/// </summary>
	/// <example>Called by <see cref="goBackToPauseMenu"/>, by the Controls button, and by MessageManager.HideSettingsPage().</example>
	public void hideAndDisableMenu()
	{
		if (displaySettingsChanged && Savemanager.instance.WriteSettingsFile(DisplaySettingsFileName, saveDisplaySettings()))
		{
			displaySettingsChanged = false;
		}
		isOpen = false;
		AnimationPlayer.PlayBackwards("Transition");
		master.Editable = false;
		music.Editable = false;
		dialogue.Editable = false;
		soundEffects.Editable = false;
		quips.Editable = false;
		resolution.Disabled = true;
		fullScreenCheckButton.Disabled = true;
		borderlessCheckButton.Disabled = true;
		backButton.Disabled = true;
		controlsButton.Disabled = true;
	}
	/// <summary>Signal handler. Makes the menu invisible once the hide animation has finished.</summary>
	/// <param name="animationName">The animation that finished.</param>
	private void onAnimationFinished(StringName animationName)
	{
		if (!isOpen)
		{
			Visible = false;
		}
	}
	/// <summary>
	/// Back button handler. Hides this menu and shows the pause menu again.
	/// </summary>
	/// <example>Also called by MessageManager.MenuNavigationOnEscapeOrBack() when Escape, Start or the controller's B button is pressed in the settings menu.</example>
	public void goBackToPauseMenu()
	{
		hideAndDisableMenu();
		MessageManager.instance.ShowPauseMenu();
	}
	// ---------- volume sliders ----------
	/// <summary>Slider handler. Sets the Master bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume.</param>
	private void changeMasterVolume(double incomingValue)
	{		
		SoundManager.instance.changeMasterVolume(incomingValue);
	}
	/// <summary>Slider handler. Sets the Music bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume.</param>
	private void changeMusicVolume(double incomingValue)
	{		
		SoundManager.instance.changeMusicVolume(incomingValue);
	}
	/// <summary>Slider handler. Sets the Dialogue bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume.</param>
	private void changeDialogueVolume(double incomingValue)
	{		
		SoundManager.instance.changeDialogueVolume(incomingValue);
	}
	/// <summary>Slider handler. Sets the SoundEffects bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume.</param>
	private void changeSoundEffectsVolume(double incomingValue)
	{		
		SoundManager.instance.changeSoundEffectsVolume(incomingValue);
	}
	/// <summary>Slider handler. Sets the Quips bus volume.</summary>
	/// <param name="incomingValue">Linear volume, where 0 is silent and 1 is full volume.</param>
	private void changeQuipsVolume(double incomingValue)
	{		
		SoundManager.instance.changeQuipsVolume(incomingValue);
	}
	// ---------- display toggles ----------
	/// <summary>
	/// Resolution picker handler. Resizes the window to the chosen resolution, and marks the display
	/// settings as changed. The game view is not rescaled to match; the calls that would do that are
	/// commented out.
	/// </summary>
	/// <param name="resolutionIndex">The chosen item: 0 = 1920x1080, 1 = 1366x768, 2 = 1280x720, 3 = 640x360.</param>
	/// <example>Also called by <see cref="loadDisplaySettings"/> to apply a saved resolution.</example>
	private void resolutionChanged(long resolutionIndex)
	{
		displaySettingsChanged = true;
		switch (resolutionIndex)
		{
			case 0: DisplayServer.WindowSetSize(new Vector2I(1920,1080));
					//MessageManager.instance.SetViewportResolution(1920,1080);
				break;
			case 1: DisplayServer.WindowSetSize(new Vector2I(1366,768));
					//MessageManager.instance.SetViewportResolution(1366,768);
				break;
			case 2: DisplayServer.WindowSetSize(new Vector2I(1280,720));
					//MessageManager.instance.SetViewportResolution(1280,720);
				break;
			case 3: DisplayServer.WindowSetSize(new Vector2I(640,360));
					//MessageManager.instance.SetViewportResolution(640,360);
				break;
			default: 
				break;
		}
	}
	/// <summary>
	/// Fullscreen toggle handler. Switches between windowed and fullscreen, and marks the display
	/// settings as changed. Entering fullscreen also makes the window borderless and unticks the
	/// borderless toggle; leaving it gives the window a border again unless the borderless toggle is on.
	/// </summary>
	/// <example>Also called by <see cref="EnableBorderlessWindow"/> to leave fullscreen.</example>
	private void EnableDisableFullScreen()
	{
		displaySettingsChanged = true;
		if(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Windowed)
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
			//double checks that the button is updated correctly. not nessisary but a good sanity check
			fullScreenCheckButton.SetPressedNoSignal(true);
			borderlessCheckButton.SetPressedNoSignal(false);
			var window = GetWindow();
			window.Borderless = true;
		}
		else
		{
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
			// Entering fullscreen made the window borderless; match the borderless toggle again.
			GetWindow().Borderless = borderlessCheckButton.ButtonPressed;
			//double checks that the button is updated correctly. not nessisary but a good sanity check
			fullScreenCheckButton.SetPressedNoSignal(false);
		}

	}
	/// <summary>
	/// Borderless toggle handler. Leaves fullscreen if it is active, then removes or restores the
	/// window border to match the toggle, and marks the display settings as changed.
	/// </summary>
	private void EnableBorderlessWindow()
	{
		displaySettingsChanged = true;
		var window = GetWindow();

		if (borderlessCheckButton.ButtonPressed == true)
		{
			//GD.Print("Borderless Activated");
			if(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen)
			{
				//GD.Print("Detected full screen currently active");
				EnableDisableFullScreen();
			}
			if ( window.Borderless == false)
			{
				//GD.Print("window currently has borders. REMOVE THE BORDERS");
				window.Borderless = true;
			}
			borderlessCheckButton.SetPressedNoSignal(true);
		}
		else
		{
			if(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen)
			{
				EnableDisableFullScreen();
			}
			if ( window.Borderless == true)
			{
				window.Borderless = false;
			}	
			borderlessCheckButton.SetPressedNoSignal(false);
		}
	}
}
