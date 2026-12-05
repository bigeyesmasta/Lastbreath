using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public class RunScore : MonoBehaviour
{
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text comboText;

    public long Score { get; private set; }
    public int Combo { get; private set; }

    private void OnEnable()
    {
        // A new arena scene has a new score counter, starting at zero.
        // Show its current values as soon as this component is enabled.
        RefreshDisplay();
    }

    public void AddKill()
    {
        // Add one point plus the combo you had before the kill.
        // The new combo will give an extra point on the next kill.
        Score += 1L + Combo;
        Combo++;
        RefreshDisplay();
    }

    public void BreakCombo()
    {
        // A miss ends the streak. The points you already earned stay on the scoreboard.
        if (Combo == 0)
            return;

        Combo = 0;
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (scoreText != null)
            scoreText.text = $"Score: {Score}";
        if (comboText != null)
            comboText.text = $"Combo: {Combo}";
    }
}
