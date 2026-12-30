using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using LTC.Identity;
using UnityEngine;

/// <summary>Three meat icons represent a 72-hour countdown, saved per local player and pet.</summary>
public static class PetHungerService
{
    public const double SecondsPerMeat = 24d * 60d * 60d;
    public const double FullSeconds = 3d * SecondsPerMeat;
    const string Prefix = "LTC_PetHunger_v1_";
    sealed class CloudHunger { public double food; public DateTime savedAt; }
    static readonly Dictionary<string, CloudHunger> Cloud = new Dictionary<string, CloudHunger>(StringComparer.OrdinalIgnoreCase);

    static string Key(string petId)
    {
        string player = PlayerIdentityService.Current.StableLocalPlayerKey;
        return Prefix + player + "_" + petId;
    }

    public static double RemainingSeconds(string petId) => RemainingSeconds(petId, DateTime.UtcNow);

    public static double RemainingSeconds(string petId, DateTime utcNow)
    {
        if (PlayerIdentityService.Current.IsReady)
        {
            if (!Cloud.TryGetValue(petId, out CloudHunger state)) return 0d;
            return DecayedSeconds(state.food, state.savedAt, utcNow);
        }
        string key = Key(petId);
        if (!PlayerPrefs.HasKey(key + "_remaining"))
        {
            Save(petId, FullSeconds, utcNow);
            return FullSeconds;
        }

        if (!double.TryParse(PlayerPrefs.GetString(key + "_remaining"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double saved)) saved = FullSeconds;
        if (!long.TryParse(PlayerPrefs.GetString(key + "_utcTicks"), out long ticks) || ticks <= 0)
            return Math.Max(0d, Math.Min(FullSeconds, saved));
        return DecayedSeconds(saved, new DateTime(ticks, DateTimeKind.Utc), utcNow);
    }

    public static void ClearCloudState() => Cloud.Clear();

    public static void ApplyCloudSave(CloudSaveSnapshot snapshot)
    {
        Cloud.Clear();
        if (snapshot == null) return;
        foreach (CloudPet pet in snapshot.pets ?? Array.Empty<CloudPet>())
            ApplyCloudPet(PetId(pet.itemCode), pet.food, pet.fedAt);
    }

    public static void ApplyCloudPet(string petId, int food, string fedAt)
    {
        if (!DateTime.TryParse(fedAt, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime savedAt))
            savedAt = DateTime.UtcNow;
        Cloud[petId] = new CloudHunger { food = Math.Max(0, Math.Min(FullSeconds, food)), savedAt = savedAt };
    }

    public static IEnumerator FeedCloud(string petId, Action<bool, string> completed) => FeedCloud(petId, completed, null);

    public static IEnumerator FeedCloud(string petId, Action<bool, string> completed, string preferred)
    {
        if (!PlayerIdentityService.Current.IsReady)
        {
            completed?.Invoke(false, "請先登入玩家帳號"); yield break;
        }
        if (RemainingSeconds(petId) >= FullSeconds - 1d)
        {
            completed?.Invoke(false, "已經吃飽了，稍後再餵食"); yield break;
        }
        string[] ids = { "F_APPLE", "F_BANANA", "F_PINE" };
        string food = null;
        foreach (string id in ids) if ((preferred == null || preferred == id) && InventoryData.GetItemCount(id) > 0) { food = id; break; }
        if (food == null) { completed?.Invoke(false, "背包沒有點心，請先到商店購買"); yield break; }
        CloudPetFeedResult result = null; string error = null;
        yield return CloudSaveClient.FeedPet(LTCPetCollectionService.CreateOperationId(),
            LTCPetCollectionService.ItemCode(petId), food, (value, message) => { result = value; error = message; });
        if (result == null) { completed?.Invoke(false, error ?? "餵食失敗"); yield break; }
        ApplyCloudPet(petId, result.food, result.fedAt);
        InventoryData.SetItemCount(result.foodCode, result.foodQuantity);
        string name = result.foodCode == "F_APPLE" ? "元氣蘋果" : result.foodCode == "F_BANANA" ? "開心香蕉" : "陽光鳳梨";
        completed?.Invoke(true, "已餵食「" + name + "」，補回一塊肉");
    }

    static string PetId(string itemCode)
    {
        string value = (itemCode ?? string.Empty).Trim().ToLowerInvariant();
        if (value.StartsWith("p_")) value = value.Substring(2);
        return value == "snowferret" ? "snow_ferret" : value;
    }

    public static double DecayedSeconds(double savedSeconds, DateTime savedUtc, DateTime nowUtc)
    {
        double elapsed = Math.Max(0d, (nowUtc.Ticks - savedUtc.Ticks) / (double)TimeSpan.TicksPerSecond);
        return Math.Max(0d, Math.Min(FullSeconds, savedSeconds - elapsed));
    }

    public static double AfterFeeding(double remainingSeconds)
    {
        return Math.Min(FullSeconds, Math.Max(0d, remainingSeconds) + SecondsPerMeat);
    }

    public static int MeatCount(string petId) => CountMeat(RemainingSeconds(petId));

    public static int CountMeat(double remainingSeconds)
    {
        return Math.Max(0, Math.Min(3, (int)Math.Ceiling(Math.Max(0d, remainingSeconds) / SecondsPerMeat)));
    }

    public static bool TryFeed(string petId, out string message)
    {
        DateTime now = DateTime.UtcNow;
        double remaining = RemainingSeconds(petId, now);
        if (remaining >= FullSeconds - 1d)
        {
            message = "已經吃飽了，稍後再餵食";
            return false;
        }

        string[] ids = { "F_APPLE", "F_BANANA", "F_PINE" };
        string[] names = { "元氣蘋果", "開心香蕉", "陽光鳳梨" };
        for (int i = 0; i < ids.Length; i++)
        {
            if (!InventoryData.TryConsumeItemCount(ids[i], 1)) continue;
            Save(petId, AfterFeeding(remaining), now);
            message = "已餵食「" + names[i] + "」，補回一塊肉";
            return true;
        }

        message = "背包沒有點心，請先到商店購買";
        return false;
    }

    static void Save(string petId, double seconds, DateTime utcNow)
    {
        string key = Key(petId);
        PlayerPrefs.SetString(key + "_remaining", seconds.ToString("R", CultureInfo.InvariantCulture));
        PlayerPrefs.SetString(key + "_utcTicks", utcNow.Ticks.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }
}
