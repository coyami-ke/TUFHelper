using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using TUFHelper;
using TUFHelper.ModScripts.Json;
using TUFHelper.ModScripts.Web;
using TUFHelper.Utils;
using UnityEngine;
using UnityEngine.UI;

public class PackListViewModel
{
    public List<PackListElementJson> PackPrefabScripts { get; } = new();
    public delegate void PackListAddedRange(PackListElementJson[] scripts);
    public event Action Cleared;
    public event PackListAddedRange AddedRange;

    public void AddRange(PackListElementJson[] elements)
    {
        PackPrefabScripts.AddRange(elements);
        AddedRange?.Invoke(elements);
    }

    public void Clear()
    {
        PackPrefabScripts.Clear();
        Cleared?.Invoke();
    }

    public void Add(PackListElementJson element)
    {
        PackPrefabScripts.Add(element);
        AddedRange?.Invoke(new[] { element });
    }
}

public class PackListScript : MonoBehaviour
{
    private struct SpawnedPackEntry
    {
        public RectTransform Rect;
        public PackPrefabScript Script;
        public int Row;
    }

    private const int Columns = 3;
    private const float WidthPack = 332f;
    private const float HeightPack = 240f;
    private const float SpacingX = 20f;
    private const float SpacingY = 40f;
    private const float StartX = 50f;
    private const float StartY = -20f;

    private CancellationTokenSource requestCancelToken;
    private CancellationTokenSource imageCancelToken;
    private bool isLoading = false;
    private ScrollRect cachedScrollRect;
    private readonly List<SpawnedPackEntry> spawnedEntries = new();

    public GameObject packPrefab, packsParent, verticalScroll, packView, loadingIcon;
    public GameObject list_loadingIcon;
    public PackTreeUIController packTreeController;

    public TextMeshProUGUI packInfo_levelsNumber, packInfo_itemsNumber, packInfo_created, packInfo_name, packInfo_ownerName;
    public Image packInfo_pfpImage, packInfo_iconImage;

    public TMP_InputField searchField;
    public TMP_Dropdown sortByDropdown, sortOrderDropdown;

    public TUFAPIRequest_Packs WebRequest { get; private set; }
    public PackListViewModel ViewModel { get; private set; }

    public static PackListScript Instance { get; private set; }

    public void Awake()
    {
        Instance = this;

        WebRequest = new(15);
        ViewModel = new();

        ViewModel.AddedRange += ViewModel_AddedRange;
        ViewModel.Cleared += ViewModel_Cleared;

        if (verticalScroll != null)
        {
            cachedScrollRect = verticalScroll.GetComponent<ScrollRect>();
            if (cachedScrollRect != null)
            {
                cachedScrollRect.onValueChanged.AddListener(OnScrollChanged);
            }
        }
    }

    public async void Start()
    {
        if (searchField != null)
            searchField.onEndEdit.AddListener(OnSearchBarEnter);

        if (sortByDropdown != null)
            sortByDropdown.onValueChanged.AddListener(OnSortByChanged);

        if (sortOrderDropdown != null)
            sortOrderDropdown.onValueChanged.AddListener(OnSortOrderChanged);

        await UpdatePackListAsync();
    }

    public void ShowPackView()
    {
        packView.SetActive(true);
        if (searchField != null) searchField.gameObject.SetActive(false);
        if (sortByDropdown != null) sortByDropdown.gameObject.SetActive(false);
        if (sortOrderDropdown != null) sortOrderDropdown.gameObject.SetActive(false);
        gameObject.SetActive(false);
    }

    public async Task ShowPackView(string id, int? selectLevelId = null)
    {
        ShowPackView();

        UITransition.Show(loadingIcon);

        imageCancelToken?.Cancel();
        imageCancelToken?.Dispose();
        imageCancelToken = new CancellationTokenSource();

        string url = "https://api.tuforums.com/v2/database/levels/packs/" + id;
        string answer = "";

        try
        {
            HttpResponseMessage response = await Main.Client.GetAsync(url, imageCancelToken.Token);
            response.EnsureSuccessStatusCode();
            answer = await response.Content.ReadAsStringAsync();
        }
        catch (HttpRequestException ex)
        {
            Main.Logger.Error($"[TUFAPIRequest] Network HTTP failure at {url}: {ex.Message}");
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Main.Logger.Error($"[TUFAPIRequest] Unexpected error: {ex.Message}");
            return;
        }

        PackRootJson json = JsonConvert.DeserializeObject<PackRootJson>(answer);
        if (json == null) return;

        packTreeController.BuildTree(json.Items, id, autoSelectLevelId: selectLevelId);

        packInfo_name.text = json.Name;
        if (json.PackOwner?.Nickname != null) packInfo_ownerName.text = json.PackOwner.Nickname;
        else if (json.PackOwner?.Username != null) packInfo_ownerName.text = json.PackOwner.Username;
        else packInfo_ownerName.text = "";

        packInfo_levelsNumber.text = json.LevelCount.ToString();
        packInfo_itemsNumber.text = json.Items != null ? json.Items.Count.ToString() : "0";
        packInfo_created.text = json.CreatedAt.ToShortDateString();

        UITransition.Hide(loadingIcon);

        if (json.PackOwner != null && !string.IsNullOrEmpty(json.PackOwner.AvatarURL))
        {
            _ = ImageUtils.LoadImageToUIAsync(json.PackOwner.AvatarURL, packInfo_pfpImage, imageCancelToken.Token);
        }

        if (!string.IsNullOrEmpty(json.IconUrl))
        {
            _ = ImageUtils.LoadImageToUIAsync(json.IconUrl, packInfo_iconImage, imageCancelToken.Token);
        }
    }

    public void HidePackView()
    {
        packTreeController.ClearTree();
        packView.SetActive(false);
        if (searchField != null) searchField.gameObject.SetActive(true);
        if (sortByDropdown != null) sortByDropdown.gameObject.SetActive(true);
        if (sortOrderDropdown != null) sortOrderDropdown.gameObject.SetActive(true);
        gameObject.SetActive(true);
    }

    public async void SetPackInfo(PackListElementJson info, Sprite pfp, Sprite icon)
    {
        UITransition.Show(loadingIcon);

        packInfo_pfpImage.sprite = pfp;
        packInfo_iconImage.sprite = icon;
        packInfo_name.text = info.Name;

        if (info.PackOwner?.Nickname != null) packInfo_ownerName.text = info.PackOwner.Nickname;
        else if (info.PackOwner?.Username != null) packInfo_ownerName.text = info.PackOwner.Username;
        else packInfo_ownerName.text = "";

        packInfo_levelsNumber.text = info.TotalLevelCount.ToString();
        packInfo_created.text = info.CreatedAt.ToShortDateString();
        packInfo_itemsNumber.text = "items";

        ShowPackView();

        try
        {
            HttpResponseMessage response = await Main.Client.GetAsync($"{TUFAPIRequest_Packs.DEFAULT_URL}/{info.ID}?tree=true");
            string json = await response.Content.ReadAsStringAsync();

            PackRootJson packRoot = JsonConvert.DeserializeObject<PackRootJson>(json);

            if (packTreeController != null && packRoot?.Items != null)
            {
                packInfo_itemsNumber.text = packRoot.Items.Count.ToString();
                packTreeController.BuildTree(packRoot.Items, info.ID);
            }
        }
        catch (Exception ex)
        {
            Main.Logger.Error($"Failed to load pack tree structure for pack {info.ID}: {ex.Message}");
        }

        UITransition.Hide(loadingIcon);
    }

    public async void Update()
    {
        if (isLoading || cachedScrollRect == null) return;

        if (cachedScrollRect.verticalNormalizedPosition <= 0.01f)
        {
            WebRequest.Offset = ViewModel.PackPrefabScripts.Count;
            await UpdatePackListAsync();
        }
    }

    private void OnScrollChanged(Vector2 normalizedPos)
    {
        UpdateVirtualization(normalizedPos);
    }

    private void UpdateVirtualization(Vector2 normalizedPos)
    {
        if (spawnedEntries.Count == 0 || cachedScrollRect == null) return;

        RectTransform content = cachedScrollRect.content;
        RectTransform viewport = cachedScrollRect.viewport;

        if (content == null || viewport == null) return;

        float contentHeight = content.rect.height;
        float viewportHeight = viewport.rect.height;
        float scrollableHeight = Mathf.Max(0f, contentHeight - viewportHeight);

        float scrollTop = (1f - normalizedPos.y) * scrollableHeight;

        float rowStep = HeightPack + SpacingY;
        float buffer = rowStep * 1.5f;

        float minY = scrollTop - buffer;
        float maxY = scrollTop + viewportHeight + buffer;

        for (int i = 0; i < spawnedEntries.Count; i++)
        {
            SpawnedPackEntry entry = spawnedEntries[i];
            if (entry.Rect == null) continue;

            float itemTop = -entry.Rect.anchoredPosition.y;
            float itemBottom = itemTop + HeightPack;

            bool isVisible = itemBottom >= minY && itemTop <= maxY;
            if (entry.Rect.gameObject.activeSelf != isVisible)
            {
                entry.Rect.gameObject.SetActive(isVisible);
            }
        }
    }

    private void ViewModel_Cleared()
    {
        spawnedEntries.Clear();

        for (int i = packsParent.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = packsParent.transform.GetChild(i);
            child.SetParent(null);
            Destroy(child.gameObject);
        }

        RectTransform contentRect = packsParent.GetComponent<RectTransform>();
        if (contentRect != null)
        {
            contentRect.sizeDelta = new Vector2(contentRect.sizeDelta.x, 20f);
        }

        if (cachedScrollRect != null)
        {
            cachedScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void ViewModel_AddedRange(PackListElementJson[] scripts)
    {
        int currentTotalCount = spawnedEntries.Count;

        int i = 0;
        foreach (var pack in scripts)
        {
            GameObject obj = Instantiate(packPrefab);

            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.SetParent(packsParent.transform, false);

            PackPrefabScript pps = obj.GetComponent<PackPrefabScript>();
            pps.SetPackInfo(pack);

            int column = currentTotalCount % Columns;
            int row = currentTotalCount / Columns;

            float posX = StartX + (column * (WidthPack + SpacingX));
            float posY = StartY - (row * (HeightPack + SpacingY));

            rect.anchoredPosition = new Vector2(posX, posY);

            spawnedEntries.Add(new SpawnedPackEntry
            {
                Rect = rect,
                Script = pps,
                Row = row
            });

            UITransition.AnimatePackListItem(obj, i);

            currentTotalCount++;
            i++;
        }

        int totalRows = Mathf.CeilToInt(currentTotalCount / (float)Columns);
        RectTransform contentRect = packsParent.GetComponent<RectTransform>();
        if (contentRect != null)
        {
            float totalHeight = 20f + (totalRows * (HeightPack + SpacingY));
            contentRect.sizeDelta = new Vector2(contentRect.sizeDelta.x, totalHeight);
        }

        Vector2 currentScroll = cachedScrollRect != null ? cachedScrollRect.normalizedPosition : Vector2.up;
        UpdateVirtualization(currentScroll);
    }

    public async void OnSearchBarEnter(string text)
    {
        WebRequest.Query = text;
        ClearPacks();
        await UpdatePackListAsync();
    }

    public async void OnSortByChanged(int index)
    {
        switch (index)
        {
            case 0: WebRequest.SortBy = "RECENT"; break;
            case 1: WebRequest.SortBy = "NAME"; break;
            case 2: WebRequest.SortBy = "LEVELS"; break;
            case 3: WebRequest.SortBy = "FAVORITES"; break;
        }

        ClearPacks();
        await UpdatePackListAsync();
    }

    public async void OnSortOrderChanged(int index)
    {
        switch (index)
        {
            case 0: WebRequest.SortAsc = AscendingOrDescending.Ascending; break;
            case 1: WebRequest.SortAsc = AscendingOrDescending.Descending; break;
        }

        ClearPacks();
        await UpdatePackListAsync();
    }

    public async Task UpdatePackListAsync()
    {
        UITransition.Show(list_loadingIcon);
        isLoading = true;

        requestCancelToken?.Cancel();
        requestCancelToken?.Dispose();
        requestCancelToken = new CancellationTokenSource();
        CancellationToken token = requestCancelToken.Token;

        try
        {
            await WebRequest.GetAnswerAsync(token);

            if (token.IsCancellationRequested) return;

            if (!string.IsNullOrEmpty(WebRequest.Answer))
            {
                var json = JsonConvert.DeserializeObject<PackListJson>(WebRequest.Answer);
                if (json?.Packs != null)
                {
                    ViewModel.AddRange(json.Packs);
                }
            }
            else
            {
                Main.Logger.Error("Empty answer");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Main.Logger.Error($"Update operation failed: {ex.Message}");
        }
        finally
        {
            isLoading = false;
            UITransition.Hide(list_loadingIcon);
        }
    }

    public void ClearPacks()
    {
        ViewModel.Clear();
        WebRequest.Offset = 0;
    }

    public PackPrefabScript[] GetPackPrefabScripts()
    {
        return packsParent.GetComponentsInChildren<PackPrefabScript>(includeInactive: true);
    }

    private void OnDestroy()
    {
        if (cachedScrollRect != null)
        {
            cachedScrollRect.onValueChanged.RemoveListener(OnScrollChanged);
        }

        if (searchField != null) searchField.onEndEdit.RemoveListener(OnSearchBarEnter);
        if (sortByDropdown != null) sortByDropdown.onValueChanged.RemoveListener(OnSortByChanged);
        if (sortOrderDropdown != null) sortOrderDropdown.onValueChanged.RemoveListener(OnSortOrderChanged);

        requestCancelToken?.Cancel();
        requestCancelToken?.Dispose();
        imageCancelToken?.Cancel();
        imageCancelToken?.Dispose();
    }
}