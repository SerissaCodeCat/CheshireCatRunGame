using Godot;
using System;

/// <summary>
/// The pause menu: resume, save, load, options, main menu and quit. Opening and closing is driven
/// by <see cref="MessageManager"/>; the buttons are disabled while the menu is hidden so they
/// can't be pressed. They can still hold focus, so opening the menu always focuses Resume again.
/// </summary>
public partial class PauseMenu : Control 
{
	/// <summary>Closes the menu and unpauses. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button ResumeButton;
	/// <summary>Opens the save / load screen for saving. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button SaveButton;
	/// <summary>Opens the save / load screen for loading. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button LoadButton;
	/// <summary>Opens the settings menu. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button OptionsButton;
	/// <summary>Quits the game. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button QuitButton;
	/// <summary>Intended to return to the main menu. Does nothing yet. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button MainMenuButton;
	/// <summary>Plays "PauseAnimation" forwards to show the menu and backwards to hide it.</summary>
	[Export]
	private AnimationPlayer AnimationPlayer;

	////////////////////////////////
	// READY FUNCTION //////////////
	////////////////////////////////
	/// <summary>
	/// Godot lifecycle callback. Registers with <see cref="MessageManager"/>, connects every button,
	/// and starts with the buttons disabled because the menu starts hidden.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		MessageManager.instance.AddPauseMenuToMessageManager(this);
		ResumeButton.Pressed += ResumePressed;
		ResumeButton.GrabFocus(); // makes the resume button be the default highlighted button
		SaveButton.Pressed += SaveButtonPressed;
		LoadButton.Pressed += LoadButtonPressed;
		OptionsButton.Pressed += OptionsButtonPressed;
		QuitButton.Pressed += QuitButtonPressed;
		MainMenuButton.Pressed += MainMenuButtonPressed;

		DisableButtons();
	}

    //////////////////////////////////
    // BUTTON FUNCTIONS //////////////
    //////////////////////////////////

    /// <summary>Resume button handler. Closes the menu the same way the Escape key does.</summary>
    private void ResumePressed()
	{
		MessageManager.instance.MenuNavigationOnEscapeOrBack();
	}
	/// <summary>Plays the hide animation and disables the buttons. Unpausing is done by MessageManager.</summary>
	/// <example>Called by MessageManager.MenuNavigationOnEscapeOrBack() when closing the menu.</example>
	public void Resume()
	{
		AnimationPlayer.PlayBackwards("PauseAnimation");
		DisableButtons();
	}
	/// <summary>Plays the show animation, enables the buttons, and focuses Resume. Pausing the tree is done by MessageManager.</summary>
	/// <example>Called by MessageManager.MenuNavigationOnEscapeOrBack() when opening the menu.</example>
	public void Pause()
	{
		ResumeButton.GrabFocus(); // makes the resume button be the default highlighted button
		AnimationPlayer.Play("PauseAnimation");
		EnableButtons();
	}
	/// <summary>Hides the menu instantly (no animation) and disables the buttons, while the settings menu or the save / load screen is open.</summary>
	public void HidePauseMenu()
	{
		DisableButtons();
		this.Visible = false;
	}
	/// <summary>Shows the menu instantly (no animation), enables the buttons, and focuses Resume.</summary>
	/// <example>Called when returning from the settings menu or the save / load screen, through MessageManager.instance.ShowPauseMenu();</example>
	public void ShowPauseMenu()
	{
		ResumeButton.GrabFocus(); // makes the resume button be the default highlighted button
		EnableButtons();
		this.Visible = true;
	}
	/// <summary>Save button handler. Hides this menu and opens the save / load screen for saving.</summary>
	public void SaveButtonPressed()
	{
		HidePauseMenu();
		MessageManager.instance.ShowSaveSlotMenu(SaveSlotMenu.Mode.save);
	}
	/// <summary>Load button handler. Hides this menu and opens the save / load screen for loading.</summary>
	private void LoadButtonPressed()
    {
		HidePauseMenu();
		MessageManager.instance.ShowSaveSlotMenu(SaveSlotMenu.Mode.load);
	}
	/// <summary>Options button handler. Hides this menu and opens the settings menu.</summary>
	public void OptionsButtonPressed()
	{
		HidePauseMenu();
		MessageManager.instance.ShowSettingsPage();
	}
	/// <summary>Quit button handler. Closes the game.</summary>
	public void QuitButtonPressed()
	{
		GetTree().Quit();
	}
	/// <summary>Main menu button handler. Does nothing yet; there is no main menu.</summary>
	public void MainMenuButtonPressed()
	{
		//INSERT RETURN TO MAIN MENU HERE
	}
	/// <summary>Disables every button in the menu.</summary>
	private void DisableButtons()
	{
		ResumeButton.Disabled = true;
		SaveButton.Disabled = true;
		LoadButton.Disabled = true;
		OptionsButton.Disabled = true;
		QuitButton.Disabled = true;
		MainMenuButton.Disabled = true;
	}
	/// <summary>Enables every button in the menu.</summary>
	private void EnableButtons()
	{
		ResumeButton.Disabled = false;
		SaveButton.Disabled = false;
		LoadButton.Disabled = false;
		OptionsButton.Disabled = false;
		QuitButton.Disabled = false;
		MainMenuButton.Disabled = false;
	}
}
