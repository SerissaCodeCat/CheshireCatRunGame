using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// The controls page, opened from the settings menu's Controls button. It lists every remappable
/// action with its keyboard binding and controller binding in two columns; selecting a binding and
/// pressing a new key or button replaces it. Escape or the controller's Start button cancels a
/// remapping, and Reset To Default restores the project's default bindings. The bindings are saved
/// with the rest of the settings by <see cref="SettingsMenu"/>, through <see cref="InputBindings"/>.
/// </summary>
public partial class ControlsMenu : Control
{
	// ---------- scene references ----------
	/// <summary>
	/// Row scene instanced once per remappable action (inputMappingButton.tscn): an action label, a
	/// KeyboardButton and a ControllerButton. Assigned in the inspector.
	/// </summary>
	[Export]
	private PackedScene inputMappingRowScene;
	/// <summary>Container the remapping rows are added to. Assigned in the inspector.</summary>
	[Export]
	private VBoxContainer actionList;
	/// <summary>Returns to the settings menu. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button backButton;
	/// <summary>Restores the default controls. Assigned in the inspector.</summary>
	[Export]
	private Godot.Button resetControlsButton;
	/// <summary>Explains how to remap, or which binding is waiting for an input. Assigned in the inspector.</summary>
	[Export]
	private Label hintLabel;
	/// <summary>Plays "Transition" forwards to show the page and backwards to hide it. Assigned in the inspector.</summary>
	[Export]
	private AnimationPlayer animationPlayer;
	/// <summary>Shown in <see cref="hintLabel"/> while nothing is being remapped. Kept to two short lines so the whole page fits at the game's 640x360 resolution.</summary>
	private const string IdleHint = "Select a binding to change it.\nEscape / Start cancels a change.";

	// ---------- remapping state ----------
	/// <summary>One row of the remapping list: an action and its keyboard and controller buttons.</summary>
	/// <param name="Action">The input map action name.</param>
	/// <param name="Label">The action's name as shown in the menu.</param>
	/// <param name="Keyboard">The button showing, and remapping, the action's keyboard binding.</param>
	/// <param name="Controller">The button showing, and remapping, the action's controller binding.</param>
	private record BindingRow(string Action, string Label, Godot.Button Keyboard, Godot.Button Controller)
	{
		/// <summary>Gets the row's button for a device.</summary>
		/// <param name="device">Which column's button to get.</param>
		/// <returns><see cref="Keyboard"/> for <see cref="InputBindings.Device.keyboard"/>, otherwise <see cref="Controller"/>.</returns>
		public Godot.Button ButtonFor(InputBindings.Device device) => device == InputBindings.Device.keyboard ? Keyboard : Controller;
	}
	/// <summary>The remapping rows, in the order of <see cref="InputBindings.RemappableActions"/>. Built once in <see cref="_Ready"/>.</summary>
	private readonly List<BindingRow> bindingRows = [];
	/// <summary>False while hidden or fading out, so the page is only made invisible after a fade out, and its buttons do nothing while it fades.</summary>
	private bool isOpen = false;
	/// <summary>True while waiting for the player to press the new input for an action.</summary>
	private bool isRemapping = false;
	/// <summary>The row being remapped, or null when not remapping.</summary>
	private BindingRow remappingRow = null;
	/// <summary>Which of <see cref="remappingRow"/>'s bindings is being remapped.</summary>
	private InputBindings.Device remappingDevice = InputBindings.Device.keyboard;
	/// <summary>
	/// A stick or trigger that was just bound and is still pushed, or null. Its movement is swallowed
	/// until it is let go, so holding it doesn't also move the focus around the menu.
	/// </summary>
	private JoyAxis? axisAwaitingRelease = null;

	/// <summary>
	/// Godot lifecycle callback. Builds the remapping list, connects the buttons, hides the page, and
	/// registers with <see cref="MessageManager"/>.
	/// </summary>
	/// <example>
	/// Called automatically by the Godot engine when this node enters the scene tree.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Ready()
	{
		createActionList();
		backButton.Pressed += GoBack;
		resetControlsButton.Pressed += resetControlsToDefault;
		hintLabel.Text = IdleHint;

		// Fully hidden while closed, so the other menus' navigation can't land on its transparent controls.
		Visible = false;
		Modulate = new Color(1, 1, 1, 0); // the fade in starts from transparent
		animationPlayer.AnimationFinished += onAnimationFinished;

		MessageManager.instance.AddControlsMenuToMessageManager(this);
	}

	// ---------- opening and closing ----------
	/// <summary>Fades the page in with the current bindings and focuses the first keyboard binding.</summary>
	/// <example>Called by MessageManager.ShowControlsMenu() when Controls is pressed in the settings menu.</example>
	public void ShowMenu()
	{
		// The bindings may have changed since the page was last open, e.g. by loading a save.
		refreshBindingLabels();
		isOpen = true;
		Visible = true;
		animationPlayer.Play("Transition");
		(bindingRows.Count > 0 ? bindingRows[0].Keyboard : backButton).GrabFocus();
	}
	/// <summary>
	/// Back button handler. Fades this page out and returns to the settings menu, or if a binding is
	/// being remapped, only cancels that. While remapping, <see cref="_Input"/> consumes every input and
	/// handles Escape and Start itself, so this cancel is only a safety net.
	/// </summary>
	/// <example>Also called by MessageManager.MenuNavigationOnEscapeOrBack() when Escape, Start or the controller's B button is pressed on this page.</example>
	public void GoBack()
	{
		if (!isOpen)
		{
			return;
		}
		if (isRemapping)
		{
			cancelRemapping();
			return;
		}
		isOpen = false;
		animationPlayer.PlayBackwards("Transition");
		MessageManager.instance.ShowSettingsPage(true);
	}
	/// <summary>Signal handler. Makes the page invisible once the fade out has finished.</summary>
	/// <param name="animationName">The animation that finished.</param>
	private void onAnimationFinished(StringName animationName)
	{
		if (!isOpen)
		{
			Visible = false;
		}
	}

	// ---------- binding list ----------
	/// <summary>
	/// Builds the remapping list once: one row per action with its keyboard and controller buttons,
	/// labelled with the current bindings, and links the buttons for keyboard and controller navigation.
	/// </summary>
	private void createActionList()
	{
		/////
		// following tutorial at:
		// https://www.youtube.com/watch?v=ZDPM45cHHlI
		/////
		foreach (Node existingRow in actionList.GetChildren())
		{
			// Ensures the action list starts empty.
			existingRow.QueueFree();
		}
		bindingRows.Clear();
		foreach (var (action, label) in InputBindings.RemappableActions)
		{
			Node rowScene = inputMappingRowScene.Instantiate();
			rowScene.GetNode<Label>("LabelAction").Text = label;
			BindingRow row = new(
				action,
				label,
				rowScene.GetNode<Godot.Button>("KeyboardButton"),
				rowScene.GetNode<Godot.Button>("ControllerButton"));
			actionList.AddChild(rowScene);
			row.Keyboard.Pressed += () => onBindingButtonPressed(row, InputBindings.Device.keyboard);
			row.Controller.Pressed += () => onBindingButtonPressed(row, InputBindings.Device.controller);
			bindingRows.Add(row);
		}
		refreshBindingLabels();
		linkForNavigation();
	}

	/// <summary>Shows every action's current keyboard and controller bindings on its buttons.</summary>
	private void refreshBindingLabels()
	{
		foreach (BindingRow row in bindingRows)
		{
			foreach (InputBindings.Device device in Enum.GetValues<InputBindings.Device>())
			{
				row.ButtonFor(device).Text = InputBindings.Describe(InputBindings.GetBinding(row.Action, device));
			}
		}
	}

	/// <summary>
	/// Sets where keyboard and controller navigation goes. The keyboard and controller buttons form two
	/// columns; up and down step through a column, and left and right move between the columns. Down
	/// from the last row goes to Back (from the keyboard column) or Reset (from the controller column),
	/// and Back and Reset sit side by side.
	/// </summary>
	private void linkForNavigation()
	{
		for (int rowIndex = 0; rowIndex < bindingRows.Count; rowIndex++)
		{
			BindingRow row = bindingRows[rowIndex];
			foreach (InputBindings.Device device in Enum.GetValues<InputBindings.Device>())
			{
				Godot.Button button = row.ButtonFor(device);
				Control bottomButton = device == InputBindings.Device.keyboard ? backButton : resetControlsButton;
				Control above = rowIndex > 0 ? bindingRows[rowIndex - 1].ButtonFor(device) : button;
				Control below = rowIndex < bindingRows.Count - 1 ? bindingRows[rowIndex + 1].ButtonFor(device) : bottomButton;
				button.FocusNeighborTop = button.GetPathTo(above);
				button.FocusNeighborBottom = button.GetPathTo(below);
			}
			row.Keyboard.FocusNeighborLeft = row.Keyboard.GetPathTo(row.Keyboard);
			row.Keyboard.FocusNeighborRight = row.Keyboard.GetPathTo(row.Controller);
			row.Controller.FocusNeighborLeft = row.Controller.GetPathTo(row.Keyboard);
			row.Controller.FocusNeighborRight = row.Controller.GetPathTo(row.Controller);
		}
		Control lastKeyboard = bindingRows.Count > 0 ? bindingRows[^1].Keyboard : backButton;
		Control lastController = bindingRows.Count > 0 ? bindingRows[^1].Controller : resetControlsButton;
		backButton.FocusNeighborTop = backButton.GetPathTo(lastKeyboard);
		backButton.FocusNeighborBottom = backButton.GetPathTo(backButton);
		backButton.FocusNeighborLeft = backButton.GetPathTo(backButton);
		backButton.FocusNeighborRight = backButton.GetPathTo(resetControlsButton);
		resetControlsButton.FocusNeighborTop = resetControlsButton.GetPathTo(lastController);
		resetControlsButton.FocusNeighborBottom = resetControlsButton.GetPathTo(resetControlsButton);
		resetControlsButton.FocusNeighborLeft = resetControlsButton.GetPathTo(backButton);
		resetControlsButton.FocusNeighborRight = resetControlsButton.GetPathTo(resetControlsButton);
	}

	/// <summary>Reset button handler. Cancels any remapping and restores the default keyboard and controller bindings from the project settings.</summary>
	private void resetControlsToDefault()
	{
		if (!isOpen)
		{
			return;
		}
		stopRemapping();
		InputMap.LoadFromProjectSettings();
		refreshBindingLabels();
	}

	// ---------- remapping ----------
	/// <summary>
	/// Binding button handler. Starts listening for the action's new keyboard or controller input,
	/// shows "Waiting..." on the button, and says what to press in the hint. Ignored while another
	/// binding is being remapped or the page is fading out.
	/// </summary>
	/// <param name="row">The row whose button was pressed.</param>
	/// <param name="device">Whether the keyboard or controller button was pressed.</param>
	private void onBindingButtonPressed(BindingRow row, InputBindings.Device device)
	{
		if (!isOpen || isRemapping)
		{
			return;
		}
		isRemapping = true;
		remappingRow = row;
		remappingDevice = device;
		// Short texts, so they fit the button and two lines of the hint at 640x360.
		row.ButtonFor(device).Text = "Waiting...";
		hintLabel.Text = device == InputBindings.Device.keyboard
			? $"Press a key for {row.Label}.\nEscape / Start cancels."
			: $"Press a button for {row.Label}.\nEscape / Start cancels.";
	}

	/// <summary>Stops listening for a new input and restores the idle hint, leaving the input map as it is. Does not update the button labels.</summary>
	private void stopRemapping()
	{
		isRemapping = false;
		remappingRow = null;
		hintLabel.Text = IdleHint;
	}

	/// <summary>Stops listening for a new input and puts the button's label back to the action's current binding.</summary>
	private void cancelRemapping()
	{
		stopRemapping();
		refreshBindingLabels();
	}

	/// <summary>
	/// Godot input callback. While remapping, every input is consumed so it does nothing else. Pressing
	/// Escape or the controller's Start button cancels the remapping. Otherwise the first press for
	/// the device being remapped (a key or mouse button for the keyboard column; a controller button,
	/// or a stick or trigger pushed past halfway, for the controller column) replaces that binding,
	/// leaving the other column's binding alone. Inputs for the other device are ignored.
	/// </summary>
	/// <param name="event">The input event.</param>
	/// <example>
	/// Called automatically by the Godot engine for every input event, before MessageManager sees it.
	/// It is not intended to be called directly from other scripts.
	/// </example>
	public override void _Input(InputEvent @event)
	{
		base._Input(@event);
		if (!isRemapping)
		{
			// Swallow a just-bound stick or trigger until it is let go.
			if (axisAwaitingRelease != null && @event is InputEventJoypadMotion heldAxis && heldAxis.Axis == axisAwaitingRelease)
			{
				if (Mathf.Abs(heldAxis.AxisValue) < InputBindings.AxisThreshold)
				{
					axisAwaitingRelease = null;
				}
				AcceptEvent();
			}
			return;
		}
		AcceptEvent();
		if (InputBindings.IsCancelPress(@event))
		{
			cancelRemapping();
			return;
		}
		InputEvent binding = InputBindings.CaptureBinding(@event, remappingDevice);
		if (binding == null)
		{
			return;
		}
		InputBindings.SetBinding(remappingRow.Action, remappingDevice, binding);
		GD.Print($"Bound {InputBindings.Describe(binding)} to the {remappingDevice} binding of {remappingRow.Action}");
		if (binding is InputEventJoypadMotion boundAxis)
		{
			axisAwaitingRelease = boundAxis.Axis;
		}
		stopRemapping();
		refreshBindingLabels();
	}
}
