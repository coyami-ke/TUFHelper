using DG.Tweening;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TUFHelper;
using TUFHelper.ModScripts.Json;
using UnityEngine;
using UnityEngine.UI;

public class LeaderboardScript : MonoBehaviour
{
    public GameObject prefab, passListParent, notFoundClearsText, loadingIcon;
    public List<PassesListInfoElementJson> LastLoadedPasses { get; private set; }
    public ScrollRect scrollRect;

    public static LeaderboardScript instance;

    [SerializeField] private float itemSpacing = 65f;
    [SerializeField] private float topPadding = 30f;
    [SerializeField] private float cullBuffer = 130f;

    private CancellationTokenSource currentRequestToken;
    private readonly List<RankPrefabScript> cachedPrefabs = new();

    private void Awake()
    {
        instance = this;
        if (scrollRect != null)
        {
            scrollRect.onValueChanged.AddListener(OnScrollRectChanged);
        }
    }

    private void Start()
    {
        if (notFoundClearsText != null)
        {
            notFoundClearsText.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (scrollRect != null)
        {
            scrollRect.onValueChanged.RemoveListener(OnScrollRectChanged);
        }
        currentRequestToken?.Cancel();
        currentRequestToken?.Dispose();
    }

    public static string GetDefaultUrl(int levelID) => $"https://api.tuforums.com/v2/database/passes/level/{levelID}";

    public async void LoadPasses(LevelListInfoElementJson level)
    {
        currentRequestToken?.Cancel();
        currentRequestToken?.Dispose();
        currentRequestToken = new CancellationTokenSource();
        CancellationToken token = currentRequestToken.Token;

        UITransition.Hide(notFoundClearsText);
        UITransition.Show(loadingIcon);
        ClearPassList();

        string url = GetDefaultUrl(level.ID);
        Stream stream;

        try
        {
            using HttpResponseMessage response = await Main.Client.GetAsync(url, token);
            response.EnsureSuccessStatusCode();

            token.ThrowIfCancellationRequested();
            stream = await response.Content.ReadAsStreamAsync();
        }
        catch (OperationCanceledException)
        {
            UITransition.Hide(loadingIcon);
            return;
        }
        catch (Exception ex)
        {
            UITransition.Hide(loadingIcon);
            Main.Logger.Error($"[TUFAPIRequest] Network or HTTP failure at {url}: {ex.Message}");
            return;
        }

        List<PassesListInfoElementJson> passes;
        try
        {
            using (stream)
            {
                var rawPasses = await Utf8Json.JsonSerializer.DeserializeAsync<List<PassesListInfoElementJson>>(stream);
                if (token.IsCancellationRequested) return;

                passes = (rawPasses ?? new List<PassesListInfoElementJson>())
                    .OrderByDescending(p => p.scoreV2)
                    .Take(100)
                    .ToList();
            }
        }
        catch (Exception ex)
        {
            UITransition.Hide(loadingIcon);
            Main.Logger.LogException(ex);
            return;
        }

        LastLoadedPasses = passes;
        UITransition.Hide(loadingIcon);

        if (passes.Count == 0)
        {
            UITransition.Show(notFoundClearsText);
            return;
        }

        UITransition.Hide(notFoundClearsText);

        RectTransform contentRect = passListParent != null ? passListParent.GetComponent<RectTransform>() : null;
        if (contentRect != null)
        {
            float totalHeight = (passes.Count * itemSpacing) + topPadding;
            contentRect.sizeDelta = new Vector2(contentRect.sizeDelta.x, totalHeight);
        }

        PopulatePasses(passes, level);
        OnScrollRectChanged(scrollRect != null ? scrollRect.normalizedPosition : Vector2.up);
    }

    private void PopulatePasses(List<PassesListInfoElementJson> passes, LevelListInfoElementJson level)
    {
        cachedPrefabs.Clear();

        for (int i = 0; i < passes.Count; i++)
        {
            GameObject obj = Instantiate(prefab, passListParent.transform);
            RectTransform rect = obj.GetComponent<RectTransform>();

            int rank = i + 1;
            var rps = obj.GetComponent<RankPrefabScript>();
            rect.anchoredPosition = new Vector2(0f, (i * -itemSpacing) - topPadding);
            rps.SetPassInfo(passes[i], level, rank);

            cachedPrefabs.Add(rps);
        }
    }

    private void OnScrollRectChanged(Vector2 vec)
    {
        if (cachedPrefabs.Count == 0 || scrollRect == null || scrollRect.content == null || scrollRect.viewport == null)
            return;

        float contentHeight = scrollRect.content.rect.height;
        float viewportHeight = scrollRect.viewport.rect.height;

        float scrollableHeight = Mathf.Max(0f, contentHeight - viewportHeight);
        float scrollTop = (1f - vec.y) * scrollableHeight;

        float minY = scrollTop - cullBuffer;
        float maxY = scrollTop + viewportHeight + cullBuffer;

        for (int i = 0; i < cachedPrefabs.Count; i++)
        {
            var item = cachedPrefabs[i];
            if (item == null) continue;

            var itemRect = (RectTransform)item.transform;
            float itemTop = -itemRect.anchoredPosition.y;
            float itemBottom = itemTop + itemSpacing;

            bool isVisible = itemBottom >= minY && itemTop <= maxY;
            if (item.gameObject.activeSelf != isVisible)
            {
                item.gameObject.SetActive(isVisible);
            }
        }
    }

    private void ClearPassList()
    {
        cachedPrefabs.Clear();
        if (passListParent == null) return;

        int childCount = passListParent.transform.childCount;
        Transform[] children = new Transform[childCount];
        for (int i = 0; i < childCount; i++)
        {
            children[i] = passListParent.transform.GetChild(i);
        }

        foreach (Transform child in children)
        {
            if (child == null) continue;

            UITransition.AnimateLeaderboardItemOut(child.gameObject, () =>
            {
                if (child != null && child.gameObject != null)
                {
                    child.DOKill();
                    Destroy(child.gameObject);
                }
            });
        }
    }
}