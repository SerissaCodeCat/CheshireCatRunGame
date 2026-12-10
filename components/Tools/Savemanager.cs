using Godot;
/// <summary>
/// Autoloaded singleton that saves and loads the game. Every node in the <see cref="savableNodeGroup"/>
/// group provides a string SaveId property, a Save() method returning a dictionary that includes
/// "saveId", and a Load(dictionary) method returning bool. Saving writes one JSON line per node;
/// loading hands each line back to the node with the matching SaveId. Currently the level
/// (SubViewportContainer) and the player's health (UIControl) are saved.
/// </summary>
public partial class Savemanager : Node
{
    /// <summary>
    /// Singleton instance of the save manager, assigned when the node is ready.
    /// </summary>
    public static Savemanager instance { get; private set; }
    /// <summary>Root folder for save slots. user:// is used because res:// is read-only after the project is exported.</summary>
    private string savePath = "user://";
    /// <summary>Name of the single save file inside each slot folder.</summary>
    private string saveFileName = "save.json";
    /// <summary>Group whose nodes are saved and loaded. Nodes join it in their scene files.</summary>
    [Export]
    private string savableNodeGroup = "persistThroughSave";
    /// <summary>Key that saveable nodes must write in their Save() dictionary to identify themselves.</summary>
    private const string SaveIdKey = "saveId";
    /// <summary>Maps each SaveId to its live scene node. Rebuilt at the start of every load.</summary>
    private System.Collections.Generic.Dictionary<string, Node> SavedNodes = [];
    /// <summary>
    /// Stores the singleton reference and keeps the save manager running even while the tree is paused.
    /// </summary>
    public override void _Ready()
    {
        instance = this;
        // Keep processing while the game is paused so saving/loading stays available.
        ProcessMode = ProcessModeEnum.Always;
    }
    /// <summary>
    /// Serialises every node in the savable group to a JSON file for the given slot, one line per
    /// node, replacing any previous save in that slot. Nodes without a Save() method are skipped.
    /// Adapted from the Godot documentation:
    /// https://docs.godotengine.org/en/4.4/tutorials/io/saving_games.html
    /// </summary>
    /// <param name="slot">int; which save slot directory the save file is written into.</param>
    /// <example>Called by the pause menu's Save button: Savemanager.instance.SaveGame();</example>
    public void SaveGame(int slot = 1)
    {
        string saveDirectory = GetSaveDirectory(slot);
        string saveFilePath = GetFullSavePath(slot);
        // Create the slot directory (and any missing parents) before opening the file.
        Error saveDirectoryError = DirAccess.MakeDirRecursiveAbsolute(saveDirectory);
        if (saveDirectoryError != Error.Ok)
        {
            GD.PrintErr($"unable to locate or create save Dirrectory {saveDirectory}");
            return;
        }
        using var saveFile = FileAccess.Open(saveFilePath, FileAccess.ModeFlags.Write);
        if (saveFile == null)
        {
            GD.PrintErr($"Cannot find or create save file {saveFilePath}, with the error {FileAccess.GetOpenError()}");
            return;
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
    }
    /// <summary>
    /// Loads the save file for the given slot and hands each saved line back to its matching scene node.
    /// </summary>
    /// <param name="slot">int; which save slot directory the save file is read from.</param>
    /// <returns>bool; true if a save file was found and applied, false if there was nothing to load.</returns>
    /// <example>Called by the pause menu's Load button: if (Savemanager.instance.LoadGame()) { /* close the menu */ }</example>
    public bool LoadGame(int slot = 1)
    {
        string saveFilePath = GetFullSavePath(slot);
        if (!FileAccess.FileExists(saveFilePath))
        {
            GD.PrintErr($"no save file found at {saveFilePath}");
            return false;
        }
        MapSavableNodesById();
        ApplySaveFile(saveFilePath);
        return true;
    }
    /// <summary>
    /// Safely reads a whole number from a loaded save dictionary. JSON stores every number as a
    /// double, and a hand-edited or corrupt file can contain anything, so saveable nodes should
    /// read their values through this rather than indexing the dictionary directly.
    /// </summary>
    /// <param name="data">The dictionary passed to a node's Load() method.</param>
    /// <param name="key">The key to read.</param>
    /// <param name="fallback">Returned when the key is missing or not a finite number.</param>
    /// <returns>int; the stored value, or <paramref name="fallback"/>.</returns>
    /// <example>int health = Savemanager.ReadInt(data, "currentHealth", 3);</example>
    public static int ReadInt(Godot.Collections.Dictionary<string, Variant> data, string key, int fallback)
    {
        if (data.TryGetValue(key, out Variant value)
            && (value.VariantType == Variant.Type.Float || value.VariantType == Variant.Type.Int))
        {
            double number = value.AsDouble();
            if (double.IsFinite(number))
            {
                return (int)System.Math.Round(number);
            }
        }
        return fallback;
    }
    /// <summary>
    /// Builds the SaveId-to-node lookup from every node currently in the savable group.
    /// Nodes without a string 'SaveId' property or a 'Load' method are reported and skipped.
    /// </summary>
    private void MapSavableNodesById()
    {
        // Start fresh each load so nodes left over from a previous load (or a freed level) aren't matched.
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
    /// Reads a save file line by line and passes each JSON object to the node with the matching SaveId.
    /// </summary>
    /// <param name="saveFilePath">string; the full user:// path of the save file to read.</param>
    private void ApplySaveFile(string saveFilePath)
    {
        // The file's existence is checked in LoadGame, so Open is expected to succeed here.
        using var saveFile = FileAccess.Open(saveFilePath, FileAccess.ModeFlags.Read);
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
            string id = idVariant.AsString();
            // Remove the matched node so each saved line is only applied once.
            if (!SavedNodes.Remove(id, out Node target))
            {
                GD.PushWarning($"Save line {lineNumber}: no node with SaveId '{id}' in the current scene.");
                continue;
            }
            // The node returns false when it refuses the supplied data.
            if (!target.Call("Load", nodeData).AsBool())
            {
                GD.PrintErr($"Save line {lineNumber}: node '{id}' rejected its data.");
            }
        }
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