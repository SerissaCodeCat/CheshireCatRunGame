using Godot;
using System.Collections.Generic;

/// <summary>
/// The in-game HUD: health pips and the slingshot energy bar. It also owns the player's health,
/// max health and lives, and handles losing a life and respawning. Its health is saved and loaded
/// through the <see cref="Savemanager"/>.
/// </summary>
public partial class UIControl : Control
{
    // ---------- HUD elements ----------
    /// <summary>The fill image of each health pip, in order; a pip is shown full while its index is below the current health.</summary>
    private List<TextureRect> HealthPipFills;
    /// <summary>The energy bar's fill image. Its width shows the slingshot's charge: empty just after firing, growing back to full as it recharges.</summary>
    private TextureRect EnergyBarFill;
    /// <summary>Height of the energy bar fill, in pixels.</summary>
    private const float EnergyBarHeight = 12.0f;
    /// <summary>Full width of the energy bar fill, in pixels.</summary>
    private const float EnergyBarMaxLength = 130.0f;
    /// <summary>Working size for the energy bar fill, recalculated by <see cref="SetEnergyPercentageTo"/>.</summary>
    private Vector2 energyBarFillSize = new Vector2(EnergyBarMaxLength, EnergyBarHeight);
    // ---------- health and lives ----------
    /// <summary>Health and max health at the start of a new game.</summary>
    private const int StartingHealth = 3;
    /// <summary>Lives at the start of a new game.</summary>
    private const int StartingLifeCount = 3;
    /// <summary>The player's current health.</summary>
    private int currentHealth = StartingHealth;
    /// <summary>The player's maximum health. Healing can't go above it, and a lost life refills health to it.</summary>
    private int currentMaxHealth = StartingHealth;
    /// <summary>Lives remaining. Losing all health with lives at 0 or more respawns the player; below 0 is game over.</summary>
    private int currentLifeCount = StartingLifeCount;
    /// <summary>
    /// Health the player had when they entered the current level. This, not the live health, is
    /// what gets saved, so a save always restores the player to the start of the level they saved on.
    /// </summary>
    private int healthOnLevelEntry = StartingHealth;
    /// <summary>
    /// Godot lifecycle callback. Registers with <see cref="MessageManager"/>, caches the health pips
    /// and energy bar, and draws their starting values.
    /// </summary>
    /// <example>
    /// Called automatically by the Godot engine when this node enters the scene tree.
    /// It is not intended to be called directly from other scripts.
    /// </example>
    public override void _Ready()
    {
        MessageManager.instance.AddUIControlToMessageManager(this);

        HealthPipFills =
        [
            //health pips must be added in order.
            GetNode<TextureRect>($"HealthPipOne/HealthPipOneFill"),
            GetNode<TextureRect>($"HealthPipTwo/HealthPipTwoFill"),
            GetNode<TextureRect>($"HealthPipThree/HealthPipThreeFill"),
        ];

        EnergyBarFill = GetNode<TextureRect>($"EnergyBarFill");
        SetEnergyPercentageTo(MessageManager.instance.GetbulletTimePercentageOfPlayer());
        SetHealthTo(currentHealth);
    }

    // ---------- save / load ----------
    /// <summary>Identifies this node to the <see cref="Savemanager"/> so its saved data is routed back here on load.</summary>
    public string SaveId => "playerHealth";
    /// <summary>
    /// Collects the player's health for the <see cref="Savemanager"/>. Health is the value from when
    /// the current level was entered; max health and lives are their current values.
    /// </summary>
    /// <returns>A dictionary holding this node's SaveId, health on level entry, max health, and lives.</returns>
    /// <example>Called by Savemanager.SaveGame() on every node in the persistThroughSave group.</example>
    public Godot.Collections.Dictionary<string, Variant> Save()
    {
        // Savemanager turns this dictionary into JSON. Health is the level-entry snapshot.
        return new Godot.Collections.Dictionary<string, Variant>()
        {
                { "saveId", SaveId },
                { "currentHealth", healthOnLevelEntry},
                { "currentMaxHealth", currentMaxHealth},
                { "currentLifeCount", currentLifeCount}
        };
    }
    /// <summary>
    /// Restores health, max health and lives from a save file, then refreshes the health pips.
    /// Missing or invalid values keep their current value. Max health is clamped to between 1 and the
    /// number of health pips, health to between 1 and max health, and lives to 0 or more.
    /// </summary>
    /// <param name="data">A dictionary previously produced by <see cref="Save"/>.</param>
    /// <returns>Always true; bad values are clamped rather than rejected.</returns>
    /// <example>Called by Savemanager.LoadGame() with the line saved under the "playerHealth" SaveId.</example>
    public bool Load(Godot.Collections.Dictionary<string, Variant> data)
    {
        // Max health can't be more than the HUD has pips to show it.
        currentMaxHealth = Mathf.Clamp(Savemanager.ReadInt(data, "currentMaxHealth", currentMaxHealth), 1, HealthPipFills.Count);
        currentHealth = Mathf.Clamp(Savemanager.ReadInt(data, "currentHealth", currentHealth), 1, currentMaxHealth);
        currentLifeCount = Mathf.Max(0, Savemanager.ReadInt(data, "currentLifeCount", currentLifeCount));
        SetHealthTo(currentHealth);
        return true;
    }
    /// <summary>Describes this node's saved data for the save slot list.</summary>
    /// <param name="data">A dictionary previously produced by <see cref="Save"/>.</param>
    /// <returns>Text such as "Health 2/3  Lives 3".</returns>
    /// <example>Called by Savemanager.DescribeSlot() when the save / load screen opens.</example>
    public string DescribeSave(Godot.Collections.Dictionary<string, Variant> data)
    {
        int health = Savemanager.ReadInt(data, "currentHealth", 0);
        int maxHealth = Savemanager.ReadInt(data, "currentMaxHealth", 0);
        int lives = Savemanager.ReadInt(data, "currentLifeCount", 0);
        return $"Health {health}/{maxHealth}  Lives {lives}";
    }
    /// <summary>Puts health, max health and lives back to their starting values and refreshes the health pips. The level-entry snapshot is updated when the first level loads.</summary>
    /// <example>Called by Savemanager.StartNewGame() on every node in the persistThroughSave group.</example>
    public void ResetForNewGame()
    {
        currentMaxHealth = StartingHealth;
        currentHealth = StartingHealth;
        currentLifeCount = StartingLifeCount;
        SetHealthTo(currentHealth);
    }
    /// <summary>
    /// Records the player's current health as their health on entering the level. Only updates the
    /// in-memory snapshot; nothing is written to disk until the player saves to a slot, so an unsaved
    /// run never overwrites the health in their save file.
    /// </summary>
    /// <example>Called through MessageManager.SnapshotPlayerHealthOnLevelEntry() each time a level finishes loading.</example>
    public void SnapshotHealthOnLevelEntry()
    {
        healthOnLevelEntry = currentHealth;
    }
    /// <summary>Shows the first <paramref name="incomingHealth"/> pips as full and the rest as empty. Does not change the stored health.</summary>
    /// <param name="incomingHealth">Number of pips to show as full.</param>
    public void SetHealthTo(int incomingHealth)
    {
        GD.Print("HealthPipFill Count: " + HealthPipFills.Count);
        for (int pipIndex = 0; pipIndex < HealthPipFills.Count; pipIndex++)
        {
            if (pipIndex < incomingHealth)
            {
                // This pip is within the player's health, so show it full.
                HealthPipFills[pipIndex].Visible = true;
            }
            else
            {
                // This pip is above the player's health, so show it empty.
                HealthPipFills[pipIndex].Visible = false;
            }
        }
    }
    /// <summary>
    /// Resizes the energy bar fill to show the slingshot's charge: a remaining cooldown of 0 shows a
    /// full-width fill, and 1 shows none.
    /// </summary>
    /// <param name="incomingPercentageDecimal">Remaining slingshot cooldown, from 0.0 (ready) to 1.0 (just fired).</param>
    /// <example>Called whenever the cooldown changes, through MessageManager.instance.SendEnegyPercentageTotalToUI(percentage);</example>
    public void SetEnergyPercentageTo(double incomingPercentageDecimal)
    {
        if (incomingPercentageDecimal != 0.0d)
        {
            energyBarFillSize = new Vector2(EnergyBarMaxLength - (float)(EnergyBarMaxLength * incomingPercentageDecimal), EnergyBarHeight);
        }
        else
        {
            energyBarFillSize = new Vector2(EnergyBarMaxLength, EnergyBarHeight);
        }
        EnergyBarFill.SetSize(energyBarFillSize, true);
    }
    /// <summary>Heals the player, up to their max health, and updates the pips. Nothing calls it yet.</summary>
    /// <param name="healingAmount">Amount to heal. Defaults to 1.</param>
    public void IncreaseCurrentHealthBy(int healingAmount = 1)
    {
        currentHealth += healingAmount;
        if(currentHealth > currentMaxHealth)
        {
            currentHealth = currentMaxHealth;
        }
        SetHealthTo(currentHealth);
    }
    /// <summary>
    /// Damages the player and updates the pips. If health reaches 0 a life is lost; if lives remain
    /// (0 or more) the player is sent back to their spawn point with full health.
    /// </summary>
    /// <param name="damageAmount">Amount of damage. Defaults to 1.</param>
    /// <example>Called when the player is hit, through MessageManager.instance.DecreaseUICurrentHealthBy(damage);</example>
    public void DecreaseCurrentHealthBy(int damageAmount = 1)
    {
        currentHealth -= damageAmount;
        if (currentHealth > 0)
        {
            SetHealthTo(currentHealth);
        }
        else
        {
            DecrementLifeCount();
            if (currentLifeCount >= 0)
            {
                MessageManager.instance.ResetPlayerToSpawnPosition();
                currentHealth = currentMaxHealth;
                SetHealthTo(currentHealth);
            }
        }
    }
    /// <summary>Removes all of the player's health, costing them a life.</summary>
    /// <example>Called by kill zones and instant-kill enemies, through MessageManager.instance.KillPlayer();</example>
    public void KillPlayer()
    {
        DecreaseCurrentHealthBy(currentMaxHealth);
    }
    /// <summary>Takes away one life. Going below 0 prints a message; there is no game over screen yet.</summary>
    public void DecrementLifeCount()
    {
        currentLifeCount --;
        if (currentLifeCount < 0 )
        {
            GD.Print("PLAYERR IS DEAD DEAD!");
            //TODO Game Over Screen
        }
    }
    /// <summary>Gives the player one extra life. Nothing calls it yet.</summary>
    public void IncrementLifeCount()
    {
        currentLifeCount ++;
    }
}
