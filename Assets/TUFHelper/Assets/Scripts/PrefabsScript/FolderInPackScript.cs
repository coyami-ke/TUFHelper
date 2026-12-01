using DG.Tweening;
using TMPro;
using TUFHelper.ModScripts.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class FolderInPackScript : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Image backgroundImage, arrowImage;
    public TextMeshProUGUI folderNameText, itemsText;

    private PackTreeUIController _treeController;
    private PackItemNode _node;

    public void InitTreeController(PackTreeUIController controller, PackItemNode node)
    {
        _treeController = controller;
        _node = node;
        SyncArrowState(animated: false);
    }

    public void SetFolderInfo(PackItemNode node)
    {
        folderNameText.text = node.Name;
        itemsText.text = (node.Children != null ? node.Children.Count : 0) + " items";
    }

    public void SyncArrowState(bool animated)
    {
        float targetAngle = _node.IsExpanded ? 90f : 180f;
        Vector3 targetEuler = new Vector3(0f, 0f, targetAngle);

        arrowImage.rectTransform.DOKill();
        if (animated)
        {
            arrowImage.rectTransform.DORotate(targetEuler, 0.2f).SetEase(Ease.OutBack);
        }
        else
        {
            arrowImage.rectTransform.localEulerAngles = targetEuler;
        }
    }

    public void SetExpanded(bool expanded, bool animated = true)
    {
        if (_node == null) return;

        _node.IsExpanded = expanded;
        SyncArrowState(animated);
        _treeController?.UpdateLayout(animated);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_node == null) return;

        SetExpanded(!_node.IsExpanded, animated: true);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (backgroundImage == null) return;

        backgroundImage.DOKill();
        Color c = backgroundImage.color;
        c.a = 30f / 255f;
        backgroundImage.DOColor(c, 0.2f);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (backgroundImage == null) return;

        backgroundImage.DOKill();
        Color c = backgroundImage.color;
        c.a = 10f / 255f;
        backgroundImage.DOColor(c, 0.2f);
    }

    private void OnDestroy()
    {
        if (arrowImage != null) arrowImage.rectTransform.DOKill();
        if (backgroundImage != null) backgroundImage.DOKill();
    }
}