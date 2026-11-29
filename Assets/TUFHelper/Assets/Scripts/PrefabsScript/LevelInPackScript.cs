using DG.Tweening;
using DirectLevel;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using TUFHelper;
using TUFHelper.ModScripts.Json;
using TUFHelper.ModScripts.Web;
using TUFHelper.Utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class LevelInPackScript : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public Image diffIconImage, backgroundImage, leftRectangle, line;
    public TextMeshProUGUI artistAndSongText, creatorText, clearsText, likesText;

    public string PackID { get; private set; }

    public LevelListInfoElementJson LevelInfo { get; private set; }
    public int NodeId { get; private set;  }

    public void SetLevelInfo(PackItemNode node, string packId)
    {
        if (!node.IsLevel) return;

        LevelInfo = node.ReferencedLevel;

        //levelNameText.text = node.ReferencedLevel.Song;
        //artistText.text = node.ReferencedLevel.Artist;
        artistAndSongText.text = $"<b>{node.ReferencedLevel.Artist}</b> - {node.ReferencedLevel.Song}";

        List<string> credits = new();
        foreach (var creator in node.ReferencedLevel.Credits)
        {
            credits.Add(creator.Creator.Name);
        }

        creatorText.text = string.Join(" & ", credits);
        diffIconImage.sprite = Main.GetSpriteFromAssets(DiffSpriteHelper.GetSpriteFromId(node.ReferencedLevel.DiffId));
        //idText.text = "#" + node.ReferencedLevel.ID;
        clearsText.text = node.ReferencedLevel.Clears.ToString();
        likesText.text = node.ReferencedLevel.Likes.ToString();

        //ColorUtility.TryParseHtmlString(node.ReferencedLevel.Difficulty.Color, out Color parsedColor);
        string stringColor = DiffSpriteHelper.GetColorFromId(node.ReferencedLevel.DiffId);
        ColorUtility.TryParseHtmlString(stringColor, out Color color);
        backgroundImage.color = new(color.r, color.g, color.b, 10f / 255);
        leftRectangle.color = new(color.r, color.g, color.b, 200f / 255);
        line.color = new(color.r, color.g, color.b, 128f / 255);

        PackID = packId;

        NodeId = node.Id;
    }

    public async void OnPointerClick(PointerEventData eventData)
    {

        ErrorScript.instance.gameObject.SetActive(false);

        string url = $"https://api.tuforums.com/v2/database/levels/{LevelInfo.ID}";
        using var response = await Main.Client.GetAsync(url);

        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync();

        var settings = new JsonSerializerSettings
        {
            Error = (sender, args) =>
            {
                Main.Logger.Log($"[JSON Error] {args.ErrorContext.Error.Message} at {args.ErrorContext.Path}");
                args.ErrorContext.Handled = true; 
            }
        };

        var deserializedLevel = JsonConvert.DeserializeObject<LevelListElementId>(json, settings);
        if (deserializedLevel == null) Main.Logger.Log("The Level ID is null");
        var level = deserializedLevel.Level;

        if (deserializedLevel.Level == null) Main.Logger.Log("The Level is null");

        lastLevel = level;

        File.WriteAllText(Path.Combine(Main.ModEntry.Path, "level.json"), json);

        try
        {

            LevelDownloader levelDownloder = new(level)
            {
                ErrorHandler = (ex) =>
                {
                    DirectLevel.Utils.RunAtMainThread(() => ExceptionCatch(ex));
                }
            };

            DownloadPanel.instance.DownloadLevel(levelDownloder);

            levelDownloder.DownloadComplete += OnCompleteDownload;

        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ExceptionCatch(ex);
        }
    }
    private void ExceptionCatch(Exception ex)
    {
        ErrorScript.ShowError(ex.Message);
        Main.Logger.Error(ex.StackTrace);
    }

    private LevelListInfoElementJson lastLevel;
    private async void OnCompleteDownload(object sender, DownloadCompleteEventArgs args)
    {
        switch (args.Levels.Count)
        {
            case 0:
                throw new Exception("adofai file was not found");
            case 1:
                UIScript.SwipeToBlack(() => ADOFAIGameplayHandler.LaunchLevel(args.Levels[0].path, lastLevel, PackID));
                break;
            default:
                LevelSelector.instance.LevelInfo = lastLevel;
                StartCoroutine(LevelSelector.instance.LoadLevelsCo(args.Levels, lastLevel, PackID, NodeId));
                break;
        }

        ADOFAIGameplayHandler.IsFromTUFHelper = true;
        ADOFAIGameplayHandler.EditorPlayPatch.CurrentLevelInfo = lastLevel;
    }
    public void OnPointerEnter(PointerEventData eventData)
    {
        backgroundImage.DOColor(new(backgroundImage.color.r, backgroundImage.color.g, backgroundImage.color.b, 30 / 255f), 0.5f).SetEase(Ease.OutExpo);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        backgroundImage.DOColor(new(backgroundImage.color.r, backgroundImage.color.g, backgroundImage.color.b, 10 / 255f), 0.5f).SetEase(Ease.OutExpo);
    }
}
