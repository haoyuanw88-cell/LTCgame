using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LTC.Identity;
using UnityEngine;
using UnityEngine.Networking;

public sealed class LTCLevelProgressSync : MonoBehaviour
{
    private static LTCLevelProgressSync instance;
    internal static event Action<string> Changed;
    private readonly Dictionary<string, string[]> catalogs = new Dictionary<string, string[]>();
    private IPlayerIdentityProvider identity;

    [Serializable] private sealed class ProgressRequest { public string catalog; public string[] cleared; }
    [Serializable] private sealed class ProgressResponse { public string[] cleared; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (instance != null) return;
        new GameObject("LTC level progress").AddComponent<LTCLevelProgressSync>();
    }

    private void Awake()
    {
        instance = this;
        DontDestroyOnLoad(gameObject);
        var pipe = Resources.Load<PipeLevelCatalog>(PipeLevelCatalog.ResourceName);
        var cards = Resources.Load<CardLevelCatalog>(CardLevelCatalog.ResourceName);
        var market = Resources.Load<SupermarketLevelCatalog>(SupermarketLevelCatalog.ResourceName);
        if (pipe != null) Register(PipeLevelCatalog.ResourceName, pipe.levels);
        if (cards != null) Register(CardLevelCatalog.ResourceName, cards.levels);
        if (market != null) Register(SupermarketLevelCatalog.ResourceName, market.levels);
        identity = PlayerIdentityService.Current;
        identity.IdentityChanged += SyncAll;
        SyncAll();
    }

    private void Register<T>(string catalog, IEnumerable<T> levels) where T : ScriptableObject
    {
        catalogs[catalog] = levels.Where(level => level != null).Select(level => level.name).Distinct().ToArray();
    }

    private void OnDestroy()
    {
        if (identity != null) identity.IdentityChanged -= SyncAll;
        if (instance == this) instance = null;
    }

    internal static void Request(string catalog)
    {
        if (instance != null && instance.identity.IsReady && instance.catalogs.TryGetValue(catalog, out var levels))
            instance.StartCoroutine(instance.Sync(catalog, levels));
    }

    private void SyncAll()
    {
        StopAllCoroutines();
        foreach (string catalog in catalogs.Keys)
        {
            Changed?.Invoke(catalog);
            Request(catalog);
        }
    }

    private IEnumerator Sync(string catalog, string[] levels)
    {
        string owner = identity.StableLocalPlayerKey;
        string token = identity.AccessToken;
        RestoreLegacyProgress(catalog, levels, owner);
        var body = new ProgressRequest
        {
            catalog = catalog,
            cleared = levels.Where(level => LTCLevelSelection.IsCleared(catalog, level, owner)).ToArray()
        };
        string api = PlayerPrefs.GetString(PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,
            "https://staging-hello-8shi.encr.app").Trim().TrimEnd('/');
        using (var request = new UnityWebRequest(api + "/api/v1/player/level-progress", UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (!identity.IsReady || identity.AccessToken != token || identity.StableLocalPlayerKey != owner)
                yield break;
            if (request.result != UnityWebRequest.Result.Success) yield break;

            ProgressResponse response = null;
            try { response = JsonUtility.FromJson<ProgressResponse>(request.downloadHandler.text); }
            catch (ArgumentException) { }
            if (response?.cleared == null) yield break;
            foreach (string level in response.cleared.Intersect(levels))
                LTCLevelSelection.SetCleared(catalog, level, owner);
            PlayerPrefs.Save();
            Changed?.Invoke(catalog);
        }
    }

    private static void RestoreLegacyProgress(string catalog, string[] levels, string owner)
    {
        // Old saves did not record an owner. Migrate only for the Google player
        // already remembered by this installation before the app started.
        string originalOwner = PlayerIdentityService.LegacyLevelProgressOwner;
        bool sameGoogle = !string.IsNullOrEmpty(originalOwner) && owner == originalOwner;
        bool originallyGuest = string.IsNullOrEmpty(originalOwner) && owner.StartsWith("guest-", StringComparison.Ordinal);
        if (!sameGoogle && !originallyGuest) return;
        string key = "LTC.LevelLegacyImported." + catalog;
        if (PlayerPrefs.GetInt(key) != 0) return;
        foreach (string level in levels)
            if (LTCLevelSelection.WasClearedLocally(catalog, level))
                LTCLevelSelection.SetCleared(catalog, level, owner);
        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();
        Changed?.Invoke(catalog);
    }
}
