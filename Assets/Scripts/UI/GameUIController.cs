using System.Linq;
using Cards;
using Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;

namespace UI
{
    public class GameUIController : MonoBehaviour
    {
        [SerializeField] private CardDatabase database;
        [SerializeField] private GameController controller;
        [SerializeField] private DiceController dice;
        
        private VisualElement ui;

        private VisualElement root;

        private Button deck;

        private VisualElement player_slot01;
        private Label nickname01;
    
        private VisualElement player_slot02;
        private Label nickname02;
    
        private VisualElement player_slot03;
        private Label nickname03;
    
        private VisualElement player_slot04;
        private Label nickname04;

        private Label turn_label;
        private Label phase_label;

        private Label rolling_player_label;
        private Label card_name_label;
        private Label first_dice_label;
        private Label second_dice_label;
        private Label rolling_success_label;

        private VisualElement winner_menu;
        private Label winner_label;
        private Button winner_button;

        private VisualElement pause_menu;
        private Button resume_button;
        private Button end_button;
        private bool is_pause_menu_open;

        private void Awake()
        {
            ui = GetComponent<UIDocument>().rootVisualElement;
        }

        private void OnEnable()
        {
            root = ui.Q<VisualElement>("root");
            root.pickingMode = PickingMode.Ignore;
            
            deck = ui.Q<Button>("Deck");
            deck.clicked += OnDeckClicked;

            player_slot01 = ui.Q<VisualElement>("PlayerSlot01");
            nickname01 = ui.Q<Label>("Nickname01");
        
            player_slot02 = ui.Q<VisualElement>("PlayerSlot02");
            nickname02 = ui.Q<Label>("Nickname02");
        
            player_slot03 = ui.Q<VisualElement>("PlayerSlot03");
            nickname03 = ui.Q<Label>("Nickname03");
        
            player_slot04 = ui.Q<VisualElement>("PlayerSlot04");
            nickname04 = ui.Q<Label>("Nickname04");
            
            turn_label = ui.Q<Label>("TurnLabel");
            phase_label = ui.Q<Label>("PhaseLabel");
            
            rolling_player_label = ui.Q<Label>("RollingPlayer");
            rolling_player_label.text = "";
            card_name_label = ui.Q<Label>("Card");
            card_name_label.text = "";
            rolling_success_label = ui.Q<Label>("Result");
            rolling_success_label.text = "";

            first_dice_label = ui.Q<Label>("FirstDice");
            first_dice_label.text = "";
            second_dice_label = ui.Q<Label>("SecondDice");
            second_dice_label.text = "";
            
            winner_menu =  ui.Q<VisualElement>("WinnerMenu");
            winner_label = ui.Q<Label>("WinnerLabel");
            winner_button = ui.Q<Button>("ReturnToMainMenuButton");
            winner_button.clicked += OnReturnToMainMenuClicked;
            
            pause_menu = ui.Q<VisualElement>("PauseMenu");
            resume_button =  ui.Q<Button>("ResumeButton");
            resume_button.clicked += OnResumeButtonClicked;
            end_button =  ui.Q<Button>("TerminateGame");
            end_button.clicked += OnEndGameButtonClicked;

            InvokeRepeating(nameof(SetNicknames), 1f, 1f);
            controller.OnTurnDataChanged += RefreshTurnUI;
            dice.OnDataChanged += RefreshRollingUI;
            controller.OnGameOverDataChanged += RefreshWinnerMenu;

            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }

        private void OnDisable()
        {
            CancelInvoke(nameof(SetNicknames));
            
            deck.clicked -= OnDeckClicked;
            winner_button.clicked -= OnReturnToMainMenuClicked;
            resume_button.clicked -= OnResumeButtonClicked;
            end_button.clicked -= OnEndGameButtonClicked;
            
            controller.OnTurnDataChanged -= RefreshTurnUI;
            dice.OnDataChanged -= RefreshRollingUI;
            controller.OnGameOverDataChanged -= RefreshWinnerMenu;

            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        private void Update()
        {
            if (ui == null) return;
            if (controller == null) return;
            if (controller.is_game_over.Value) return;
            if (Keyboard.current == null) return;

            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (is_pause_menu_open) HidePauseMenu();
                else ShowPauseMenu();
            }
        }

        private void SetNicknames()
        {
            var players = NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Where(o => o != null && o.IsPlayerObject).Select(o => o.GetComponent<PlayerScript>()).Where(p => p != null && p.IsSpawned).OrderBy(p => p.OwnerClientId).ToList();
            if (players.Count == 0) return;

            var my_index = players.FindIndex(p => p.IsOwner);
            if (my_index < 0) return;
            
            var rotated = players.Skip(my_index).Concat(players.Take(my_index)).ToList();

            player_slot01.style.display = DisplayStyle.None;
            player_slot02.style.display = DisplayStyle.None;
            player_slot03.style.display = DisplayStyle.None;
            player_slot04.style.display = DisplayStyle.None;

            var active_slots = GetActiveSlots(rotated.Count);

            for (var i = 0; i < active_slots.Length && i < rotated.Count; i++)
            {
                var (slot, label) = active_slots[i];
                slot.style.display = DisplayStyle.Flex;
                
                var player = rotated[i];
                label.text = player.player_nickname.Value.ToString();
            }
        }

        private (VisualElement slot, Label nickname )[] GetActiveSlots(int player_count)
        {
            switch (player_count)
            {
                case 2:
                    return new (VisualElement slot, Label nickname)[]
                    {
                        (player_slot01, nickname01), (player_slot03, nickname03)
                    };
                case 3:
                    return new (VisualElement slot, Label nickname)[]
                    {
                        (player_slot01, nickname01), (player_slot02, nickname02), (player_slot04, nickname04)
                    };
                default:
                    return new (VisualElement slot, Label nickname)[]
                    {
                        (player_slot01, nickname01), (player_slot02, nickname02), (player_slot03, nickname03), (player_slot04, nickname04)
                    };
            }
        }

        private void OnDeckClicked()
        {
            if (controller == null) return;
            
            controller.DrawCardRpc();
        }

        private void RefreshTurnUI()
        {
            if (controller == null) return;

            var current_player = controller.GetCurrentPlayer();
            if (current_player == null) return;

            turn_label.text = current_player.player_nickname.Value.ToString();
            phase_label.text = controller.current_phase.Value.ToString();
        }

        private void RefreshRollingUI()
        {
            rolling_player_label.text = dice.GetNickname().ToString();
            card_name_label.text = dice.GetCardName().ToString();
            first_dice_label.text = dice.GetFirstDiceValue().ToString();
            second_dice_label.text = dice.GetSecondDiceValue().ToString();
            rolling_success_label.text = dice.GetRollResult() ? "Success" : "Failed";
        }

        private void OnReturnToMainMenuClicked()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) NetworkManager.Singleton.Shutdown();
            
            SceneManager.LoadScene("MainMenu");
        }

        private void RefreshWinnerMenu()
        {
            if (controller == null || winner_menu == null || winner_label == null) return;

            if (!controller.is_game_over.Value)
            {
                winner_menu.style.display = DisplayStyle.None;

                return;
            }

            root.style.display = DisplayStyle.None;
            winner_menu.style.display = DisplayStyle.Flex;
            winner_label.text = "Player: " + controller.winner_nickname.Value + " has won!";
        }

        private void ShowPauseMenu()
        {
            if (pause_menu == null) return;
            if (controller != null && controller.is_game_over.Value) return;

            is_pause_menu_open = true;
            pause_menu.style.display = DisplayStyle.Flex;
            root.style.display = DisplayStyle.None;
            
            end_button.SetEnabled(NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost);
        }

        private void HidePauseMenu()
        {
            if (pause_menu == null) return;

            is_pause_menu_open = false;
            pause_menu.style.display = DisplayStyle.None;
            root.style.display = DisplayStyle.Flex;
        }

        private void OnResumeButtonClicked()
        {
            HidePauseMenu();
        }

        private void OnEndGameButtonClicked()
        {
            if (controller == null) return;
            if (NetworkManager.Singleton == null) return;
            if (!NetworkManager.Singleton.IsHost) return;
            
            NetworkManager.Singleton.Shutdown();
            SceneManager.LoadScene("MainMenu");
        }

        private void OnClientDisconnected(ulong client_id)
        {
            if (NetworkManager.Singleton == null) return;
            if (client_id != NetworkManager.Singleton.LocalClientId) return;
            
            SceneManager.LoadScene("MainMenu");
        }
    }
}
