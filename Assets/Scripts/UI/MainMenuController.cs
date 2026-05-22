using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Services;
using Unity.Netcode;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace UI
{
    public class MainMenuController : MonoBehaviour
    {
        [SerializeField] private LobbyController lobby_controller;
        [SerializeField] private RelayController relay_controller;
        private bool client_connecting;
        public static string local_nickname;
    
        private VisualElement ui;

        private VisualElement main_menu_screen;
        private VisualElement lobby_screen;
        private VisualElement join_lobby_screen;
    
        private Button host_button;
        private Button join_button;
        private Button quit_button;
        private TextField nickname_field;

        private Label[] player_slots;
        private Button start_game_button;
        private Button host_return_button;

        private ListView lobby_list;
        private Button reload_button;
        private Button client_return_button;

        private List<Lobby> lobbies = new();

        private void Awake()
        {
            ui = GetComponent<UIDocument>().rootVisualElement;
        }

        private void OnEnable()
        {
            main_menu_screen = ui.Q<VisualElement>("MainMenuScreen");
            lobby_screen = ui.Q<VisualElement>("LobbyScreen");
            join_lobby_screen = ui.Q<VisualElement>("JoinLobbyScreen");
        
            host_button = ui.Q<Button>("host_button");
            host_button.clicked += OnHostButtonClicked;
            join_button = ui.Q<Button>("join_button");
            join_button.clicked += OnJoinButtonClicked;
            quit_button = ui.Q<Button>("quit_button");
            quit_button.clicked += OnQuitButtonClicked;
            nickname_field = ui.Q<TextField>("nickname_field");

            player_slots = new[]
            {
                ui.Q<Label>("player_slot01"),
                ui.Q<Label>("player_slot02"),
                ui.Q<Label>("player_slot03"),
                ui.Q<Label>("player_slot04")
            };
            start_game_button = ui.Q<Button>("start_game_button");
            start_game_button.clicked += OnStartGameButtonClicked;
            host_return_button = ui.Q<Button>("host_return_button");
            host_return_button.clicked += OnHostReturnButtonClicked;
        
            lobby_list = ui.Q<ListView>("lobby_list");
            reload_button = ui.Q<Button>("reload_button");
            reload_button.clicked += OnReloadButtonClicked;
            client_return_button = ui.Q<Button>("client_return_button");
            client_return_button.clicked += OnClientReturnButtonClicked;

            SetupLobbyListView();
            ShowScreen(main_menu_screen);
        
            if (lobby_controller != null) lobby_controller.OnLobbyChanged += HandleLobbyChanged;
        }

        private void OnDisable()
        {
            if (lobby_controller != null) lobby_controller.OnLobbyChanged -= HandleLobbyChanged;
        }

        private void ShowScreen(VisualElement screen)
        {
            main_menu_screen.style.display = DisplayStyle.None;
            lobby_screen.style.display = DisplayStyle.None;
            join_lobby_screen.style.display = DisplayStyle.None;
        
            screen.style.display = DisplayStyle.Flex;
        }

        private string GetNickname()
        {
            var field = nickname_field?.value?.Trim();
            var nickname = string.IsNullOrWhiteSpace(field) ? "New Player" : field;
        
            PlayerPrefs.SetString("nickname", nickname);
            PlayerPrefs.Save();

            return nickname;
        }

        private async void OnHostButtonClicked()
        {
            try
            {
                ShowScreen(lobby_screen);
                ClearSlots("Waiting for lobby...");

                local_nickname = GetNickname();
                var lobby = await lobby_controller.CreateLobby(local_nickname);

                if (lobby == null) ShowScreen(main_menu_screen);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async void OnJoinButtonClicked()
        {
            try
            {
                local_nickname = GetNickname();
        
                ShowScreen(join_lobby_screen);

                await ReloadLobbies();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private static void OnQuitButtonClicked()
        {
            Application.Quit();
        }

        private async void OnStartGameButtonClicked()
        {
            try
            {
                if (lobby_controller == null || relay_controller == null) return;
                if (!lobby_controller.is_host) return;

                var join_code = await RelayController.CreateRelay();
        
                await lobby_controller.SetGameData(join_code);
        
                NetworkManager.Singleton.SceneManager.LoadScene("Game", LoadSceneMode.Single);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async void OnHostReturnButtonClicked()
        {
            try
            {
                await lobby_controller.LeaveLobby();
        
                ShowScreen(main_menu_screen);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async void OnReloadButtonClicked()
        {
            try
            {
                await ReloadLobbies();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async void OnClientReturnButtonClicked()
        {
            try
            {
                await lobby_controller.LeaveLobby();
        
                ShowScreen(main_menu_screen);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void SetupLobbyListView()
        {
            lobby_list.makeItem = () =>
            {
                var row = new VisualElement
                {
                    style =
                    {
                        flexDirection = FlexDirection.Row,
                        justifyContent = Justify.SpaceBetween,
                        paddingLeft = 10,
                        paddingRight = 10,
                        paddingTop = 6,
                        paddingBottom = 6
                    }
                };

                var nickname_label = new Label
                {
                    name = "nickname"
                };
                var slots_label = new Label
                {
                    name = "slots"
                };

                row.Add(nickname_label);
                row.Add(slots_label);

                return row;
            };

            lobby_list.bindItem = (element, index) =>
            {
                if (index < 0 || index >= lobbies.Count) return;

                var lobby = lobbies[index];
                element.Q<Label>("nickname").text = lobby.Name;

                var max_number_of_players = lobby.MaxPlayers;
                var current_number_of_players = lobby.Players?.Count ?? 0;
                element.Q<Label>("slots").text = $"{current_number_of_players}/{max_number_of_players}";
            };

            lobby_list.selectionType = SelectionType.Single;
            lobby_list.itemsSource = lobbies;

            lobby_list.selectionChanged += async items =>
            {
                foreach (var it in items)
                {
                    if (it is not Lobby lobby) continue;
                    
                    var nickname = GetNickname();
                    var joined_lobby = await lobby_controller.JoinLobby(lobby.Id, nickname);

                    if (joined_lobby != null) ShowScreen(lobby_screen);

                    break;
                }
            };
        }

        private async Task ReloadLobbies()
        {
            lobbies.Clear();
            lobbies = await lobby_controller.ListLobbies();
            lobby_list.itemsSource = lobbies;
            lobby_list.Rebuild();
            lobby_list.ClearSelection();
            lobby_list.selectedIndex = -1;
        }

        private async void HandleLobbyChanged(Lobby lobby)
        {
            try
            {
                ClearSlots("Waiting for players...");

                if (lobby == null)
                {
                    ShowScreen(main_menu_screen);

                    return;
                }

                var count = Math.Min(player_slots.Length, lobby.Players?.Count ?? 0);

                for (var i = 0; i < count; i++)
                {
                    if (lobby.Players == null) continue;
                
                    var player = lobby.Players[i];
                    var nickname = "Player";

                    if (player.Data != null && player.Data.TryGetValue("Nickname", out var nick)) nickname = nick.Value;
            
                    player_slots[i].text = nickname;
                }

                if (lobby_controller.is_host || client_connecting) return;
                if (lobby.Data == null || !lobby.Data.TryGetValue("game_started", out var game) || game.Value != "1" || !lobby.Data.TryGetValue("relay_join_code", out var code)) return;
            
                client_connecting = true;

                if (!await RelayController.JoinRelay(code.Value)) client_connecting = false;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void ClearSlots(string text)
        {
            foreach (var t in player_slots)
            {
                t.text = text;
            }
        }
    }
}
