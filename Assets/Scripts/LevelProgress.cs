using UnityEngine;

/// <summary>
/// Saved per-level results (best time and stars), shared by the levels and the level select.
/// Each weapon has its own results and unlocks; the overloads without a weapon use <see cref="WeaponSelection.ForScores"/>.
/// </summary>
public static class LevelProgress
{
    private const string BestTimePrefix = "BestTime.";
    private const string StarsPrefix = "Stars.";

    private static string BestTimeKey(string scene, WeaponKind weapon) => WeaponSelection.SavePrefix(weapon) + BestTimePrefix + scene;
    private static string StarsKey(string scene, WeaponKind weapon) => WeaponSelection.SavePrefix(weapon) + StarsPrefix + scene;

    public static bool IsCompleted(string scene) => IsCompleted(scene, WeaponSelection.ForScores);
    public static float GetBestTime(string scene) => GetBestTime(scene, WeaponSelection.ForScores);
    public static int GetStars(string scene) => GetStars(scene, WeaponSelection.ForScores);

    public static bool IsCompleted(string scene, WeaponKind weapon) => PlayerPrefs.HasKey(BestTimeKey(scene, weapon));
    public static float GetBestTime(string scene, WeaponKind weapon) => PlayerPrefs.GetFloat(BestTimeKey(scene, weapon), -1f);
    public static int GetStars(string scene, WeaponKind weapon) => PlayerPrefs.GetInt(StarsKey(scene, weapon), 0);

    /// <summary>Stores a cleared run, keeping the best time and the most stars. Returns true for a new best time.</summary>
    public static bool RecordWin(string scene, float time, int stars) => RecordWin(scene, time, stars, WeaponSelection.ForScores);

    public static bool RecordWin(string scene, float time, int stars, WeaponKind weapon)
    {
        float best = GetBestTime(scene, weapon);
        bool newBest = best < 0f || time < best;
        if (newBest)
            PlayerPrefs.SetFloat(BestTimeKey(scene, weapon), time);
        if (stars > GetStars(scene, weapon))
            PlayerPrefs.SetInt(StarsKey(scene, weapon), stars);

        PlayerPrefs.Save();
        return newBest;
    }
}
