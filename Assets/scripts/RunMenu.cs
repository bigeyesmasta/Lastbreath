using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class RunMenu : MonoBehaviour
{
    [SerializeField] private string arenaScene;
    [SerializeField] private TMP_Text highScoresText;
    [SerializeField] private Button playButton;

    private bool isLoading;

    private void OnEnable()
    {
        ShowScores();
        if (playButton == null)
            return;

        // Hook up the button here so you only have to drag it into the Inspector.
        playButton.onClick.AddListener(Play);
        TMP_Text label = playButton.GetComponentInChildren<TMP_Text>();
        if (label != null)
            label.text = RunHighScores.LastRunScore.HasValue ? "Play Again" : "Play";
    }

    private void OnDisable()
    {
        if (playButton != null)
            playButton.onClick.RemoveListener(Play);
    }

    private void ShowScores()
    {
        if (highScoresText == null)
            return;

        // Show the previous run even if it did not make the top five.
        var text = new StringBuilder();
        if (RunHighScores.LastRunScore is long lastScore)
            text.AppendLine($"Last run: {lastScore:N0}").AppendLine();

        text.AppendLine("High Scores");
        var scores = RunHighScores.Load();
        if (scores.Count == 0)
            text.Append("No scores yet");
        else
        {
            for (int index = 0; index < scores.Count; index++)
                text.AppendLine($"{index + 1}.  {scores[index]:N0}");
        }

        highScoresText.text = text.ToString();
    }

    private void Play()
    {
        if (isLoading)
            return;
        if (string.IsNullOrWhiteSpace(arenaScene) || !Application.CanStreamedLevelBeLoaded(arenaScene))
        {
            Debug.LogError("Set Arena Scene on Run Menu and add that scene to the active Build Profile's Scene List.", this);
            return;
        }

        // Ignore extra taps while Unity opens a fresh arena. Its score starts from zero.
        isLoading = true;
        playButton.interactable = false;
        Time.timeScale = 1f;
        SceneManager.LoadSceneAsync(arenaScene, LoadSceneMode.Single);
    }
}
