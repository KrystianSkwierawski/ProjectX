using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Mono;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Friends.UI;
using Assets.Scripts.Areas.Inventory.Mono;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Professions.Mono;
using Assets.Scripts.Areas.Professions.UI;
using Assets.Scripts.Areas.Quest.UI;
using Assets.Scripts.Areas.Trade.UI;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Areas.Shared.UI
{
    [DefaultExecutionOrder(-100)]
    public sealed class SettingsEscapeRouter : MonoBehaviour
    {
        private GameMenuUI _menu;

        private void Awake()
        {
            _menu = gameObject.AddComponent<GameMenuUI>();
        }

        internal void BuildMenu(Transform quest, Transform panel)
        {
            _menu.Build(quest, panel);
        }

        private static Crafting LocalCrafting
        {
            get
            {
                var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;

                return player != null ? player.GetComponentInChildren<Crafting>() : null;
            }
        }

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true || !Application.isFocused
                || UserManager.Instance.SelectedCharacterId == 0)
            {
                return;
            }

            HandleEscape();
        }

        private void HandleEscape()
        {
            var settings = SettingsUI.Instance;

            if (settings == null || HandleFocusedInput())
            {
                return;
            }

            if (settings.IsOpen)
            {
                if (!settings.CancelRebind())
                {
                    settings.Hide();
                }

                return;
            }

            if (_menu.IsOpen)
            {
                _menu.Hide();
                return;
            }

            if (!CloseNextWindow())
            {
                _menu.Show();
            }
        }

        private static bool HandleFocusedInput()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            var field = selected != null ? selected.GetComponentInParent<TMP_InputField>() : null;

            if (field?.isFocused != true)
            {
                return false;
            }

            if (field == ChatUI.Instance?.InputField)
            {
                field.text = string.Empty;
                field.DeactivateInputField();
            }

            return true;
        }

        private static bool CloseNextWindow()
        {
            var merchant = MerchantUI.Instance;

            if (merchant?.Merchant?.activeInHierarchy == true)
            {
                var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
                var interaction = player != null ? player.GetComponentInChildren<Merchant>() : null;

                if (interaction != null)
                {
                    interaction.Close();
                }
                else
                {
                    merchant.Hide();
                }

                return true;
            }

            var gear = GearUI.Instance;

            if (gear?.Gear?.activeInHierarchy == true)
            {
                gear.Hide();
                return true;
            }

            var trade = TradeUI.Instance;

            if (trade?.IsOpen == true)
            {
                trade.RequestClose();
                return true;
            }

            var inventory = InventoryUI.Instance;

            if (inventory?.Inventory?.activeInHierarchy == true)
            {
                inventory.Toggle();
                return true;
            }

            var craftingUI = CraftingUI.Instance;

            if (craftingUI?.Crafting?.activeInHierarchy == true)
            {
                var crafting = LocalCrafting;

                if (crafting != null && craftingUI.BuildHideout == null)
                {
                    crafting.Exit();
                }
                else
                {
                    craftingUI.Hide();
                }

                return true;
            }

            var quest = QuestUI.Instance;

            if (quest?.Quest?.activeInHierarchy == true)
            {
                quest.Hide();
                return true;
            }

            var character = CharacterUI.Instance;

            if (character?.Character?.activeInHierarchy == true)
            {
                character.Hide();
                return true;
            }

            var friends = FriendListUI.Instance;

            if (friends?.IsOpen == true)
            {
                friends.Hide();
                return true;
            }

            var journal = QuestJournalUI.Instance;

            if (journal?.IsOpen == true)
            {
                journal.Hide();
                return true;
            }

            return false;
        }

        internal static void CancelPendingStationWindows()
        {
            var stash = CharacterStash.Local;

            if (stash?.IsOpening == true)
            {
                stash.Close();
            }

            var crafting = LocalCrafting;

            if (crafting?.IsOpeningStation == true)
            {
                crafting.Exit();
            }
        }
    }
}
