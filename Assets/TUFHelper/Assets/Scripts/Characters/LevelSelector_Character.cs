using UnityEngine;
using UnityEngine.UI;

public class LevelSelector_Character : MonoBehaviour
{
    public Sprite[] frames;
    public Image image;
    public float bpm = 120f;

    private int currentIndex;
    private int direction = 1;
    private float timer;

    private void Awake()
    {
        ApplyFrame();
    }

    private void OnEnable()
    {
        currentIndex = 0;
        direction = 1;
        timer = 0f;
        ApplyFrame();
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0 || image == null || bpm <= 0f)
            return;

        if (frames.Length == 1)
        {
            currentIndex = 0;
            ApplyFrame();
            return;
        }

        float stepInterval = 60f / bpm;
        timer += Time.deltaTime;

        while (timer >= stepInterval)
        {
            timer -= stepInterval;

            int nextIndex = currentIndex + direction;
            if (nextIndex >= frames.Length)
            {
                direction = -1;
                nextIndex = frames.Length - 2;
            }
            else if (nextIndex < 0)
            {
                direction = 1;
                nextIndex = 1;
            }

            currentIndex = nextIndex;
            ApplyFrame();
        }
    }

    private void ApplyFrame()
    {
        if (image != null && frames != null && currentIndex >= 0 && currentIndex < frames.Length)
        {
            image.sprite = frames[currentIndex];
        }
    }
}