using Godot;
using System;
using System.Collections.Generic;
using System.ComponentModel;

/// <summary>
/// The settings menu, opened from the pause menu: volume sliders for each audio bus, window
/// resolution, fullscreen and borderless toggles, and control remapping. All controls are disabled
/// and the menu is made invisible while it is closed. Changes are not saved between game sessions.
/// </summary>
public partial class SettingsMenu : Control
{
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
	/// <summary>Scene instanced once per remappable action (inputMappingButton.tscn). Assigned in the inspector.</summary>
	[Export]
	private PackedScene InputMappingButton;
	/// <summary>Restores the default controls. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button resetControlsButton;
	/// <summary>Container the control remapping buttons are added to. Assigned in the inspector.</summary>
	[Export]
	private VBoxContainer ActionList; 
	/// <summary>The remappable input actions: input map action name to the label shown in the menu.</summary>
	private Dictionary<String, String> inputActions = new()
	{
		["left"] = "Move Left", 
		["right"] = "Move Right",
		["up"] = "Move Up",
		["down"] = "Move Down",
		["jump"] = "Jump",
		["teleport"] = "Dash",
		["crouch"] = "Sneak",
		["fire"] = "Slingshot",
	};
	/// <summary>Intended to record which menu opened the settings, so Back returns there. Not used yet; Back always returns to the pause menu.</summary>
	private enum settingsMenuAccessedFrom
	{
		pause,
		main,
	}
	/// <summary>False while hidden or fading out, so the menu is only made invisible after a fade out, not a fade in.</summary>
	private bool isOpen = false;
	/// <summary>True while waiting for the player to press the new input for an action.</summary>
	private bool isRemapping = false;
	/// <summary>The action being remapped, or null when not remapping.</summary>
	private string actionToRemap = null;
	/// <summary>The remapping button that was pressed, whose label shows the new input. Null when not remapping.</summary>
	private Godot.Button remappingButton = null;
	/// <summary>
	/// Godot lifecycle callback. Builds the remapping list, connects every control, sets the sliders
	/// and toggles to the current settings, disables everything and hides the menu, and registers
	/// with <see cref="MessageManager"/>.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		createActionList();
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

		backButton.Disabled = true;
		backButton.Pressed += goBackToPauseMenu;

		foreach(Node x in ActionList.GetChildren())
		{
			if(x is Godot.Button button)
			{
				button.Disabled = true;
			}
		}
		resetControlsButton.Disabled = true;
		resetControlsButton.Pressed += resetControlsToDefault;

		// Fully hidden while closed, so the other menus' navigation can't land on its transparent controls.
		Visible = false;
		AnimationPlayer.AnimationFinished += onAnimationFinished;

		//Allow message Manager to access this settings menu
		MessageManager.instance.AddSettingsMenuToMessageManager(this);
	}

    /// <summary>
    /// Reloads the default controls from the project settings, discarding any remapping, then rebuilds
    /// the list with one button per action, labelled with the action's name and its first input. Also
    /// cancels any remapping in progress and links the new buttons for navigation.
    /// </summary>
    private void createActionList()
	{
		/////
		// following tutorial at:
		// https://www.youtube.com/watch?v=ZDPM45cHHlI
		/////
		InputMap.LoadFromProjectSettings();
		stopRemapping(); // the button being remapped is about to be freed
		List<Godot.Button> newButtons = [];
		foreach(Node x in ActionList.GetChildren())
		{
			//ensures action List does not contain any children.
			x.QueueFree();
		}
		foreach(string ActionName in inputActions.Keys)
		{
			Node buttonScene = InputMappingButton.Instantiate();
			Godot.Button actualButton = (Godot.Button)buttonScene;
			Label actionLabel = buttonScene.GetNode<Label>("MarginContainer/HBoxContainer/LabelAction");
			Label inputLabel = buttonScene.GetNode<Label>("MarginContainer/HBoxContainer/LabelInput");

			actionLabel.Text = inputActions[ActionName];

			var events = InputMap.ActionGetEvents(ActionName);
			if (events.Count > 0)
			{
				inputLabel.Text = events[0].AsText().TrimSuffix(" - Physical");
			}
			else
			{
				inputLabel.Text = "!!NONE!!";
			}
			ActionList.AddChild(buttonScene);
			actualButton.Pressed += ()=> {onInputButtonPressed(actualButton, ActionName);};
			newButtons.Add(actualButton);
		}
		linkActionListForNavigation(newButtons);
	}

	/// <summary>
	/// Sets where keyboard and controller navigation goes around the remapping list: up and down step
	/// through the actions and then Reset, and up from the first action goes to the Quips slider. Left goes
	/// to the resolution picker (or Back, from Reset). Right from the controls beside the list enters it at
	/// the first action (or Reset, from Back).
	/// </summary>
	/// <param name="actionButtons">The remapping buttons, from top to bottom.</param>
	private void linkActionListForNavigation(List<Godot.Button> actionButtons)
	{
		List<Godot.Button> column = [.. actionButtons, resetControlsButton];
		for (int x = 0; x < column.Count; x++)
		{
			Godot.Button button = column[x];
			Control above = x > 0 ? column[x - 1] : quips;
			Control below = x < column.Count - 1 ? column[x + 1] : button;
			button.FocusNeighborTop = button.GetPathTo(above);
			button.FocusNeighborBottom = button.GetPathTo(below);
			button.FocusNeighborLeft = button.GetPathTo(button == resetControlsButton ? backButton : resolution);
			button.FocusNeighborRight = button.GetPathTo(button);
		}
		foreach (Control control in new Control[] { resolution, fullScreenCheckButton, borderlessCheckButton })
		{
			control.FocusNeighborRight = control.GetPathTo(column[0]);
		}
		backButton.FocusNeighborRight = backButton.GetPathTo(resetControlsButton);
	}

	/// <summary>Stops listening for a new input, leaving the input map as it is.</summary>
	private void stopRemapping()
	{
		isRemapping = false;
		actionToRemap = null;
		remappingButton = null;
	}

    /// <summary>Remapping button handler. Starts listening for the new input for the action and shows "Listening For Key..." on the button.</summary>
    /// <param name="button">The remapping button that was pressed.</param>
    /// <param name="action">The input map action to remap.</param>
    public void onInputButtonPressed(Godot.Button button, string action)
    {
        if (isRemapping == false)
		{
			isRemapping = true;
			actionToRemap = action;
			remappingButton = button;
			remappingButton.GetNode<Label>("MarginContainer/HBoxContainer/LabelInput").Text = "Listening For Key...";
		}
    }

	/// <summary>Reset button handler. Restores the default controls from the project settings and rebuilds the list.</summary>
	private void resetControlsToDefault()
	{
		createActionList();
	}

	   /// <summary>
	   /// Godot input callback. While remapping, the next key event (a press or a release) or mouse button
	   /// press replaces all of the action's inputs, including its controller ones, updates its label, and is
	   /// consumed so it does nothing else. This includes Escape, which is assigned rather than cancelling.
	   /// Controller inputs can't be assigned.
	   /// </summary>
	   /// <param name="event">The input event.</param>
	   /// <example>
	   /// Called automatically by the Godot engine for every input event.
	   /// It is not intended to be called directly from other scripts.
	   /// </example>
	   public override void _Input(InputEvent @event)
    {
        base._Input(@event);
		if(isRemapping)
		{
			if(@event is InputEventKey || (@event is InputEventMouseButton && @event.IsPressed()))
			{
				//learned somethign new here, compare an event to an event type WHILE assigning it to a variable.
				if(@event is InputEventMouseButton mouseEvent )
				{
					if(mouseEvent.DoubleClick)
					{
						mouseEvent.DoubleClick = false;
					}
				}
				InputMap.ActionEraseEvents(actionToRemap);
				GD.Print("Erased actions for "+ actionToRemap);
				InputMap.ActionAddEvent(actionToRemap, @event);
				GD.Print("Added " +@event.ToString() + " as a trigger for " +actionToRemap);
				updateActionList(remappingButton, @event);
				AcceptEvent();
				stopRemapping();
			}
		}
    }

    /// <summary>Shows an input's name on a remapping button's input label.</summary>
    /// <param name="button">The remapping button to update.</param>
    /// <param name="event">The input now assigned to the button's action.</param>
    private void updateActionList(Godot.Button button, InputEvent @event)
    {
        button.GetNode<Label>("MarginContainer/HBoxContainer/LabelInput").Text = @event.AsText().TrimSuffix(" - Physical");
    }

    /// <summary>Makes the menu visible, plays the show animation, enables every control, and focuses the master volume slider.</summary>
    /// <example>Called by MessageManager.ShowSettingsPage() when Options is pressed in the pause menu.</example>
    public void showAndEnableMenu()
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
		foreach(Node x in ActionList.GetChildren())
		{
			if(x is Godot.Button button)
			{
				button.Disabled = false;
				GD.Print("Enabled remapping button for " + button.GetNode<Label>("MarginContainer/HBoxContainer/LabelAction").Text);
			}
		}
		resetControlsButton.Disabled = false;
		master.GrabFocus();
	}
	/// <summary>Plays the hide animation and disables every control. <see cref="onAnimationFinished"/> then makes the menu invisible.</summary>
	public void hideAndDisableMenu()
	{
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
		foreach(Node x in ActionList.GetChildren())
		{
			if(x is Godot.Button button)
			{
				button.Disabled = true;
				GD.Print("Disabled remapping button for " + button.GetNode<Label>("MarginContainer/HBoxContainer/LabelAction").Text);
			}
		}
		resetControlsButton.Disabled = true;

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
	/// Back button handler. Hides this menu and shows the pause menu again, or if a control is being
	/// remapped, only cancels that and keeps its old input. Only a controller button can cancel a remapping,
	/// because key and mouse presses are assigned to the action instead.
	/// </summary>
	/// <example>Also called by MessageManager.MenuNavigationOnEscapeOrBack() when Escape or the controller's B button is pressed in the settings menu.</example>
	public void goBackToPauseMenu()
	{
		if (isRemapping)
		{
			var events = InputMap.ActionGetEvents(actionToRemap);
			remappingButton.GetNode<Label>("MarginContainer/HBoxContainer/LabelInput").Text =
				events.Count > 0 ? events[0].AsText().TrimSuffix(" - Physical") : "!!NONE!!";
			stopRemapping();
			return;
		}
		hideAndDisableMenu();
		MessageManager.instance.ShowPauseMenu();
	}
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
	/// <summary>
	/// Resolution picker handler. Resizes the window to the chosen resolution. The game view is not
	/// rescaled to match; the calls that would do that are commented out.
	/// </summary>
	/// <param name="index">The chosen item: 0 = 1920x1080, 1 = 1366x768, 2 = 1280x720, 3 = 640x360.</param>
	private void resolutionChanged(long index)
	{
		switch (index)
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
	/// Fullscreen toggle handler. Switches between windowed and fullscreen. Entering fullscreen also
	/// makes the window borderless and unticks the borderless toggle.
	/// </summary>
	private void EnableDisableFullScreen()
	{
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
			//double checks that the button is updated correctly. not nessisary but a good sanity check
			fullScreenCheckButton.SetPressedNoSignal(false);
		}

	}
	/// <summary>
	/// Borderless toggle handler. Leaves fullscreen if it is active, then removes or restores the
	/// window border to match the toggle.
	/// </summary>
	private void EnableBorderlessWindow()
	{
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
