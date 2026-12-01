using System.Collections.Generic;
using DG.Tweening;
using TUFHelper.ModScripts.Json;
using UnityEngine;
using UnityEngine.UI;

public class PackTreeUIController : MonoBehaviour
{
    private struct VisibleRowEntry
    {
        public PackItemNode Node;
        public RectTransform Rect;
        public CanvasGroup CanvasGroup;
        public float TopY;
        public float Height;
        public float ParentTopY;
    }

    public GameObject folderPrefab;
    public GameObject levelPrefab;
    public GameObject textBlockPrefab;
    public RectTransform rootContainer;
    public RectTransform treeViewport;
    public ScrollRect scrollRect;

    private const float ItemHeight = 75f;
    private const float TextBlockHeight = 100f;
    private const float TextBlockBlankHeight = 50f;
    private const float IndentWidth = 24f;
    private const float AnimationDuration = 0.25f;
    private const float CullBuffer = ItemHeight * 2f;

    private List<PackItemNode> _rootNodes = new();
    private readonly List<VisibleRowEntry> _visibleRows = new();
    private float _totalContentHeight;

    private void Awake()
    {
        if (scrollRect == null && treeViewport != null)
        {
            scrollRect = treeViewport.GetComponentInParent<ScrollRect>();
        }
        if (scrollRect == null && rootContainer != null)
        {
            scrollRect = rootContainer.GetComponentInParent<ScrollRect>();
        }

        if (scrollRect != null)
        {
            scrollRect.onValueChanged.AddListener(OnScrollChanged);
        }
    }

    private void OnDestroy()
    {
        if (scrollRect != null)
        {
            scrollRect.onValueChanged.RemoveListener(OnScrollChanged);
        }
    }

    private float GetNodeHeight(PackItemNode node)
    {
        if (node == null) return ItemHeight;

        if (node.IsFolder || node.IsLevel)
            return ItemHeight;

        bool isBlank = string.IsNullOrWhiteSpace(node.Description);
        return isBlank ? TextBlockBlankHeight : TextBlockHeight;
    }

    public void BuildTree(List<PackItemNode> rootNodes, string packId, int? autoSelectLevelId = null)
    {
        bool expandAllForders = autoSelectLevelId == null;
        ClearTree();
        _rootNodes = rootNodes ?? new List<PackItemNode>();

        if (expandAllForders)
        {
            SetAllFoldersExpanded(_rootNodes, true);
        }

        foreach (var node in _rootNodes)
        {
            InstantiateNodeRecursive(node, depth: 0, packId: packId, parent: null);
        }

        if (autoSelectLevelId != null)
        {
            ExpandAndScrollToNode(autoSelectLevelId.Value);
        }
        else
        {
            UpdateLayout(animated: false);
        }
    }

    private void SetAllFoldersExpanded(List<PackItemNode> nodes, bool expanded)
    {
        foreach (var node in nodes)
        {
            if (node.IsFolder)
            {
                node.IsExpanded = expanded;
                if (node.Children != null)
                {
                    SetAllFoldersExpanded(node.Children, expanded);
                }
            }
        }
    }

    private void InstantiateNodeRecursive(PackItemNode node, int depth, string packId, PackItemNode parent)
    {
        if (node == null) return;

        node.Parent = parent;
        GameObject go;

        if (node.IsFolder)
        {
            go = Instantiate(folderPrefab, rootContainer, false);
            FolderInPackScript folderScript = go.GetComponent<FolderInPackScript>();
            folderScript.SetFolderInfo(node);
            folderScript.InitTreeController(this, node);
            node.SpawnedUIScript = folderScript;
            folderScript.SyncArrowState(animated: false);
        }
        else if (node.IsLevel)
        {
            go = Instantiate(levelPrefab, rootContainer, false);
            LevelInPackScript levelScript = go.GetComponent<LevelInPackScript>();
            levelScript.SetLevelInfo(node, packId);
            node.SpawnedUIScript = levelScript;
        }
        else
        {
            go = Instantiate(textBlockPrefab, rootContainer, false);
            TextBlockInPackScript textBlockScript = go.GetComponent<TextBlockInPackScript>();
            textBlockScript.SetTextBlockInfo(node);
            node.SpawnedUIScript = textBlockScript;
        }

        RectTransform rect = go.GetComponent<RectTransform>();
        float height = GetNodeHeight(node);

        rect.offsetMin = new Vector2(depth * IndentWidth, rect.offsetMin.y);
        rect.offsetMax = new Vector2(0f, rect.offsetMax.y);
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);

        if (!go.TryGetComponent<CanvasGroup>(out _))
        {
            go.AddComponent<CanvasGroup>();
        }

        if (node.IsFolder && node.Children != null)
        {
            foreach (var child in node.Children)
            {
                InstantiateNodeRecursive(child, depth + 1, packId, node);
            }
        }
    }

    public void ExpandAndScrollToNode(int targetId)
    {
        PackItemNode targetNode = FindNodeById(_rootNodes, targetId);
        if (targetNode == null)
        {
            UpdateLayout(animated: false);
            return;
        }

        PackItemNode currentParent = targetNode.Parent;
        while (currentParent != null)
        {
            currentParent.IsExpanded = true;
            currentParent = currentParent.Parent;
        }

        UpdateLayout(animated: false);

        if (targetNode.SpawnedUIScript != null && treeViewport != null && rootContainer != null)
        {
            RectTransform targetRect = targetNode.SpawnedUIScript.GetComponent<RectTransform>();
            float targetY = Mathf.Abs(targetRect.anchoredPosition.y);
            float viewportHeight = treeViewport.rect.height;
            float maxScroll = Mathf.Max(0f, _totalContentHeight - viewportHeight);

            float scrollPosY = Mathf.Clamp(
                targetY - (viewportHeight * 0.5f) + (GetNodeHeight(targetNode) * 0.5f),
                0f,
                maxScroll
            );

            rootContainer.DOKill();
            rootContainer.DOAnchorPosY(scrollPosY, AnimationDuration)
                .SetEase(Ease.OutCubic)
                .OnUpdate(() => RefreshViewportVirtualization(scrollPosY));
        }
    }

    private PackItemNode FindNodeById(List<PackItemNode> nodes, int targetId)
    {
        if (nodes == null) return null;

        foreach (var node in nodes)
        {
            if (node.Id == targetId) return node;

            if (node.IsFolder && node.Children != null)
            {
                var found = FindNodeById(node.Children, targetId);
                if (found != null) return found;
            }
        }

        return null;
    }

    public void UpdateLayout(bool animated = true)
    {
        _visibleRows.Clear();
        float currentTopY = 0f;

        foreach (var node in _rootNodes)
        {
            CollectAndPositionRecursive(node, ref currentTopY, isExpandedBranch: true, parentTopY: 0f, animated);
        }

        _totalContentHeight = currentTopY;

        if (rootContainer != null)
        {
            rootContainer.DOKill();
            if (animated)
            {
                rootContainer.DOSizeDelta(new Vector2(rootContainer.sizeDelta.x, _totalContentHeight), AnimationDuration)
                    .SetEase(Ease.OutCubic);
            }
            else
            {
                rootContainer.sizeDelta = new Vector2(rootContainer.sizeDelta.x, _totalContentHeight);
            }
        }

        float currentScrollTop = GetCurrentScrollTop();
        RefreshViewportVirtualization(currentScrollTop);
    }

    private void CollectAndPositionRecursive(
        PackItemNode node,
        ref float currentTopY,
        bool isExpandedBranch,
        float parentTopY,
        bool animated)
    {
        if (node == null) return;

        float nodeTopY = currentTopY;
        float nodeHeight = GetNodeHeight(node);

        if (node.SpawnedUIScript != null)
        {
            GameObject obj = node.SpawnedUIScript.gameObject;
            RectTransform rect = obj.GetComponent<RectTransform>();
            CanvasGroup canvasGroup = obj.GetComponent<CanvasGroup>();

            rect.DOKill();
            if (canvasGroup != null) canvasGroup.DOKill();

            if (isExpandedBranch)
            {
                float targetAnchoredY = -nodeTopY;

                if (!obj.activeSelf)
                {
                    obj.SetActive(true);
                    rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -parentTopY);
                    if (canvasGroup != null) canvasGroup.alpha = 0f;
                }

                if (animated)
                {
                    rect.DOAnchorPosY(targetAnchoredY, AnimationDuration).SetEase(Ease.OutCubic);
                    if (canvasGroup != null)
                        canvasGroup.DOFade(1f, AnimationDuration).SetEase(Ease.OutCubic);
                }
                else
                {
                    rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, targetAnchoredY);
                    if (canvasGroup != null) canvasGroup.alpha = 1f;
                }

                _visibleRows.Add(new VisibleRowEntry
                {
                    Node = node,
                    Rect = rect,
                    CanvasGroup = canvasGroup,
                    TopY = nodeTopY,
                    Height = nodeHeight,
                    ParentTopY = parentTopY
                });

                currentTopY += nodeHeight;
            }
            else
            {
                if (obj.activeSelf)
                {
                    if (animated && canvasGroup != null)
                    {
                        rect.DOAnchorPosY(-parentTopY, AnimationDuration).SetEase(Ease.InCubic);
                        canvasGroup.DOFade(0f, AnimationDuration)
                            .SetEase(Ease.InCubic)
                            .OnComplete(() =>
                            {
                                if (obj != null) obj.SetActive(false);
                            });
                    }
                    else
                    {
                        if (canvasGroup != null) canvasGroup.alpha = 0f;
                        obj.SetActive(false);
                    }
                }
            }
        }

        bool showChildren = isExpandedBranch && node.IsFolder && node.IsExpanded;
        if (node.Children != null)
        {
            foreach (var child in node.Children)
            {
                CollectAndPositionRecursive(child, ref currentTopY, showChildren, nodeTopY, animated);
            }
        }
    }

    private void OnScrollChanged(Vector2 normalizedPos)
    {
        float scrollTop = GetScrollTopFromNormalized(normalizedPos.y);
        RefreshViewportVirtualization(scrollTop);
    }

    private float GetCurrentScrollTop()
    {
        if (scrollRect != null)
        {
            return GetScrollTopFromNormalized(scrollRect.verticalNormalizedPosition);
        }
        return rootContainer != null ? Mathf.Max(0f, rootContainer.anchoredPosition.y) : 0f;
    }

    private float GetScrollTopFromNormalized(float verticalNormalizedPosition)
    {
        float viewportHeight = treeViewport != null
            ? treeViewport.rect.height
            : (scrollRect != null && scrollRect.viewport != null ? scrollRect.viewport.rect.height : 0f);

        float scrollableHeight = Mathf.Max(0f, _totalContentHeight - viewportHeight);
        return (1f - verticalNormalizedPosition) * scrollableHeight;
    }

    private void RefreshViewportVirtualization(float scrollTop)
    {
        if (_visibleRows.Count == 0) return;

        float viewportHeight = treeViewport != null
            ? treeViewport.rect.height
            : (scrollRect != null && scrollRect.viewport != null ? scrollRect.viewport.rect.height : 0f);

        if (viewportHeight <= 0f) return;

        float minY = scrollTop - CullBuffer;
        float maxY = scrollTop + viewportHeight + CullBuffer;

        for (int i = 0; i < _visibleRows.Count; i++)
        {
            VisibleRowEntry row = _visibleRows[i];
            if (row.Rect == null) continue;

            float rowBottomY = row.TopY + row.Height;
            bool inViewport = rowBottomY >= minY && row.TopY <= maxY;

            GameObject go = row.Rect.gameObject;
            if (go.activeSelf != inViewport)
            {
                go.SetActive(inViewport);
            }
        }
    }

    public void ClearTree()
    {
        _visibleRows.Clear();
        _totalContentHeight = 0f;

        if (rootContainer == null) return;

        for (int i = rootContainer.childCount - 1; i >= 0; i--)
        {
            Transform child = rootContainer.GetChild(i);
            child.DOKill();
            Destroy(child.gameObject);
        }
    }
}