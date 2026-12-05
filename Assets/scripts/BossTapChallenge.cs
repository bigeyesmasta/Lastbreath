using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class BossTapChallenge : MonoBehaviour
{
    [SerializeField] private RectTransform tapArea;
    [SerializeField] private Button circleButton;
    [SerializeField, Min(0)] private int circlesPerChallenge;
    [SerializeField, Min(0f)] private float secondsPerCircle;
    [SerializeField, Min(0f)] private float edgePadding;

    public bool IsReady => isActiveAndEnabled && tapArea != null && circleButton != null
        && circleButton.transform.parent == tapArea && tapArea.gameObject.activeInHierarchy
        && circlesPerChallenge > 0 && secondsPerCircle > 0f;

    private Action<bool> resolve;
    private int circlesLeft;
    private float circleEndsAt;

    private void Awake()
    {
        if (circleButton == null)
            return;

        circleButton.onClick.AddListener(TapCircle);
        circleButton.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (circleButton != null)
            circleButton.onClick.RemoveListener(TapCircle);
    }

    private void OnDisable()
    {
        if (resolve != null)
            Finish(false);
    }

    public bool Begin(Action<bool> onResolved)
    {
        if (!IsReady || resolve != null || onResolved == null)
            return false;

        resolve = onResolved;
        circlesLeft = circlesPerChallenge;
        ShowNextCircle();
        return true;
    }

    public void Cancel(Action<bool> onResolved)
    {
        if (resolve == null || resolve != onResolved)
            return;

        resolve = null;
        if (circleButton != null)
            circleButton.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (resolve != null && Time.time >= circleEndsAt)
            Finish(false);
    }

    private void TapCircle()
    {
        if (resolve == null)
            return;
        if (Time.time >= circleEndsAt)
        {
            Finish(false);
            return;
        }

        circlesLeft--;
        if (circlesLeft <= 0)
            Finish(true);
        else
            ShowNextCircle();
    }

    private void ShowNextCircle()
    {
        // Reuse one button and move it within the play area. Subtract its size
        // and some padding so the circle stays fully on screen.
        RectTransform circle = (RectTransform)circleButton.transform;
        circle.anchorMin = circle.anchorMax = circle.pivot = new Vector2(0.5f, 0.5f);
        float xLimit = Mathf.Max(0f, (tapArea.rect.width - circle.rect.width) * 0.5f - edgePadding);
        float yLimit = Mathf.Max(0f, (tapArea.rect.height - circle.rect.height) * 0.5f - edgePadding);
        circle.anchoredPosition = new Vector2(UnityEngine.Random.Range(-xLimit, xLimit),
            UnityEngine.Random.Range(-yLimit, yLimit));
        circleEndsAt = Time.time + secondsPerCircle;
        circleButton.gameObject.SetActive(true);
    }

    private void Finish(bool completed)
    {
        Action<bool> onResolved = resolve;
        resolve = null;
        if (circleButton != null)
            circleButton.gameObject.SetActive(false);
        onResolved(completed);
    }
}
