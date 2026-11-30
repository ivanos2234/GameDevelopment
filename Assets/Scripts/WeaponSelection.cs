using UnityEngine;

/// <summary>The weapons the player can swing on the chain.</summary>
public enum WeaponKind
{
    Shuriken = 0,
    Sword = 1,
}

/// <summary>
/// The weapon picked on the level select (saved between sessions), and the weapon actually in use during a level.
/// Scores, stars and unlocks are kept separately for each weapon (see <see cref="LevelProgress"/>).
/// </summary>
public static class WeaponSelection
{
    private const string SelectedKey = "Weapon.Selected";

    /// <summary>The weapon chosen in the menu.</summary>
    public static WeaponKind Current
    {
        get => (WeaponKind)Mathf.Clamp(PlayerPrefs.GetInt(SelectedKey, 0), 0, 1);
        set
        {
            PlayerPrefs.SetInt(SelectedKey, (int)value);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Set by <see cref="WeaponLoadout2D"/> while a level runs (it can differ from the menu choice when testing).</summary>
    public static WeaponKind? InPlay { get; set; }

    /// <summary>The weapon whose scores are read and written right now.</summary>
    public static WeaponKind ForScores => InPlay ?? Current;

    public static WeaponKind Next(WeaponKind weapon) => weapon == WeaponKind.Shuriken ? WeaponKind.Sword : WeaponKind.Shuriken;

    public static string DisplayName(WeaponKind weapon) => weapon == WeaponKind.Sword ? "SWORD" : "SHURIKEN";

    /// <summary>Save-key prefix. The shuriken keeps the original keys so existing progress stays with it.</summary>
    public static string SavePrefix(WeaponKind weapon) => weapon == WeaponKind.Shuriken ? "" : weapon + ".";
}
