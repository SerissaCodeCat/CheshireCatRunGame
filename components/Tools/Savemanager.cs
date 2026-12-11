using Godot;
/// <summary>
/// Autoloaded singleton that saves and loads the game and starts new games. Every node in the <see cref="savableNodeGroup"/>
/// group provides a string SaveId property, a Save() method returning a dictionary that includes
/// "saveId", and a Load(dictionary) method returning bool. Saving writes one JSON line per node;
/// loading hands each line back to the node with the matching SaveId. Currently the level
/// (SubViewportContainer), the player's health (UIControl) and the settings (SettingsMenu) are saved.
/// The settings are also restored from the most recent save when the game launches. Nodes can also provide
/// DescribeSave(dictionary), returning text for the save slot list, and ResetForNewGame(), without
/// which they keep their current values when a new game starts. It also reads and writes settings
/// files shared by every slot, such as the display settings, and provides ReadInt / ReadDouble /
/// ReadBool for safely reading values back out of loaded data.
/// </summary>
public partial class Savemanager : Node
{
    // ---------- paths and lookup ----------
    /// <summary>
    /// Singleton instance of the save manager, assigned when the node is ready.
    /// </summary>
    public static Savemanager instance { get; private set; }
    /// <summary>Root folder for save slots. user:// is used because res:// is read-only after the project is exported.</summary>
    private string savePath = "user://";
    /// <summary>Name of the single save file inside each slot folder.</summary>
    private string saveFileName = "save.json";
    /// <summary>Group whose nodes are saved, loaded, and reset for a new game. Nodes join it in their scene files.</summary>
    [Export]
    private string savableNodeGroup = "persistThroughSave";
    /// <summary>Key that saveable nodes must write in their Save() dictionary to identify themselves.</summary>
    private const string SaveIdKey = "saveId";
    /// <summary>Maps each SaveId to its live scene node. Rebuilt every time a save is loaded or described.</summary>
    private System.Collections.Generic.Dictionary<string, Node> SavedNodes = [];
    /// <summary>
    /// Stores the singleton reference and keeps the save manager running even while the tree is paused.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        instance = this;
        // Keep processing while the game is paused so saving/loading stays available.
        ProcessMode = ProcessModeEnum.Always;
    }
    // ---------- save slots ----------
    /// <summary>
    /// Serialises every node in the savable group to a JSON file for the given slot, one line per
    /// node, replacing any previous save in that slot. Nodes without a Save() method are skipped.
    /// Adapted from the Godot documentation:
    /// https://docs.godotengine.org/en/4.4/tutorials/io/saving_games.html
    /// </summary>
    /// <param name="slot">int; which save slot directory the save file is written into.</param>
    /// <returns>bool; true if the save file was opened and written to, false if it could not be created. Errors part way through writing are not detected.</returns>
    /// <example>Called by the save / load screen: Savemanager.instance.SaveGame(2);</example>
    public bool SaveGame(int slot = 1)
    {
        string saveDirectory = GetSaveDirectory(slot);
        string saveFilePath = GetFullSavePath(slot);
        // Create the slot directory (and any missing parents) before opening the file.
        Error saveDirectoryError = DirAccess.MakeDirRecursiveAbsolute(saveDirectory);
        if (saveDirectoryError != Error.Ok)
        {
            GD.PrintErr($"unable to locate or create save Dirrectory {saveDirectory}");
            return false;
        }
        using var saveFile = FileAccess.Open(saveFilePath, FileAccess.ModeFlags.Write);
        if (saveFile == null)
        {
            GD.PrintErr($"Cannot find or create save file {saveFilePath}, with the error {FileAccess.GetOpenError()}");
            return false;
        }
        // Every node that asked to be persisted through a save.
        Godot.Collections.Array<Node> saveNodes = GetTree().GetNodesInGroup(savableNodeGroup);
        foreach (Node saveNode in saveNodes)
        {
            // Skip nodes that cannot provide their own save data.
            if (!saveNode.HasMethod("Save"))
            {
                GD.Print($"persistent node '{saveNode.Name}' is missing a Save() function, skipped");
                continue;
            }
            // Ask the node for its save data and append it to the file as one JSON line.
            Variant nodeData = saveNode.Call("Save");
            saveFile.StoreLine(Json.Stringify(nodeData));
        }
        GD.Print(OS.GetDataDir());
        return true;
    }
    /// <summary>
    /// Loads the save file for the given slot and hands each saved line back to its matching scene node.
    /// </summary>
    /// <param name="slot">int; which save slot directory the save file is read from.</param>
    /// <returns>bool; true if at least one node accepted its saved data, false if there was no save file or nothing in it was usable.</returns>
    /// <example>Called by the save / load screen: if (Savemanager.instance.LoadGame(2)) { /* close the menu */ }</example>
    public bool LoadGame(int slot = 1)
    {
        string saveFilePath = GetFullSavePath(slot);
        if (!FileAccess.FileExists(saveFilePath))
        {
            GD.PrintErr($"no save file found at {saveFilePath}");
            return false;
        }
        MapSavableNodesById();
        return ApplySaveFile(saveFilePath);
    }
    /// <summary>
    /// Starts a new game by calling ResetForNewGame() on every node in the savable group that has it.
    /// No save file is written or changed.
    /// </summary>
    /// <example>Called by the save / load screen when the player starts a new game from an empty slot.</example>
    public void StartNewGame()
    {
        foreach (Node node in GetTree().GetNodesInGroup(savableNodeGroup))
        {
            if (node.HasMethod("ResetForNewGame"))
            {
                node.Call("ResetForNewGame");
            }
        }
    }
    /// <summary>Checks whether a slot has a save file.</summary>
    /// <param name="slot">int; the save slot number.</param>
    /// <returns>bool; true if the slot has a save file, even one that can't be read.</returns>
    public bool SlotHasData(int slot)
    {
        return FileAccess.FileExists(GetFullSavePath(slot));
    }
    /// <summary>Gets when a slot was last saved, in the player's local time. Only meaningful if <see cref="SlotHasData"/>.</summary>
    /// <param name="slot">int; the save slot number.</param>
    /// <returns>DateTime; the save file's last modified time.</returns>
    public System.DateTime GetSlotSaveTime(int slot)
    {
        long unixTime = (long)FileAccess.GetModifiedTime(GetFullSavePath(slot));
        return System.DateTimeOffset.FromUnixTimeSeconds(unixTime).LocalDateTime;
    }
    /// <summary>
    /// Describes what is saved in a slot without loading it, by asking each node with a DescribeSave()
    /// method to describe its own saved data.
    /// </summary>
    /// <param name="slot">int; the save slot number.</param>
    /// <returns>string; text such as "Level 2  Health 2/3  Lives 3", or "" if nothing in the file could be read.</returns>
    public string DescribeSlot(int slot)
    {
        MapSavableNodesById();
        System.Collections.Generic.List<string> descriptions = [];
        foreach (var (_, id, nodeData) in ReadSaveFile(GetFullSavePath(slot)))
        {
            if (SavedNodes.TryGetValue(id, out Node node) && node.HasMethod("DescribeSave"))
            {
                descriptions.Add(node.Call("DescribeSave", nodeData).AsString());
            }
        }
        return string.Join("  ", descriptions);
    }
    // ---------- reading saved values ----------
    /// <summary>
    /// Safely reads a whole number from a loaded save dictionary. JSON stores every number as a
    /// double, and a hand-edited or corrupt file can contain anything, so saveable nodes should
    /// read their values through this rather than indexing the dictionary directly.
    /// </summary>
    /// <param name="data">The dictionary passed to a node's Load() or DescribeSave() method.</param>
    /// <param name="key">The key to read.</param>
    /// <param name="fallback">Returned when the key is missing, not a finite number, or too big to fit in an int.</param>
    /// <returns>int; the stored value, rounded to the nearest whole number, or <paramref name="fallback"/>.</returns>
    /// <example>int health = Savemanager.ReadInt(data, "currentHealth", 3);</example>
    public static int ReadInt(Godot.Collections.Dictionary<string, Variant> data, string key, int fallback)
    {
        if (data.TryGetValue(key, out Variant value)
            && (value.VariantType == Variant.Type.Float || value.VariantType == Variant.Type.Int))
        {
            double number = value.AsDouble();
            if (double.IsFinite(number) && number >= int.MinValue && number <= int.MaxValue)
            {
                return (int)System.Math.Round(number);
            }
        }
        return fallback;
    }
    /// <summary>
    /// Safely reads a number from a loaded save dictionary, like <see cref="ReadInt"/> but without rounding.
    /// </summary>
    /// <param name="data">The dictionary passed to a node's Load() or DescribeSave() method.</param>
    /// <param name="key">The key to read.</param>
    /// <param name="fallback">Returned when the key is missing or not a finite number.</param>
    /// <returns>double; the stored value, or <paramref name="fallback"/>.</returns>
    /// <example>double volume = Savemanager.ReadDouble(data, "masterVolume", 1.0);</example>
    public static double ReadDouble(Godot.Collections.Dictionary<string, Variant> data, string key, double fallback)
    {
        if (data.TryGetValue(key, out Variant value)
            && (value.VariantType == Variant.Type.Float || value.VariantType == Variant.Type.Int))
        {
            double number = value.AsDouble();
            if (double.IsFinite(number))
            {
                return number;
            }
        }
        return fallback;
    }
    /// <summary>Safely reads a true/false value from a loaded save dictionary, like <see cref="ReadInt"/>.</summary>
    /// <param name="data">The dictionary passed to a node's Load() method, or read from a settings file.</param>
    /// <param name="key">The key to read.</param>
    /// <param name="fallback">Returned when the key is missing or not true or false.</param>
    /// <returns>bool; the stored value, or <paramref name="fallback"/>.</returns>
    /// <example>bool fullscreen = Savemanager.ReadBool(data, "fullscreen", true);</example>
    public static bool ReadBool(Godot.Collections.Dictionary<string, Variant> data, string key, bool fallback)
    {
        if (data.TryGetValue(key, out Variant value) && value.VariantType == Variant.Type.Bool)
        {
            return value.AsBool();
        }
        return fallback;
    }
    // ---------- shared settings files ----------
    /// <summary>
    /// Writes a settings file that is shared by every save slot, such as the display settings, as
    /// indented JSON so it is easy to read and edit by hand. Replaces the file if it exists.
    /// </summary>
    /// <param name="fileName">string; the file name inside the save folder, e.g. "display_settings.json".</param>
    /// <param name="data">The settings to write.</param>
    /// <returns>bool; true if the file was written.</returns>
    /// <example>Called by SettingsMenu.hideAndDisableMenu() when a display setting changed: Savemanager.instance.WriteSettingsFile("display_settings.json", displaySettings);</example>
    public bool WriteSettingsFile(string fileName, Godot.Collections.Dictionary<string, Variant> data)
    {
        string filePath = savePath + fileName;
        using var file = FileAccess.Open(filePath, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PrintErr($"Cannot create settings file {filePath}, with the error {FileAccess.GetOpenError()}");
            return false;
        }
        file.StoreString(Json.Stringify(data, "\t"));
        return true;
    }
    /// <summary>Reads a settings file written by <see cref="WriteSettingsFile"/>.</summary>
    /// <param name="fileName">string; the file name inside the save folder.</param>
    /// <param name="data">The settings, or null if the file is missing or unreadable. Each value still needs checking, e.g. with <see cref="ReadBool"/>.</param>
    /// <returns>bool; true if the file exists and holds a JSON object.</returns>
    /// <example>Called by SettingsMenu at launch: if (Savemanager.instance.TryReadSettingsFile("display_settings.json", out var displaySettings)) { /* apply them */ }</example>
    public bool TryReadSettingsFile(string fileName, out Godot.Collections.Dictionary<string, Variant> data)
    {
        data = null;
        string filePath = savePath + fileName;
        if (!FileAccess.FileExists(filePath))
        {
            return false;
        }
        var json = new Json();
        if (json.Parse(FileAccess.GetFileAsString(filePath)) != Error.Ok)
        {
            GD.PrintErr($"Settings file {filePath}: JSON parse error on line {json.GetErrorLine()}: {json.GetErrorMessage()}");
            return false;
        }
        if (json.Data.VariantType != Variant.Type.Dictionary)
        {
            GD.PrintErr($"Settings file {filePath}: expected a JSON object, got {json.Data.VariantType}.");
            return false;
        }
        data = json.Data.AsGodotDictionary<string, Variant>();
        return true;
    }
    // ---------- most recent save ----------
    /// <summary>
    /// Finds the slot that was saved to most recently, by looking for slotN folders in the save
    /// folder that contain a save file and comparing their save files' modified times.
    /// </summary>
    /// <returns>int; the slot number, or -1 if there are no saves.</returns>
    /// <example>Called by <see cref="TryReadFromMostRecentSave"/>.</example>
    public int GetMostRecentSlot()
    {
        using var directory = DirAccess.Open(savePath);
        if (directory == null)
        {
            return -1;
        }
        int mostRecentSlot = -1;
        ulong mostRecentTime = 0;
        foreach (string folderName in directory.GetDirectories())
        {
            if (!folderName.StartsWith("slot") || !int.TryParse(folderName.Substring(4), out int slot) || !SlotHasData(slot))
            {
                continue;
            }
            ulong modifiedTime = FileAccess.GetModifiedTime(GetFullSavePath(slot));
            if (mostRecentSlot == -1 || modifiedTime > mostRecentTime)
            {
                mostRecentSlot = slot;
                mostRecentTime = modifiedTime;
            }
        }
        return mostRecentSlot;
    }
    /// <summary>
    /// Reads one node's saved data from the most recently saved slot, without loading anything else
    /// in it. Used to restore the settings when the game launches.
    /// </summary>
    /// <param name="saveId">string; the SaveId of the node whose data is wanted.</param>
    /// <param name="data">The node's saved dictionary, ready to pass to its Load() method, or null if not found.</param>
    /// <returns>bool; true if there is a save and it contains data for <paramref name="saveId"/>.</returns>
    /// <example>Called by SettingsMenu._Ready(): if (Savemanager.instance.TryReadFromMostRecentSave(SaveId, out var data)) { Load(data); }</example>
    public bool TryReadFromMostRecentSave(string saveId, out Godot.Collections.Dictionary<string, Variant> data)
    {
        data = null;
        int slot = GetMostRecentSlot();
        if (slot < 0)
        {
            return false;
        }
        foreach (var (_, id, nodeData) in ReadSaveFile(GetFullSavePath(slot)))
        {
            if (id == saveId)
            {
                data = nodeData;
                return true;
            }
        }
        return false;
    }
    // ---------- internal helpers ----------
    /// <summary>
    /// Builds the SaveId-to-node lookup from every node currently in the savable group.
    /// Nodes without a string 'SaveId' property are reported and skipped. A missing 'Load' method is
    /// only reported for those nodes; a node that has a SaveId is not checked for one.
    /// </summary>
    private void MapSavableNodesById()
    {
        // Start fresh each time so nodes left over from a previous call (or a freed level) aren't matched.
        SavedNodes.Clear();
        foreach (Node node in GetTree().GetNodesInGroup(savableNodeGroup))
        {
            // Get() returns a Nil variant when the property does not exist on the node.
            Variant idVariant = node.Get("SaveId");
            if (idVariant.VariantType != Variant.Type.String)
            {
                GD.PrintErr($"{node.GetPath()} needs a string 'SaveId' property");
                if (!node.HasMethod("Load"))
                {
                    GD.PrintErr($"{node.GetPath()} needs a 'Load' method.");
                }
                continue;
            }
            string nodeId = idVariant.AsString();
            // Store in a System dictionary so standard helpers like TryAdd/Remove are available.
            if (!SavedNodes.TryAdd(nodeId, node))
            {
                GD.PrintErr($"Duplicate SaveId '{nodeId}' on {node.GetPath()}; ignoring.");
            }
        }
    }
    /// <summary>
    /// Passes each saved line in a file to the node with the matching SaveId.
    /// </summary>
    /// <param name="saveFilePath">string; the full user:// path of the save file to read.</param>
    /// <returns>bool; true if at least one node accepted its data.</returns>
    private bool ApplySaveFile(string saveFilePath)
    {
        bool anyApplied = false;
        foreach (var (lineNumber, id, nodeData) in ReadSaveFile(saveFilePath))
        {
            // Remove the matched node so each saved line is only applied once.
            if (!SavedNodes.Remove(id, out Node target))
            {
                GD.PushWarning($"Save line {lineNumber}: no node with SaveId '{id}' in the current scene.");
                continue;
            }
            // The node returns false when it refuses the supplied data.
            if (target.Call("Load", nodeData).AsBool())
            {
                anyApplied = true;
            }
            else
            {
                GD.PrintErr($"Save line {lineNumber}: node '{id}' rejected its data.");
            }
        }
        return anyApplied;
    }
    /// <summary>
    /// Reads a save file line by line. Lines that aren't a JSON object with a string SaveId are reported and skipped.
    /// </summary>
    /// <param name="saveFilePath">string; the full user:// path of the save file to read.</param>
    /// <returns>The line number, SaveId and data of every usable line. Empty if the file can't be opened.</returns>
    private System.Collections.Generic.List<(int lineNumber, string id, Godot.Collections.Dictionary<string, Variant> nodeData)> ReadSaveFile(string saveFilePath)
    {
        System.Collections.Generic.List<(int, string, Godot.Collections.Dictionary<string, Variant>)> lines = [];
        using var saveFile = FileAccess.Open(saveFilePath, FileAccess.ModeFlags.Read);
        if (saveFile == null)
        {
            GD.PrintErr($"Cannot open save file {saveFilePath}, with the error {FileAccess.GetOpenError()}");
            return lines;
        }
        int lineNumber = 0;
        while (saveFile.GetPosition() < saveFile.GetLength())
        {
            string jsonString = saveFile.GetLine();
            lineNumber++;
            if (string.IsNullOrWhiteSpace(jsonString))
            {
                continue;
            }
            var json = new Json();
            if (json.Parse(jsonString) != Error.Ok)
            {
                GD.PrintErr($"Save line {lineNumber}: JSON parse error: {json.GetErrorMessage()}");
                continue;
            }
            if (json.Data.VariantType != Variant.Type.Dictionary)
            {
                GD.PrintErr($"Save line {lineNumber}: expected a JSON object, got {json.Data.VariantType}.");
                continue;
            }
            var nodeData = json.Data.AsGodotDictionary<string, Variant>();
            // Every saved line must carry a string SaveId so it can be routed to a node.
            if (!nodeData.TryGetValue(SaveIdKey, out Variant idVariant)
                || idVariant.VariantType != Variant.Type.String)
            {
                GD.PrintErr($"Save line {lineNumber}: missing or invalid '{SaveIdKey}'.");
                continue;
            }
            lines.Add((lineNumber, idVariant.AsString(), nodeData));
        }
        return lines;
    }
    /// <summary>
    /// Intended to delete the save file for the given slot. Not implemented yet: it does nothing.
    /// </summary>
    /// <param name="slot">int; which save slot to delete.</param>
    public void DeleteGame(int slot = 1)
    {
        //todo
    }
    /// <summary>
    /// Builds the full user:// path to the save file for a slot.
    /// </summary>
    /// <param name="slot">int; the save slot number.</param>
    /// <returns>string; the full path to the slot's save file.</returns>
    private string GetFullSavePath(int slot = 1)
    {
        return $"{savePath}slot{slot}/{saveFileName}";
    }
    /// <summary>
    /// Builds the user:// directory path for a save slot.
    /// </summary>
    /// <param name="slot">int; the save slot number.</param>
    /// <returns>string; the directory path that contains the slot's save file.</returns>
    private string GetSaveDirectory(int slot = 1)
    {
        return $"{savePath}slot{slot}";
    }
}