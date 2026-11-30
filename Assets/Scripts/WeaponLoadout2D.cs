using UnityEngine;

/// <summary>
/// Turns on the weapon picked on the level select and turns the other one off. Both weapons hang on the same
/// chain inside the PlayerRig; only the chosen one is active. Runs before the weapons wake up.
/// </summary>
[DefaultExecutionOrder(-500)]
public sealed class WeaponLoadout2D : MonoBehaviour
{
    public enum Choice
    {
        /// <summary>Use the weapon picked on the level select.</summary>
        MenuChoice,
        Shuriken,
        Sword,
    }

    [SerializeField, Tooltip("The spinning shuriken (the Saw object).")]
    private GameObject shuriken;
    [SerializeField, Tooltip("The sword object.")]
    private GameObject sword;
    [SerializeField, Tooltip("Testing: force a weapon in this scene. Results are saved for the weapon actually used.")]
    private Choice weaponOverride = Choice.MenuChoice;

    public WeaponKind Active { get; private set; }
    public GameObject ActiveWeapon => Active == WeaponKind.Sword ? sword : shuriken;

    private void Awake()
    {
        Active = weaponOverride switch
        {
            Choice.Shuriken => WeaponKind.Shuriken,
            Choice.Sword => WeaponKind.Sword,
            _ => WeaponSelection.Current,
        };
        if (Active == WeaponKind.Sword && sword == null)
            Active = WeaponKind.Shuriken;

        if (shuriken != null)
            shuriken.SetActive(Active == WeaponKind.Shuriken);
        if (sword != null)
            sword.SetActive(Active == WeaponKind.Sword);

        WeaponSelection.InPlay = Active;
    }

    private void OnDestroy()
    {
        if (WeaponSelection.InPlay == Active)
            WeaponSelection.InPlay = null;
    }
}
