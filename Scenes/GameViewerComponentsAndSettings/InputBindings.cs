using Godot;

/// <summary>
/// Helpers for control remapping, shared by the <see cref="ControlsMenu"/> page and the
/// <see cref="SettingsMenu"/>, which saves the bindings. Every remappable action has one keyboard
/// binding (a key or mouse button) and one controller binding (a controller button or a stick or
/// trigger direction). This class reads and replaces those bindings in the <see cref="InputMap"/>,
/// turns a raw input into a clean binding, names bindings for the controls page, and converts them
/// to and from the dictionaries stored in save files. The Escape key and the controller's Start
/// button always cancel a remapping, so they can never be bound.
/// </summary>
public static class InputBindings
{
    /// <summary>Which kind of input a binding belongs to; each action has one binding of each.</summary>
    public enum Device
    {
        /// <summary>A keyboard key or mouse button.</summary>
        keyboard,
        /// <summary>A controller button, or a controller stick or trigger pushed in one direction.</summary>
        controller,
    }
    // ---------- constants ----------
    /// <summary>How far a stick or trigger must be pushed (0 to 1) to be bound or released.</summary>
    public const float AxisThreshold = 0.5f;
    /// <summary>Godot's device number meaning "any device", so a binding works on every keyboard and controller.</summary>
    private const int AllDevices = -1;
    /// <summary>Controller button names, indexed by <see cref="JoyButton"/>, using Xbox-style labels.</summary>
    private static readonly string[] JoyButtonNames =
    [
        "A", "B", "X", "Y", "Back", "Guide", "Start", "L3", "R3", "LB", "RB",
        "D-Pad Up", "D-Pad Down", "D-Pad Left", "D-Pad Right", "Share",
        "Paddle 1", "Paddle 2", "Paddle 3", "Paddle 4", "Touchpad",
    ];

    /// <summary>The remappable input actions, in the order the controls page lists them: input map action name and the label shown for it.</summary>
    public static readonly (string Action, string Label)[] RemappableActions =
    [
        ("left", "Move Left"),
        ("right", "Move Right"),
        ("up", "Move Up"),
        ("down", "Move Down"),
        ("jump", "Jump"),
        ("teleport", "Dash"),
        ("crouch", "Sneak"),
        ("fire", "Slingshot"),
    ];

    // ---------- saving and loading ----------
    /// <summary>Collects every remappable action's keyboard and controller binding for a save file.</summary>
    /// <returns>A dictionary of action name to a dictionary with its "keyboard" and "controller" bindings.</returns>
    /// <example>Called by SettingsMenu.Save(), which stores the result under "controls".</example>
    public static Godot.Collections.Dictionary<string, Variant> SaveControls()
    {
        var controls = new Godot.Collections.Dictionary<string, Variant>();
        foreach (var (action, _) in RemappableActions)
        {
            var bindings = new Godot.Collections.Dictionary<string, Variant>();
            foreach (Device device in System.Enum.GetValues<Device>())
            {
                var savedBinding = Serialize(GetBinding(action, device));
                if (savedBinding != null)
                {
                    bindings[device.ToString()] = savedBinding;
                }
            }
            controls[action] = bindings;
        }
        return controls;
    }

    /// <summary>
    /// Restores the controls from a save: every action goes back to the project's default bindings,
    /// then each valid saved binding replaces its default. Invalid bindings are reported and skipped,
    /// and anything that isn't a dictionary (including a missing value) leaves just the defaults.
    /// </summary>
    /// <param name="savedControls">The value saved by <see cref="SaveControls"/>.</param>
    /// <example>Called by SettingsMenu.Load() with the save's "controls" value.</example>
    public static void LoadControls(Variant savedControls)
    {
        InputMap.LoadFromProjectSettings();
        if (savedControls.VariantType != Variant.Type.Dictionary)
        {
            return;
        }
        var controls = savedControls.AsGodotDictionary<string, Variant>();
        foreach (var (action, _) in RemappableActions)
        {
            if (!controls.TryGetValue(action, out Variant bindingsVariant) || bindingsVariant.VariantType != Variant.Type.Dictionary)
            {
                continue;
            }
            var bindings = bindingsVariant.AsGodotDictionary<string, Variant>();
            foreach (Device device in System.Enum.GetValues<Device>())
            {
                if (!bindings.TryGetValue(device.ToString(), out Variant savedBinding))
                {
                    continue;
                }
                InputEvent binding = Deserialize(savedBinding, device);
                if (binding != null)
                {
                    SetBinding(action, device, binding);
                }
                else
                {
                    GD.PushWarning($"InputBindings.LoadControls: ignoring invalid {device} binding for '{action}'.");
                }
            }
        }
    }

    // ---------- reading and changing bindings ----------
    /// <summary>Checks whether an input belongs to a device's binding.</summary>
    /// <param name="inputEvent">Any input event from the input map.</param>
    /// <param name="device">The device to check against.</param>
    /// <returns>True for keys and mouse buttons with <see cref="Device.keyboard"/>, and controller buttons and axes with <see cref="Device.controller"/>.</returns>
    /// <example>if (InputBindings.BelongsTo(inputEvent, InputBindings.Device.controller)) { /* a controller input */ }</example>
    public static bool BelongsTo(InputEvent inputEvent, Device device)
    {
        return device == Device.keyboard
            ? inputEvent is InputEventKey || inputEvent is InputEventMouseButton
            : inputEvent is InputEventJoypadButton || inputEvent is InputEventJoypadMotion;
    }

    /// <summary>Gets an action's binding for one device.</summary>
    /// <param name="action">The input map action name.</param>
    /// <param name="device">Which binding to get.</param>
    /// <returns>The action's first input for that device, or null if it has none.</returns>
    /// <example>InputEvent jumpKey = InputBindings.GetBinding("jump", InputBindings.Device.keyboard);</example>
    public static InputEvent GetBinding(string action, Device device)
    {
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
        {
            if (BelongsTo(inputEvent, device))
            {
                return inputEvent;
            }
        }
        return null;
    }

    /// <summary>Replaces an action's binding for one device, leaving its binding for the other device alone.</summary>
    /// <param name="action">The input map action name.</param>
    /// <param name="device">Which binding to replace.</param>
    /// <param name="binding">The new input, which must belong to <paramref name="device"/>.</param>
    /// <example>Called by ControlsMenu._Input() when a new input is pressed, and by <see cref="LoadControls"/>.</example>
    public static void SetBinding(string action, Device device, InputEvent binding)
    {
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
        {
            if (BelongsTo(inputEvent, device))
            {
                InputMap.ActionEraseEvent(action, inputEvent);
            }
        }
        InputMap.ActionAddEvent(action, binding);
    }

    // ---------- remapping ----------
    /// <summary>Checks whether an input is a press of the Escape key or the controller's Start button, which cancel a remapping.</summary>
    /// <param name="inputEvent">The input event.</param>
    /// <returns>True if it is a (non-repeating) press of Escape or Start.</returns>
    /// <example>Called by ControlsMenu._Input() while it is waiting for a new input.</example>
    public static bool IsCancelPress(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey key)
        {
            return key.Pressed && !key.Echo && (key.PhysicalKeycode == Key.Escape || key.Keycode == Key.Escape);
        }
        return inputEvent is InputEventJoypadButton button && button.Pressed && button.ButtonIndex == JoyButton.Start;
    }

    /// <summary>
    /// Turns a raw input into a clean binding for a device, keeping only what identifies the input,
    /// so it matches on any keyboard or controller and regardless of modifier keys.
    /// Keys are bound by their physical position, like the project's default controls.
    /// </summary>
    /// <param name="inputEvent">The input the player pressed while remapping.</param>
    /// <param name="device">The device being remapped.</param>
    /// <returns>
    /// The new binding, or null if the input can't be bound to that device: a release, a key repeat,
    /// a stick or trigger pushed less than <see cref="AxisThreshold"/>, Escape or Start, or another device's input.
    /// </returns>
    /// <example>Called by ControlsMenu._Input(): InputEvent binding = InputBindings.CaptureBinding(@event, remappingDevice);</example>
    public static InputEvent CaptureBinding(InputEvent inputEvent, Device device)
    {
        if (IsCancelPress(inputEvent) || !BelongsTo(inputEvent, device))
        {
            return null;
        }
        switch (inputEvent)
        {
            case InputEventKey key when key.Pressed && !key.Echo:
                return key.PhysicalKeycode != Key.None
                    ? new InputEventKey { PhysicalKeycode = key.PhysicalKeycode, Device = AllDevices }
                    : new InputEventKey { Keycode = key.Keycode, Device = AllDevices };
            case InputEventMouseButton mouse when mouse.Pressed:
                return new InputEventMouseButton { ButtonIndex = mouse.ButtonIndex, Device = AllDevices };
            case InputEventJoypadButton button when button.Pressed:
                return new InputEventJoypadButton { ButtonIndex = button.ButtonIndex, Device = AllDevices };
            case InputEventJoypadMotion motion when Mathf.Abs(motion.AxisValue) >= AxisThreshold:
                return new InputEventJoypadMotion { Axis = motion.Axis, AxisValue = Mathf.Sign(motion.AxisValue), Device = AllDevices };
            default:
                return null;
        }
    }

    // ---------- names and save file conversion ----------
    /// <summary>Names a binding for the controls page.</summary>
    /// <param name="binding">A binding, or null.</param>
    /// <returns>Text such as "W", "Left Click", "A", "L Stick Left", or "None" for null.</returns>
    /// <example>Called by ControlsMenu.refreshBindingLabels() to label every binding button.</example>
    public static string Describe(InputEvent binding)
    {
        switch (binding)
        {
            case InputEventKey key:
                // Physical keys are named by their position on a US QWERTY keyboard. (Translating to the
                // player's layout with DisplayServer.KeyboardGetKeycodeFromPhysical isn't supported everywhere.)
                Key shownKey = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
                string keyName = OS.GetKeycodeString(shownKey);
                return string.IsNullOrEmpty(keyName) ? "Unknown Key" : keyName;
            case InputEventMouseButton mouse:
                return mouse.ButtonIndex switch
                {
                    MouseButton.Left => "Left Click",
                    MouseButton.Right => "Right Click",
                    MouseButton.Middle => "Middle Click",
                    MouseButton.WheelUp => "Wheel Up",
                    MouseButton.WheelDown => "Wheel Down",
                    MouseButton.WheelLeft => "Wheel Left",
                    MouseButton.WheelRight => "Wheel Right",
                    MouseButton.Xbutton1 => "Mouse 4",
                    MouseButton.Xbutton2 => "Mouse 5",
                    _ => $"Mouse {(int)mouse.ButtonIndex}",
                };
            case InputEventJoypadButton button:
                int buttonIndex = (int)button.ButtonIndex;
                return buttonIndex >= 0 && buttonIndex < JoyButtonNames.Length ? JoyButtonNames[buttonIndex] : $"Button {buttonIndex}";
            case InputEventJoypadMotion motion:
                // On a stick, negative is left (X) or up (Y).
                bool pushedNegative = motion.AxisValue < 0;
                return motion.Axis switch
                {
                    JoyAxis.LeftX => pushedNegative ? "L Stick Left" : "L Stick Right",
                    JoyAxis.LeftY => pushedNegative ? "L Stick Up" : "L Stick Down",
                    JoyAxis.RightX => pushedNegative ? "R Stick Left" : "R Stick Right",
                    JoyAxis.RightY => pushedNegative ? "R Stick Up" : "R Stick Down",
                    JoyAxis.TriggerLeft => "LT",
                    JoyAxis.TriggerRight => "RT",
                    _ => $"Axis {(int)motion.Axis}{(pushedNegative ? "-" : "+")}",
                };
            default:
                return "None";
        }
    }

    /// <summary>Converts a binding into a dictionary that can be written to a save file as JSON.</summary>
    /// <param name="binding">A binding from <see cref="GetBinding"/>.</param>
    /// <returns>A dictionary with a "type" and the values that identify the input, or null if the binding is null or not a supported input.</returns>
    /// <example>Called by <see cref="SaveControls"/> for every binding.</example>
    public static Godot.Collections.Dictionary<string, Variant> Serialize(InputEvent binding)
    {
        return binding switch
        {
            InputEventKey key => new() { { "type", "key" }, { "physicalKeycode", (long)key.PhysicalKeycode }, { "keycode", (long)key.Keycode } },
            InputEventMouseButton mouse => new() { { "type", "mouse" }, { "button", (long)mouse.ButtonIndex } },
            InputEventJoypadButton button => new() { { "type", "joyButton" }, { "button", (long)button.ButtonIndex } },
            InputEventJoypadMotion motion => new() { { "type", "joyAxis" }, { "axis", (long)motion.Axis }, { "direction", motion.AxisValue < 0 ? -1 : 1 } },
            _ => null,
        };
    }

    /// <summary>
    /// Rebuilds a binding from a dictionary made by <see cref="Serialize"/>. Save files can be edited
    /// by hand, so anything malformed, out of range, for the wrong device, or Escape or Start is rejected.
    /// </summary>
    /// <param name="savedBinding">The value read from the save file.</param>
    /// <param name="device">The device the binding is expected to belong to.</param>
    /// <returns>The binding, or null if the saved value is unusable.</returns>
    /// <example>Called by <see cref="LoadControls"/> for every saved binding.</example>
    public static InputEvent Deserialize(Variant savedBinding, Device device)
    {
        if (savedBinding.VariantType != Variant.Type.Dictionary)
        {
            return null;
        }
        var bindingData = savedBinding.AsGodotDictionary<string, Variant>();
        if (!bindingData.TryGetValue("type", out Variant typeVariant) || typeVariant.VariantType != Variant.Type.String)
        {
            return null;
        }
        InputEvent binding = null;
        switch (typeVariant.AsString())
        {
            case "key":
                int physicalKeycode = Savemanager.ReadInt(bindingData, "physicalKeycode", 0);
                int keycode = Savemanager.ReadInt(bindingData, "keycode", 0);
                if (IsRealKey(physicalKeycode))
                {
                    binding = new InputEventKey { PhysicalKeycode = (Key)physicalKeycode, Device = AllDevices };
                }
                else if (IsRealKey(keycode))
                {
                    binding = new InputEventKey { Keycode = (Key)keycode, Device = AllDevices };
                }
                break;
            case "mouse":
                int mouseButtonIndex = Savemanager.ReadInt(bindingData, "button", 0);
                if (mouseButtonIndex >= (int)MouseButton.Left && mouseButtonIndex <= (int)MouseButton.Xbutton2)
                {
                    binding = new InputEventMouseButton { ButtonIndex = (MouseButton)mouseButtonIndex, Device = AllDevices };
                }
                break;
            case "joyButton":
                int joyButtonIndex = Savemanager.ReadInt(bindingData, "button", -1);
                if (joyButtonIndex >= 0 && joyButtonIndex < (int)JoyButton.Max)
                {
                    binding = new InputEventJoypadButton { ButtonIndex = (JoyButton)joyButtonIndex, Device = AllDevices };
                }
                break;
            case "joyAxis":
                int axisIndex = Savemanager.ReadInt(bindingData, "axis", -1);
                int axisDirection = Savemanager.ReadInt(bindingData, "direction", 0);
                if (axisIndex >= 0 && axisIndex < (int)JoyAxis.Max && (axisDirection == 1 || axisDirection == -1))
                {
                    binding = new InputEventJoypadMotion { Axis = (JoyAxis)axisIndex, AxisValue = axisDirection, Device = AllDevices };
                }
                break;
        }
        if (binding == null || !BelongsTo(binding, device) || IsCancelBinding(binding))
        {
            return null;
        }
        return binding;
    }

    /// <summary>
    /// Checks whether a number is a key Godot knows, by checking that the key's name turns back into
    /// the same number. Rejects 0, unnamed and out-of-range codes, codes with modifier bits, and
    /// lowercase letters (Godot's letter keys are uppercase).
    /// </summary>
    /// <param name="keyCode">The key code read from a save file.</param>
    /// <returns>True if it is a real, named key.</returns>
    private static bool IsRealKey(int keyCode)
    {
        if (keyCode <= 0 || keyCode >= (int)Key.Unknown)
        {
            return false;
        }
        string keyName = OS.GetKeycodeString((Key)keyCode);
        return !string.IsNullOrEmpty(keyName) && OS.FindKeycodeFromString(keyName) == (Key)keyCode;
    }

    /// <summary>Checks whether a binding is the Escape key or the Start button, which are reserved for cancelling.</summary>
    /// <param name="binding">A binding.</param>
    /// <returns>True if it is Escape or Start.</returns>
    private static bool IsCancelBinding(InputEvent binding)
    {
        return binding switch
        {
            InputEventKey key => key.PhysicalKeycode == Key.Escape || key.Keycode == Key.Escape,
            InputEventJoypadButton button => button.ButtonIndex == JoyButton.Start,
            _ => false,
        };
    }
}
