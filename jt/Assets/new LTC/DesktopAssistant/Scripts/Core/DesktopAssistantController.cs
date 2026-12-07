using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LTC.DesktopAssistant
{
    /// <summary>
    /// 第一階段的核心協調器：初始化角色、處理聊天、切換動畫狀態。
    /// 它只提供資訊與建議，不會操作其他遊戲。
    /// </summary>
    public sealed class DesktopAssistantController : MonoBehaviour
    {
        [SerializeField] AssistantSettings settings;
        [SerializeField] PetCatalogAdapter petCatalog;
        [SerializeField] AssistantCharacterView characterView;
        [SerializeField] AssistantDragHandler dragHandler;
        [SerializeField] AssistantStateMenu stateMenu;

        IReadOnlyList<LTCPetDefinition> availablePets;
        LTCPetDefinition selectedPet;
        Coroutine returnToIdleRoutine;

        public AssistantState CurrentState => characterView == null
            ? AssistantState.Idle
            : characterView.CurrentState;
        public string CurrentPetDisplayName => selectedPet == null || string.IsNullOrWhiteSpace(selectedPet.displayName)
            ? "寵物"
            : selectedPet.displayName;

        void Start()
        {
            if (settings == null || petCatalog == null || characterView == null ||
                stateMenu == null || dragHandler == null)
            {
                Debug.LogError("桌面 AI 助理的 Inspector 參考尚未完整設定。", this);
                enabled = false;
                return;
            }

            characterView.SetAnimationSpeed(settings.animationFramesPerSecond);
            dragHandler.SetMargin(settings.screenMargin);
            availablePets = petCatalog.GetAvailablePets(settings.fallbackPetId);
            string savedPet = AssistantPreferences.SelectedPetId;
            LTCPetDefinition initialPet = availablePets.FirstOrDefault(pet => pet.id == savedPet)
                ?? availablePets.FirstOrDefault();
            SelectPet(initialPet);

            SetState(AssistantState.Idle);
            stateMenu.Initialize(this, characterView);
            dragHandler.KeepOnScreen();
        }

        void OnDestroy()
        {
        }

        public void Configure(AssistantSettings assistantSettings, PetCatalogAdapter catalog,
            AssistantCharacterView character, AssistantDragHandler drag,
            AssistantStateMenu menu)
        {
            settings = assistantSettings;
            petCatalog = catalog;
            characterView = character;
            dragHandler = drag;
            stateMenu = menu;
        }

        public void SetIdleState()
        {
            SetState(AssistantState.Idle);
            characterView.HideBubble();
        }

        public void SetTalkingState()
        {
            SetState(AssistantState.Talking);
            characterView.ShowBubble("你好，我是" + CurrentPetDisplayName + "！", settings.bubbleDuration);
            stateMenu.Close();
            ScheduleReturnToIdle();
        }

        public void SetReminderState()
        {
            ShowReminderMessage("提醒測試：我只會提供建議，不會自動操作遊戲。");
            stateMenu.Close();
        }

        /// <summary>供主動提醒模組顯示訊息；只改變助理視覺，不會操作其他程式。</summary>
        public void ShowReminderMessage(string message)
        {
            stateMenu.RecordReminder(message);
            SetState(AssistantState.Reminder);
            if (stateMenu.CanShowReminderBubble)
                characterView.ShowBubble(message, settings.bubbleDuration);
            ScheduleReturnToIdle();
        }

        public void SetWorking(bool working)
        {
            if (working || CurrentState == AssistantState.Thinking)
                SetState(working ? AssistantState.Thinking : AssistantState.Idle);
        }

        void SelectPet(LTCPetDefinition pet)
        {
            if (pet == null) return;
            selectedPet = pet;
            characterView.SetPet(pet, petCatalog.GetIdleSprite(pet), petCatalog.GetAnimationFrames(pet));
            AssistantPreferences.SelectedPetId = pet.id;
        }

        /// <summary>只在玩家已擁有的寵物中循環切換。</summary>
        public void SelectNextOwnedPet()
        {
            availablePets = petCatalog.GetAvailablePets(settings.fallbackPetId);
            if (availablePets.Count == 0) return;
            int selected = availablePets.ToList().FindIndex(pet => pet.id == selectedPet?.id);
            SelectPet(availablePets[(selected + 1) % availablePets.Count]);
        }

        void SetState(AssistantState state)
        {
            if (returnToIdleRoutine != null)
            {
                StopCoroutine(returnToIdleRoutine);
                returnToIdleRoutine = null;
            }
            characterView.SetState(state);
        }

        void ScheduleReturnToIdle()
        {
            if (returnToIdleRoutine != null) StopCoroutine(returnToIdleRoutine);
            returnToIdleRoutine = StartCoroutine(ReturnToIdleAfterDelay());
        }

        IEnumerator ReturnToIdleAfterDelay()
        {
            yield return new WaitForSecondsRealtime(settings.talkingDuration);
            returnToIdleRoutine = null;
            characterView.SetState(AssistantState.Idle);
            characterView.HideBubble();
        }
    }
}
