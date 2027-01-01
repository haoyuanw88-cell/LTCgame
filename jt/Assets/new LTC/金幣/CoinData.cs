using System;
using UnityEngine;

public static class CoinData
{
    private const string CoinKey = "TotalCoins";

    // Keep the original offline wallet. Server balances are isolated per signed-in player.
    static string WalletKey => LTC.Identity.PlayerIdentityService.Current.IsReady
        ? CoinKey + "." + LTC.Identity.PlayerIdentityService.Current.StableLocalPlayerKey : CoinKey;

    public static event Action<int> BalanceChanged;

    public static int TotalCoins
    {
        get
        {
            return PlayerPrefs.GetInt(WalletKey, 0);
        }
    }

    public static void AddCoins(int amount)
    {
        SetCoins(Mathf.Max(0, TotalCoins + amount));
    }

    public static void SetCoins(int amount)
    {

        int safeAmount = Mathf.Max(0, amount);
        PlayerPrefs.SetInt(WalletKey, safeAmount);
        PlayerPrefs.Save();
        BalanceChanged?.Invoke(safeAmount);
    }
}

