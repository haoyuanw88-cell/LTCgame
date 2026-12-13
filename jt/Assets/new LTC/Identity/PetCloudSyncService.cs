using System;
using System.Collections;
using LTC.Identity;
using UnityEngine;

public sealed class PetCloudSyncService : MonoBehaviour
{
    static PetCloudSyncService instance;
    IPlayerIdentityProvider identity;
    Coroutine sync;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        var host = new GameObject("Pet Cloud Sync Service");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<PetCloudSyncService>();
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        identity = PlayerIdentityService.Current;
        identity.IdentityChanged += HandleIdentityChanged;
        HandleIdentityChanged();
    }

    void OnDestroy()
    {
        if (identity != null) identity.IdentityChanged -= HandleIdentityChanged;
        if (instance == this) instance = null;
    }

    void HandleIdentityChanged()
    {
        LTCPetCollectionService.ClearCloudState();
        PetHungerService.ClearCloudState();
        if (sync != null) StopCoroutine(sync);
        sync = identity != null && identity.IsReady ? StartCoroutine(Sync()) : null;
    }

    public static void ClaimStarterTicket()
    {
        if (instance != null && PlayerIdentityService.Current.IsReady)
            instance.StartCoroutine(instance.ClaimStarterTicketRoutine());
    }

    IEnumerator ClaimStarterTicketRoutine()
    {
        CloudPetTicketResult result = null;
        yield return CloudSaveClient.ClaimStarterPetTicket((value, error) => result = value);
        if (result != null) LTCPetCollectionService.SetCloudTickets(result.tickets);
    }

    IEnumerator Sync()
    {
        CloudSaveSnapshot snapshot = null; string error = null;
        yield return CloudSaveClient.Read((value, message) => { snapshot = value; error = message; });
        if (snapshot != null)
        {
            LTCPetCollectionService.ApplyCloudSave(snapshot);
            PetHungerService.ApplyCloudSave(snapshot);
            foreach (CloudInventory item in snapshot.inventory ?? Array.Empty<CloudInventory>())
                InventoryData.SetItemCount(item.itemCode, item.quantity);
        }
        else if (!string.IsNullOrEmpty(error)) Debug.LogWarning(error);
        sync = null;
    }
}
