using System;
using System.Linq;
using UnityEngine;

namespace LTC.DesktopAssistant
{
    /// <summary>
    /// 保存助理外觀與位置。使用獨立鍵值，不會改動寵物收藏或玩家資料。
    /// </summary>
    public static class AssistantPreferences
    {
        const string PetKey = "LTC_Assistant_SelectedPet";
        const string PositionXKey = "LTC_Assistant_PositionX";
        const string PositionYKey = "LTC_Assistant_PositionY";
        const string HasPositionKey = "LTC_Assistant_HasPosition";

        /// <summary>目前助理寵物變更時通知所有名稱與外觀顯示元件。</summary>
        public static event Action<string> SelectedPetChanged;

        /// <summary>遊戲與桌面版共用寵物助理偏好。</summary>
        public static event Action OptionsChanged;
        public static bool Mini { get => ReadOption("Mini"); set => SaveOption("Mini", value); }
        public static bool ReduceMotion { get => ReadOption("ReduceMotion"); set => SaveOption("ReduceMotion", value); }
        public static bool TaigiVoice { get => ReadOption("TaigiVoice"); set => SaveOption("TaigiVoice", value); }
        public static float PetScale
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat("LTC_Assistant_PetScale", 1f), .65f, 1.25f);
            set
            {
                PlayerPrefs.SetFloat("LTC_Assistant_PetScale", Mathf.Clamp(value, .65f, 1.25f));
                PlayerPrefs.Save();
                OptionsChanged?.Invoke();
            }
        }

        static bool ReadOption(string name) => PlayerPrefs.GetInt("LTC_Assistant_" + name) == 1;

        static void SaveOption(string name, bool value)
        {
            PlayerPrefs.SetInt("LTC_Assistant_" + name, value ? 1 : 0);
            PlayerPrefs.Save();
            OptionsChanged?.Invoke();
        }

        /// <summary>切換至下一隻已擁有的寵物，供主選單使用。</summary>
        public static void SelectNextOwnedPet()
        {
            var owned = LTCPetCollectionService.GetOwnedPets().ToList();
            if (owned.Count == 0) return;
            int current = owned.FindIndex(pet => pet.id == SelectedPetId);
            SelectedPetId = owned[(current + 1) % owned.Count].id;
        }

        public static string SelectedPetId
        {
            get => PlayerPrefs.GetString(PetKey, string.Empty);
            set
            {
                string normalized = value ?? string.Empty;
                if (PlayerPrefs.GetString(PetKey, string.Empty) == normalized) return;
                PlayerPrefs.SetString(PetKey, normalized);
                PlayerPrefs.Save();
                SelectedPetChanged?.Invoke(normalized);
            }
        }

        /// <summary>將寵物 ID 轉換為收藏系統中的正式顯示名稱。</summary>
        public static string GetPetDisplayName(string petId, string fallback = "寵物")
        {
            LTCPetDefinition definition = LTCPetCollectionService.AllPets
                .FirstOrDefault(pet => pet.id == petId);
            return definition == null || string.IsNullOrWhiteSpace(definition.displayName)
                ? fallback
                : definition.displayName;
        }

        /// <summary>取得目前選擇的寵物名稱；尚未選擇時使用第一隻已擁有寵物。</summary>
        public static string GetSelectedPetDisplayName(string fallback = "寵物")
        {
            string selectedId = SelectedPetId;
            if (!string.IsNullOrWhiteSpace(selectedId)) return GetPetDisplayName(selectedId, fallback);
            LTCPetDefinition owned = LTCPetCollectionService.GetOwnedPets().FirstOrDefault();
            return owned == null ? fallback : owned.displayName;
        }

        public static void SavePosition(Vector2 anchoredPosition)
        {
            PlayerPrefs.SetFloat(PositionXKey, anchoredPosition.x);
            PlayerPrefs.SetFloat(PositionYKey, anchoredPosition.y);
            PlayerPrefs.SetInt(HasPositionKey, 1);
            PlayerPrefs.Save();
        }

        public static bool TryLoadPosition(out Vector2 anchoredPosition)
        {
            anchoredPosition = new Vector2(
                PlayerPrefs.GetFloat(PositionXKey),
                PlayerPrefs.GetFloat(PositionYKey));
            return PlayerPrefs.GetInt(HasPositionKey, 0) == 1;
        }
    }
}
