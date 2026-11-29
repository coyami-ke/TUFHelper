using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DG.Tweening;
using TUFHelper;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SpecialDifficultiesUI : MonoBehaviour, IPointerClickHandler
{
    public class SpecialDifficultiesArgs : EventArgs
    {
        public string[] Selected { get; }
        public SpecialDifficultiesArgs(string[] selected)
        {
            Selected = selected;
        }
    }

    public event EventHandler<SpecialDifficultiesArgs> Changed;

    public Image arrowImage, backgroundImage;
    public RectTransform menuTransform;

    public Toggle unrankedToggle, minus2Toggle, minus21Toggle, p0Toggle;

    public float maxHeight;

    private readonly Color selectedColor = new(165f / 255, 183f / 255, 255f / 255, 30f / 255f);
    private readonly Color unselectedColor = new(165f / 255, 183f / 255, 255f / 255, 20f / 255f);
    private const float selectedRotation = -90;
    private const float unselectedRotation = 90;

    private Dictionary<string, Toggle> toggleMap;

    private bool _isSelected = false;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            AnimateDropdown(value);
        }
    }

    private void Start()
    {
        menuTransform.sizeDelta = new(menuTransform.sizeDelta.x, 0);
        toggleMap = new Dictionary<string, Toggle>
        {
            { "Unranked", unrankedToggle },
            { "Censored", minus2Toggle },
            { "Impossible", minus21Toggle },
            { "P0", p0Toggle },
        };

        foreach (var kvp in toggleMap)
        {
            string key = kvp.Key;
            Toggle toggle = kvp.Value;

            toggle.isOn = Main.Setting.SelectedSpecialDiffs.Contains(key);
            toggle.onValueChanged.AddListener(_ =>  UpdateLevelList());
        }

        IsSelected = false; 
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        IsSelected = !IsSelected;
    }

    private void AnimateDropdown(bool show)
    {
        if (backgroundImage != null)
        {
            backgroundImage.DOKill();
            backgroundImage.DOColor(show ? selectedColor : unselectedColor, 0.4f).SetEase(Ease.OutExpo);
        }

        if (arrowImage.rectTransform != null)
        {
            arrowImage.rectTransform.DOKill();
            arrowImage.rectTransform.DORotate(new Vector3(0f, 0f, show ? selectedRotation : unselectedRotation), 0.4f)
                .SetEase(Ease.OutExpo);
        }

        if (menuTransform != null)
        {
            menuTransform.DOKill();

            if (show)
            {
                menuTransform.gameObject.SetActive(true);
            }

            float targetHeight = show ? maxHeight : 0f;
            var tween = menuTransform
                .DOSizeDelta(new Vector2(menuTransform.sizeDelta.x, targetHeight), 0.4f)
                .SetEase(Ease.OutExpo);

            if (!show)
            {
                tween.OnComplete(() =>
                {
                    if (menuTransform != null)
                    {
                        menuTransform.gameObject.SetActive(false);
                    }
                });
            }
        }
    }

    public void UpdateLevelList()
    {
        var selectedDiffs = toggleMap
            .Where(kvp => kvp.Value.isOn)
            .Select(kvp => kvp.Key)
            .ToList();

        Changed?.Invoke(this, new(selectedDiffs.ToArray()));
    }
}
