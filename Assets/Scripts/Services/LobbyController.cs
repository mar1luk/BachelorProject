using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;

namespace Services
{
    public class LobbyController : MonoBehaviour
    {
        public event Action<Lobby> OnLobbyChanged;
        public bool is_host;
    
        private Lobby host_lobby;
        private Lobby joined_lobby;
        
        private float heartbeat_timer;
        private float polling_timer;
    
        private async void Start()
        {
            try
            {
                await UnityServices.InitializeAsync();

                AuthenticationService.Instance.SignedIn += () =>
                {
                    Debug.Log("Signed in: " + AuthenticationService.Instance.PlayerId);
                };
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void Update()
        {
            HandleHeartbeat();
            HandlePolling();
        }

        private async void HandleHeartbeat()
        {
            try
            {
                if (host_lobby == null) return;
        
                heartbeat_timer -= Time.deltaTime;

                if (!(heartbeat_timer < 0)) return;
            
                const float max = 15;
            
                heartbeat_timer = max;

                try
                {
                    await LobbyService.Instance.SendHeartbeatPingAsync(host_lobby.Id);
                }
                catch (LobbyServiceException e)
                {
                    Debug.LogException(e);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async void HandlePolling()
        {
            try
            {
                if (joined_lobby == null) return;
        
                polling_timer -= Time.deltaTime;

                if (!(polling_timer < 0)) return;
            
                const float max = 1.1f;
            
                polling_timer = max;

                try
                {
                    var lobby = await LobbyService.Instance.GetLobbyAsync(joined_lobby.Id);
                
                    joined_lobby = lobby;
                
                    OnLobbyChanged?.Invoke(lobby);
                }
                catch (LobbyServiceException e)
                {
                    Debug.LogException(e);
                
                    joined_lobby = null;
                    is_host = false;
                    OnLobbyChanged?.Invoke(null);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        public async Task<Lobby> CreateLobby(string nickname)
        {
            try
            {
                var options = new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Player = new Unity.Services.Lobbies.Models.Player
                    {
                        Data = new Dictionary<string, PlayerDataObject>
                        {
                            { "Nickname", new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, nickname) }
                        }
                    }
                };

                var lobby_name = nickname + "'s lobby";
                var lobby = await LobbyService.Instance.CreateLobbyAsync(lobby_name, 4, options);
            
                host_lobby = lobby;
                joined_lobby = lobby;
                is_host = true;
            
                OnLobbyChanged?.Invoke(lobby);

                return lobby;
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);

                return null;
            }
        }

        public async Task<List<Lobby>> ListLobbies()
        {
            try
            {
                var options = new QueryLobbiesOptions
                {
                    Count = 10,
                    Filters = new List<QueryFilter>()
                    {
                        new QueryFilter(field: QueryFilter.FieldOptions.AvailableSlots, op: QueryFilter.OpOptions.GT, value: "0")
                    },
                    Order = new List<QueryOrder>()
                    {
                        new QueryOrder(asc: false, field: QueryOrder.FieldOptions.Created)
                    }
                };

                var lobbies = await LobbyService.Instance.QueryLobbiesAsync(options);
                
                return lobbies.Results;
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);
            
                return new List<Lobby>();
            }
        }

        public async Task<Lobby> JoinLobby(string lobby_id, string nickname)
        {
            try
            {
                var options = new JoinLobbyByIdOptions
                {
                    Player = new Unity.Services.Lobbies.Models.Player
                    {
                        Data = new Dictionary<string, PlayerDataObject>
                        {
                            { "Nickname", new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, nickname) }
                        }
                    }
                };

                var lobby = await LobbyService.Instance.JoinLobbyByIdAsync(lobby_id,  options);

                host_lobby = null;
                joined_lobby = lobby;
                is_host = false;
                
                OnLobbyChanged?.Invoke(lobby);

                return lobby;
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);

                return null;
            }
        }

        public async Task LeaveLobby()
        {
            if (joined_lobby == null) return;
        
            try
            {
                if (is_host) await LobbyService.Instance.DeleteLobbyAsync(joined_lobby.Id);
                else await LobbyService.Instance.RemovePlayerAsync(joined_lobby.Id, AuthenticationService.Instance.PlayerId);

                host_lobby = null;
                joined_lobby = null;
                is_host = false;
                
                OnLobbyChanged?.Invoke(null);
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);
            }
        }

        public async Task SetGameData(string join_code)
        {
            if (join_code == null) return;

            try
            {
                var options = new UpdateLobbyOptions
                {
                    Data = new Dictionary<string, DataObject>
                    {
                        { "relay_join_code", new DataObject(DataObject.VisibilityOptions.Member, join_code) },
                        { "game_started", new DataObject(DataObject.VisibilityOptions.Member, "1") }
                    }
                };

                joined_lobby = await LobbyService.Instance.UpdateLobbyAsync(joined_lobby.Id, options);

                OnLobbyChanged?.Invoke(joined_lobby);
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);
            }
        }
    }
}
