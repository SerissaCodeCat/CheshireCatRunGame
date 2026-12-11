using Godot;
using System;

/// <summary>
/// The save / load screen, opened from the pause menu's Save and Load buttons. Both use the same list
/// of slots; <see cref="Mode"/> decides what clicking one does. Saving over a used slot and starting
/// a new game from an empty one both ask for confirmation first. What each slot shows is read from
/// the save files every time the screen opens, so nothing about the slots is stored here.
/// </summary>
public partial class SaveSlotMenu : Control
{
    /// <summary>What clicking a slot does.</summary>
    public enum Mode
    {
        /// <summary>Saves the current game to the slot, asking first if it already has a save.</summary>
        save,
        /// <summary>Loads the slot's save, or offers a new game if the slot is empty.</summary>
        load,
    }
    /// <summary>Heading that says whether the player is saving or loading. Assigned in the inspector.</summary>
    [Export]
    private Label titleLabel;
    /// <summary>
    /// Holds one button per save slot. The first button is slot 1, the second slot 2, and so on, so
    /// adding another button to this container adds another slot. Assigned in the inspector.
    /// </summary>
    [Export]
    private VBoxContainer slotList;
    /// <summary>Reports whether a save worked, or that a load failed. Blank otherwise. Assigned in the inspector.</summary>
    [Export]
    private Label statusLabel;
    /// <summary>Returns to the pause menu. Assigned in the inspector.</summary>
    [Export]
    private Godot.Button backButton;
    /// <summary>The "are you sure?" popup, covering the whole screen so the slots behind it can't be clicked. Assigned in the inspector.</summary>
    [Export]
    private Control confirmPopup;
    /// <summary>The question shown in the popup. Assigned in the inspector.</summary>
    [Export]
    private Label confirmLabel;
    /// <summary>Goes ahead with <see cref="confirmedAction"/>. Assigned in the inspector.</summary>
    [Export]
    private Godot.Button yesButton;
    /// <summary>Closes the popup without doing anything. Assigned in the inspector.</summary>
    [Export]
    private Godot.Button noButton;
    /// <summary>Plays "Transition" forwards to show the screen and backwards to hide it. Assigned in the inspector.</summary>
    [Export]
    private AnimationPlayer animationPlayer;
    /// <summary>Whether the screen is currently saving or loading.</summary>
    private Mode currentMode = Mode.save;
    /// <summary>False while hidden or fading out, so a second click during the fade does nothing.</summary>
    private bool isOpen = false;
    /// <summary>What the popup's Yes button will do. Null when the popup is closed.</summary>
    private Action confirmedAction = null;
    /// <summary>The slot button that opened the popup, focused again when the popup closes.</summary>
    private Godot.Button confirmingSlotButton = null;

    /// <summary>
    /// Godot lifecycle callback. Connects every button, links them for keyboard and controller
    /// navigation, hides the screen, and registers with
    /// <see cref="MessageManager"/>.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        for (int x = 0; x < slotList.GetChildCount(); x++)
        {
            int slot = x + 1; // a new variable each loop, so each button remembers its own slot
            Godot.Button slotButton = slotList.GetChild<Godot.Button>(x);
            slotButton.Pressed += () => SlotPressed(slot, slotButton);
        }
        LinkButtonsForNavigation();
        backButton.Pressed += GoBack;
        yesButton.Pressed += ConfirmYesPressed;
        noButton.Pressed += CloseConfirmPopup;
        animationPlayer.AnimationFinished += OnAnimationFinished;

        confirmPopup.Visible = false;
        Visible = false;
        Modulate = new Color(1, 1, 1, 0); // the fade in starts from transparent

        MessageManager.instance.AddSaveSlotMenuToMessageManager(this);
    }

    /// <summary>
    /// Sets where keyboard and controller navigation goes from each button: up and down (and Tab) step
    /// through the slots and then Back, wrapping at both ends, while left and right stay put. Without
    /// this Godot guesses from where each control is on screen, which can leave this menu. Done in code
    /// so added slots are included; the popup's two buttons are linked in the scene file.
    /// </summary>
    private void LinkButtonsForNavigation()
    {
        System.Collections.Generic.List<Godot.Button> buttons = [];
        foreach (Node slotButton in slotList.GetChildren())
        {
            buttons.Add((Godot.Button)slotButton);
        }
        buttons.Add(backButton);

        for (int x = 0; x < buttons.Count; x++)
        {
            Godot.Button button = buttons[x];
            NodePath previous = button.GetPathTo(buttons[(x + buttons.Count - 1) % buttons.Count]);
            NodePath next = button.GetPathTo(buttons[(x + 1) % buttons.Count]);
            button.FocusNeighborTop = previous;
            button.FocusPrevious = previous;
            button.FocusNeighborBottom = next;
            button.FocusNext = next;
            button.FocusNeighborLeft = button.GetPathTo(button);
            button.FocusNeighborRight = button.GetPathTo(button);
        }
    }

    ////////////////////////////////////
    // OPENING AND CLOSING /////////////
    ////////////////////////////////////

    /// <summary>Fades the screen in with up to date slots, and focuses the first slot.</summary>
    /// <param name="mode">Whether clicking a slot saves to it or loads it.</param>
    /// <example>Called by MessageManager.ShowSaveSlotMenu() when Save or Load is pressed in the pause menu.</example>
    public void ShowMenu(Mode mode)
    {
        currentMode = mode;
        titleLabel.Text = mode == Mode.save ? "Save Game" : "Load Game";
        statusLabel.Text = "";
        RefreshSlots();
        isOpen = true;
        Visible = true;
        animationPlayer.Play("Transition");
        slotList.GetChild<Godot.Button>(0).GrabFocus();
    }
    /// <summary>
    /// Goes back one step: closes the popup if it is open, otherwise returns to the pause menu.
    /// </summary>
    /// <example>Called by the Back button, and by MessageManager.MenuNavigationOnEscapeOrBack() when Escape or the controller's B button is pressed.</example>
    public void GoBack()
    {
        if (!isOpen)
        {
            return;
        }
        if (confirmPopup.Visible)
        {
            CloseConfirmPopup();
            return;
        }
        HideMenu();
        MessageManager.instance.ShowPauseMenu();
    }
    /// <summary>Fades the screen out. It is made invisible when the fade ends, so it can't block the mouse.</summary>
    private void HideMenu()
    {
        isOpen = false;
        animationPlayer.PlayBackwards("Transition");
    }
    /// <summary>Returns to the game after a load or new game, closing the pause menu as well.</summary>
    private void CloseAllMenus()
    {
        HideMenu();
        // Step back to the pause menu, then close it the same way Resume does.
        MessageManager.instance.ShowPauseMenu();
        MessageManager.instance.MenuNavigationOnEscapeOrBack();
    }
    /// <summary>Signal handler. Makes the screen invisible once the fade out has finished.</summary>
    /// <param name="animationName">The animation that finished.</param>
    private void OnAnimationFinished(StringName animationName)
    {
        if (!isOpen)
        {
            Visible = false;
        }
    }

    ////////////////////////////////////
    // SLOTS ///////////////////////////
    ////////////////////////////////////

    /// <summary>Rewrites every slot button's text from what is currently saved in that slot.</summary>
    private void RefreshSlots()
    {
        for (int x = 0; x < slotList.GetChildCount(); x++)
        {
            int slot = x + 1;
            string contents = "Empty";
            if (Savemanager.instance.SlotHasData(slot))
            {
                string description = Savemanager.instance.DescribeSlot(slot);
                contents = description == "" ? "Unreadable save" : description;
                contents += $"\n{Savemanager.instance.GetSlotSaveTime(slot):yyyy-MM-dd HH:mm}";
            }
            slotList.GetChild<Godot.Button>(x).Text = $"Slot {slot}\n{contents}";
        }
    }
    /// <summary>Slot button handler. Saves, loads, or asks for confirmation, depending on the mode and whether the slot is used.</summary>
    /// <param name="slot">The save slot number, starting at 1.</param>
    /// <param name="slotButton">The button that was pressed.</param>
    private void SlotPressed(int slot, Godot.Button slotButton)
    {
        if (!isOpen)
        {
            return;
        }
        statusLabel.Text = "";
        bool slotHasData = Savemanager.instance.SlotHasData(slot);
        if (currentMode == Mode.save)
        {
            if (slotHasData)
            {
                AskToConfirm($"Overwrite the save in slot {slot}?", slotButton, () => SaveToSlot(slot));
            }
            else
            {
                SaveToSlot(slot);
            }
        }
        else
        {
            if (slotHasData)
            {
                LoadFromSlot(slot);
            }
            else
            {
                AskToConfirm($"Slot {slot} is empty. Start a new game?", slotButton, StartNewGame);
            }
        }
    }
    /// <summary>Saves the game to a slot and shows the result. The screen stays open so the player can see the updated slot.</summary>
    /// <param name="slot">The save slot number.</param>
    private void SaveToSlot(int slot)
    {
        bool saved = Savemanager.instance.SaveGame(slot);
        RefreshSlots();
        statusLabel.Text = saved ? $"Saved to slot {slot}" : "Save failed!";
    }
    /// <summary>Loads a slot and returns to the game, or stays open with a message if the save can't be used.</summary>
    /// <param name="slot">The save slot number.</param>
    private void LoadFromSlot(int slot)
    {
        if (Savemanager.instance.LoadGame(slot))
        {
            CloseAllMenus();
        }
        else
        {
            statusLabel.Text = "Load failed!";
        }
    }
    /// <summary>Starts a new game and returns to the game. Nothing is written to a slot until the player saves.</summary>
    private void StartNewGame()
    {
        Savemanager.instance.StartNewGame();
        CloseAllMenus();
    }

    ////////////////////////////////////
    // CONFIRMATION POPUP //////////////
    ////////////////////////////////////

    /// <summary>Opens the popup with a question. No is focused first, so a stray key press can't confirm it.</summary>
    /// <param name="question">The question to ask.</param>
    /// <param name="slotButton">The slot button being asked about.</param>
    /// <param name="onYes">What to do if the player answers Yes.</param>
    private void AskToConfirm(string question, Godot.Button slotButton, Action onYes)
    {
        confirmLabel.Text = question;
        confirmingSlotButton = slotButton;
        confirmedAction = onYes;
        confirmPopup.Visible = true;
        noButton.GrabFocus();
    }
    /// <summary>Yes button handler. Closes the popup and does what was asked about.</summary>
    private void ConfirmYesPressed()
    {
        Action action = confirmedAction; // closing the popup clears it
        CloseConfirmPopup();
        action?.Invoke();
    }
    /// <summary>Closes the popup and focuses the slot it was asking about. Also the No button's handler.</summary>
    private void CloseConfirmPopup()
    {
        confirmPopup.Visible = false;
        confirmedAction = null;
        confirmingSlotButton?.GrabFocus();
        confirmingSlotButton = null;
    }
}
