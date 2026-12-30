using System;
using System.Collections;
using System.Text;
using LTC.Identity;
using UnityEngine;
using UnityEngine.Networking;

// Shared transport for the v13 save endpoints. Callers receive only the current
// account's response; never import the old unscoped PlayerPrefs as ownership.
public static class CloudSaveClient
{
    static string BaseUrl => PlayerPrefs.GetString(PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,
        "https://staging-hello-8shi.encr.app").Trim().TrimEnd('/');

    public static IEnumerator Read(Action<CloudSaveSnapshot, string> completed)
    {
        var identity = PlayerIdentityService.Current;
        if (!identity.IsReady) { completed?.Invoke(null, "請先登入"); yield break; }
        string token = identity.AccessToken;
        using (var request = UnityWebRequest.Get(BaseUrl + "/api/v1/save"))
        {
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (!identity.IsReady || identity.AccessToken != token) { completed?.Invoke(null, "帳號已切換，請重新讀取"); yield break; }
            if (request.result != UnityWebRequest.Result.Success) { completed?.Invoke(null, "雲端存檔讀取失敗"); yield break; }
            CloudSaveSnapshot result = null;
            try { result = JsonUtility.FromJson<CloudSaveSnapshot>(request.downloadHandler.text); }
            catch (Exception) { }
            completed?.Invoke(result, result == null ? "雲端資料格式錯誤" : null);
        }
    }

    public static IEnumerator Place(CloudPlacement placement, Action<CloudPlacement, string> completed)
    {
        var identity = PlayerIdentityService.Current;
        if (!identity.IsReady || placement == null) { completed?.Invoke(null, "請先登入並選擇家具"); yield break; }
        // Preserve this id when retrying an ambiguous network failure.
        if (string.IsNullOrEmpty(placement.id)) placement.id = Guid.NewGuid().ToString();
        string token = identity.AccessToken;
        using (var request = new UnityWebRequest(BaseUrl + "/api/v1/save/placement", "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(placement)));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (!identity.IsReady || identity.AccessToken != token) { completed?.Invoke(null, "帳號已切換，請重新讀取"); yield break; }
            if (request.result != UnityWebRequest.Result.Success) { completed?.Invoke(null, "儲存未確認，請重新讀取；重試時保留原操作編號"); yield break; }
            CloudPlacement result = null;
            try { result = JsonUtility.FromJson<CloudPlacement>(request.downloadHandler.text); }
            catch (Exception) { }
            completed?.Invoke(result, result == null ? "雲端資料格式錯誤" : null);
        }
    }

    public static IEnumerator DrawPet(string operationId, Action<CloudPetDrawResult, string> completed)
    {
        yield return Post("/api/v1/pets/draw", JsonUtility.ToJson(new CloudPetOperation { operationId = operationId }), completed);
    }

    public static IEnumerator FeedPet(string operationId, string petCode, string foodCode,
        Action<CloudPetFeedResult, string> completed)
    {
        var body = new CloudPetFeedRequest { operationId = operationId, petCode = petCode, foodCode = foodCode };
        yield return Post("/api/v1/pets/feed", JsonUtility.ToJson(body), completed);
    }

    public static IEnumerator ClaimStarterPetTicket(Action<CloudPetTicketResult, string> completed)
    {
        yield return Post("/api/v1/pets/starter-ticket", "{}", completed);
    }

    static IEnumerator Post<T>(string path, string json, Action<T, string> completed) where T : class
    {
        var identity = PlayerIdentityService.Current;
        if (!identity.IsReady) { completed?.Invoke(null, "請先登入"); yield break; }
        string token = identity.AccessToken;
        using (var request = new UnityWebRequest(BaseUrl + path, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (!identity.IsReady || identity.AccessToken != token) { completed?.Invoke(null, "帳號已切換，請重試"); yield break; }
            if (request.result != UnityWebRequest.Result.Success)
            {
                string message = request.responseCode == 400 ? "寵物資料或庫存不符合操作條件" : "雲端寵物存檔失敗，請確認網路";
                if(path=="/api/v1/pets/feed") message=FeedError(request.responseCode,request.downloadHandler.text);
                completed?.Invoke(null, message); yield break;
            }
            T result = null;
            try { result = JsonUtility.FromJson<T>(request.downloadHandler.text); }
            catch (Exception) { }
            completed?.Invoke(result, result == null ? "雲端資料格式錯誤" : null);
        }
    }
    public static string FeedError(long code,string body)
    {
        if(code==401||code==403)return "登入已失效，請重新登入";
        if(code!=400)return "餵食結果未確認，請先重新同步";
        string text=body??"";
        if(text.Contains("pet is already full"))return "寵物已吃飽了";
        if(text.Contains("food is not owned"))return "這份點心已用完，正在更新庫存";
        if(text.Contains("pet is not owned"))return "正在重新確認寵物所屬帳號";
        if(text.Contains("operationId"))return "餵食編號無效，請同步後再試";
        return "伺服器拒絕餵食，正在更新資料";
    }
}

[Serializable] public sealed class CloudSaveSnapshot
{
    public string playerId;
    public int petTickets;
    public CloudInventory[] inventory;
    public CloudPet[] pets;
    public CloudPlacement[] placements;
}
[Serializable] public sealed class CloudPetOperation { public string operationId; }
[Serializable] public sealed class CloudPetDrawResult
{
    public string itemCode; public int food; public string fedAt; public bool usedTicket;
    public int tickets; public int balance; public bool created;
}
[Serializable] public sealed class CloudPetFeedRequest
{ public string operationId; public string petCode; public string foodCode; }
[Serializable] public sealed class CloudPetFeedResult
{
    public string petCode; public string foodCode; public int food; public string fedAt;
    public int foodQuantity; public bool created;
}
[Serializable] public sealed class CloudPetTicketResult { public bool claimed; public int tickets; }
[Serializable] public sealed class CloudInventory { public string itemCode; public int quantity; }
[Serializable] public sealed class CloudPet { public string itemCode; public int food; public string fedAt; }
[Serializable] public sealed class CloudPlacement
{
    public string id; public string itemCode;
    public int x; public int y; public int rotation; public int version;
}
