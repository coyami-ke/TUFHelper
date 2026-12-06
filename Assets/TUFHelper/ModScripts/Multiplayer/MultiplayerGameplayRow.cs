using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerGameplayRow : MonoBehaviour
    {
        private IngamerankPrefabScript row;
        private MultiplayerAvatar avatar;
        private Image deathIcon;
        private RectTransform scoreRect;
        private Vector2 scorePosition, scoreSize;
        private int lastMisses = -1;
        private float pulseAt = -10;
        private bool scoring;
        private string profileId, profileUrl;
        public void Bind(IngamerankPrefabScript value)
        {
            row = value; scoreRect = row.scoreText.rectTransform; scorePosition = scoreRect.anchoredPosition; scoreSize = scoreRect.sizeDelta;
            var frame = row.gradeImage; frame.sprite = MultiplayerGameplaySprites.Circle; frame.color = Color.white;
            frame.rectTransform.sizeDelta = new Vector2(32, 32);
            var mask = frame.GetComponent<Mask>() ?? frame.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = false;
            var photo = new GameObject("Circular TUF profile", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            photo.transform.SetParent(frame.transform, false); var rect = photo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            row.gradeImage = photo.GetComponent<Image>(); avatar = MultiplayerAvatar.Attach(row.gradeImage);
            var icon = new GameObject("TUFPlay death pulse", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            icon.transform.SetParent(scoreRect.parent, false); var iconRect = icon.GetComponent<RectTransform>();
            iconRect.anchorMin = scoreRect.anchorMin; iconRect.anchorMax = scoreRect.anchorMax; iconRect.pivot = scoreRect.pivot;
            iconRect.anchoredPosition = scorePosition + new Vector2(-scoreSize.x / 2 + 7, 0); iconRect.sizeDelta = new Vector2(14, 17);
            deathIcon = icon.GetComponent<Image>(); deathIcon.sprite = MultiplayerGameplaySprites.Skull; deathIcon.preserveAspect = true; deathIcon.raycastTarget = false;
            deathIcon.gameObject.SetActive(false);
        }
        public void Set(MultiplayerPlayer player, bool showScore)
        {
            if (profileId != player.TufId || profileUrl != player.AvatarUrl)
            { profileId = player.TufId; profileUrl = player.AvatarUrl; avatar.SetProfile(profileId, profileUrl); }
            scoring = showScore;
            if (showScore && lastMisses >= 0 && player.Misses > lastMisses) pulseAt = Time.unscaledTime;
            lastMisses = player.Misses;
            deathIcon.gameObject.SetActive(showScore);
            scoreRect.anchoredPosition = scorePosition + (showScore ? new Vector2(9, 0) : Vector2.zero);
            scoreRect.sizeDelta = scoreSize - (showScore ? new Vector2(18, 0) : Vector2.zero);
            row.scoreText.text = showScore ? player.Misses.ToString() : player.Result;
            ApplyPulse();
        }
        private void LateUpdate() => ApplyPulse();
        private void ApplyPulse()
        {
            if (deathIcon == null || !scoring) return;
            var elapsed = Mathf.Max(0, Time.unscaledTime - pulseAt);
            var scale = MultiplayerDeathPulse.Scale(elapsed);
            deathIcon.rectTransform.localScale = new Vector3(scale, scale, 1);
            var cool = new Color(.96f, .97f, 1, .95f);
            deathIcon.color = Color.Lerp(new Color(1, .56f, .56f, 1), cool, MultiplayerDeathPulse.Fade(elapsed));
            row.scoreText.color = cool;
        }
    }
}
