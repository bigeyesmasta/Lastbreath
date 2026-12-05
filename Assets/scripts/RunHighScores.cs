using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public static class RunHighScores
{
    public const int MaxScores = 5;
    private const string ScoresKey = "LastBreath.HighScores.v1";

    public static long? LastRunScore { get; private set; }

    // Clear the last-run message when a fresh game session starts.
    // The high score table stays saved on this device.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearLastRun()
    {
        LastRunScore = null;
    }

    public static List<long> Load()
    {
        var scores = new List<long>(MaxScores);
        string savedScores = PlayerPrefs.GetString(ScoresKey, string.Empty);
        foreach (string entry in savedScores.Split(','))
        {
            if (long.TryParse(entry, NumberStyles.None, CultureInfo.InvariantCulture, out long score) && score > 0)
                scores.Add(score);
        }

        SortAndTrim(scores);
        return scores;
    }

    public static void RecordRun(long score)
    {
        LastRunScore = score;
        if (score <= 0)
            return;

        // Add this run to the saved list, keep only the best five, then save them.
        // PlayerPrefs keeps the list when you close and reopen the game.
        List<long> scores = Load();
        scores.Add(score);
        SortAndTrim(scores);
        PlayerPrefs.SetString(ScoresKey, string.Join(",", scores.ConvertAll(value =>
            value.ToString(CultureInfo.InvariantCulture))));
        PlayerPrefs.Save();
    }

    private static void SortAndTrim(List<long> scores)
    {
        scores.Sort((first, second) => second.CompareTo(first));
        if (scores.Count > MaxScores)
            scores.RemoveRange(MaxScores, scores.Count - MaxScores);
    }
}
