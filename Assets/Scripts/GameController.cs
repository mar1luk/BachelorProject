using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using DG.Tweening;
using Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class GameController : NetworkBehaviour
{
    [SerializeField] private CardDatabase database;
    [SerializeField] private DiceController dice;
    [SerializeField] private CardRenderer card_renderer;

    public NetworkList<int> discard_pile;
    public NetworkVariable<int> current_turn_index = new();
    public NetworkVariable<TurnPhase> current_phase = new();
    public System.Action OnTurnDataChanged;
    public System.Action OnGameOverDataChanged;
    private bool setup_completed;
    
    /* Variables for abilities: select enemy hero card and... */ 
    public NetworkVariable<EnemyHeroSelectionMode> enemy_hero_target_mode = new();
    public NetworkVariable<ulong> enemy_hero_selection_client_id = new();
    
    /* Variables for abilities with player selecting his heroes: */
    public NetworkVariable<ulong> player_selecting_his_hero_client_id = new();
    public NetworkVariable<PlayerHeroSelectionMode> player_selecting_his_hero_mode = new();
    public NetworkVariable<SelectionSource> player_selecting_his_hero_source = new();
    private NetworkList<int> player_hand_indices;
    private NetworkList<int> player_area_indices;
    
    /* Variables for the end of the game: */
    public NetworkVariable<bool> is_game_over = new();
    public NetworkVariable<ulong> winner_id = new();
    public NetworkVariable<FixedString32Bytes> winner_nickname = new();
    
    public enum TurnPhase : byte
    {
        Draw, Action, Discard
    }

    public enum PlayerHeroSelectionMode : byte
    {
        None, PickAnotherHero, UseAbility, RollADiceForAbility
    }

    public enum SelectionSource : byte
    {
        None, Hand, Area
    }

    public enum EnemyHeroSelectionMode : byte
    {
        None, ReturnHeroCardToOpponentHand, StealHeroCardToYourHand,  StealHeroCardToYourArea, DestroyHeroCard
    }
    
    private void Awake()
    {
        discard_pile = new NetworkList<int>();
        player_hand_indices = new NetworkList<int>();
        player_area_indices = new  NetworkList<int>();
    }
    
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        current_turn_index.OnValueChanged += OnTurnIndexChanged;
        current_phase.OnValueChanged += OnPhaseChanged;
        is_game_over.OnValueChanged += OnGameOverChanged;
        winner_nickname.OnValueChanged += OnWinnerChanged;

        if (!IsServer) return;
        
        database.CreateDeck();
            
        current_turn_index.Value = 0;
        current_phase.Value = TurnPhase.Draw;
        
        ResetPlayerHeroSelection();

        enemy_hero_target_mode.Value = EnemyHeroSelectionMode.None;
        enemy_hero_selection_client_id.Value = ulong.MaxValue;

        StartCoroutine(SetupGame());
        
        OnTurnDataChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        current_turn_index.OnValueChanged -= OnTurnIndexChanged;
        current_phase.OnValueChanged -= OnPhaseChanged;
        
        base.OnNetworkDespawn();
    }

    private void OnTurnIndexChanged(int old_index, int new_index)
    {
        OnTurnDataChanged?.Invoke();
    }

    private void OnPhaseChanged(TurnPhase old_index, TurnPhase new_index)
    {
        OnTurnDataChanged?.Invoke();
    }

    private void OnGameOverChanged(bool old_value, bool new_value)
    {
        OnGameOverDataChanged?.Invoke();
    }

    private void OnWinnerChanged(FixedString32Bytes old_value, FixedString32Bytes new_value)
    {
        OnGameOverDataChanged?.Invoke();
    }
    
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DrawCardRpc(RpcParams rpcParams = default)
    {
        if (is_game_over.Value) return;
        if (!setup_completed) return;
        if (IsAnySelectionActive()) return;
        if (current_phase.Value == TurnPhase.Discard) return;

        CheckDeckCount();
        if (database.deck.Count == 0) return;

        var client_id = rpcParams.Receive.SenderClientId;
        
        if (!IsPlayerTurn(client_id)) return;

        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;

        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player =  player_object.GetComponent<PlayerScript>();
        if (player == null) return;

        var card_id = database.deck[0];
        database.deck.RemoveAt(0);
        
        player.AddCardToHand(card_id);
        
        if (current_phase.Value == TurnPhase.Draw) current_phase.Value = TurnPhase.Action;
        else FinishTurnOrStartDiscardPhase(player);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PlayHeroCardRpc(int index, RpcParams rpcParams = default)
    {
        if (is_game_over.Value) return;
        if (!setup_completed) return;
        if (IsAnySelectionActive()) return;
        
        var client_id = rpcParams.Receive.SenderClientId;
        
        if (!IsPlayerTurn(client_id)) return;
        if (current_phase.Value != TurnPhase.Action) return;
        
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;
        
        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player = player_object.GetComponent<PlayerScript>();
        if (player == null) return;
        
        if (index < 0 || index >= player.cards_in_hand.Count) return;
        
        var card_id = player.cards_in_hand[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return;

        if (card.GetCardType() != CardType.Hero) return;
        if (!CanPlayerPlayHeroCard(player, card)) return;

        var target_area_index = player.cards_in_area.Count;
        var hand_count = player.cards_in_hand.Count;
        
        PlayHeroAnimationRpc(client_id, card_id, index, target_area_index, hand_count);
        
        player.RemoveCardFromHand(index);
        
        var sequence = DOTween.Sequence();
        sequence.AppendInterval(4.1f);
        sequence.OnComplete(() =>
        {
            player.AddCardToArea(card_id);
            
            if (database.GetCardByID(player.main_card.Value).GetCardSign() == card.GetCardSign())
            {
                if (CanPlayerUseHeroAbility(player))
                {
                    if (RollADiceAndCheckAbility(player, card, card.GetUpgradedMinValue()))
                    {
                        if (ResolveHeroAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
                    }
                    else FinishTurnOrStartDiscardPhase(player);
                }
                else  FinishTurnOrStartDiscardPhase(player);
            }
            else
            {
                if (CanPlayerUseHeroAbility(player))
                {
                    if (RollADiceAndCheckAbility(player, card, card.GetNormalMinValue()))
                    {
                        if (ResolveHeroAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
                    }
                    else FinishTurnOrStartDiscardPhase(player);
                }
                else FinishTurnOrStartDiscardPhase(player);
            }
        });
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PlayActionCardRpc(int index, RpcParams rpcParams = default)
    {
        if (is_game_over.Value) return;
        if (!setup_completed) return;
        if (IsAnySelectionActive()) return;
        
        var client_id = rpcParams.Receive.SenderClientId;
        
        if (!IsPlayerTurn(client_id)) return;
        if (current_phase.Value != TurnPhase.Action) return;
        
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;
        
        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player =  player_object.GetComponent<PlayerScript>();
        if (player == null) return;

        if (index < 0 || index >= player.cards_in_hand.Count) return;
        
        var card_id = player.cards_in_hand[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return;
        
        if (card.GetCardType() == CardType.Hero) return;
        
        var hand_count = player.cards_in_hand.Count;
        PlayActionAnimationRpc(client_id, card_id, index, hand_count);
        
        player.RemoveCardFromHand(index);
        
        var sequence = DOTween.Sequence();
        sequence.AppendInterval(0.3f);
        sequence.OnComplete(() =>
        {
            discard_pile.Add(card_id);
            
            if (ResolveActionAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
        });
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SelectEnemyHeroTargetRpc(int index, ulong target_id, RpcParams rpcParams = default)
    {
        if (!IsEnemyHeroSelectionActive()) return;
        
        var client_id = rpcParams.Receive.SenderClientId;

        if (enemy_hero_selection_client_id.Value != client_id) return;
        
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;
        
        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player = player_object.GetComponent<PlayerScript>();
        if (player == null) return;

        var players = GetTurnOrder();
        PlayerScript target_player = null;

        foreach (var p in players)
        {
            if (p != null && p.OwnerClientId == target_id)
            {
                target_player = p;

                break;
            }
        }

        if (target_player == null) return;
        if (target_player.OwnerClientId == client_id) return;

        if (index < 0 || index >= target_player.cards_in_area.Count) return;
        
        var card_id =  target_player.cards_in_area[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return;

        if (card.GetCardType() != CardType.Hero) return;
        
        switch (enemy_hero_target_mode.Value)
        {
            case EnemyHeroSelectionMode.ReturnHeroCardToOpponentHand:
                target_player.DeactivateAbility(card_id);
                target_player.cards_in_area.RemoveAt(index);
                target_player.AddCardToHand(card_id);
                break;
            case EnemyHeroSelectionMode.StealHeroCardToYourHand:
                target_player.DeactivateAbility(card_id);
                target_player.cards_in_area.RemoveAt(index);
                player.AddCardToHand(card_id);
                break;
            case EnemyHeroSelectionMode.StealHeroCardToYourArea:
                target_player.DeactivateAbility(card_id);
                target_player.cards_in_area.RemoveAt(index);
                player.AddCardToArea(card_id);
                break;
            case EnemyHeroSelectionMode.DestroyHeroCard:
                if (!CanHeroBeDestroyed(target_player, card_id)) return;
                
                target_player.DeactivateAbility(card_id);
                target_player.cards_in_area.RemoveAt(index);
                discard_pile.Add(card_id);
                break;
        }
        
        EndEnemyHeroTargetSelection();
        FinishTurnOrStartDiscardPhase(player);
    }
    
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SelectOwnHeroRpc(int index, RpcParams rpcParams = default)
    {
        if (!IsPlayerHeroSelectionActive()) return;

        var client_id = rpcParams.Receive.SenderClientId;
        if (player_selecting_his_hero_client_id.Value != client_id) return;
        
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;

        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player = player_object.GetComponent<PlayerScript>();
        if (player == null) return;

        switch (player_selecting_his_hero_source.Value)
        {
            case SelectionSource.None:
                break;
            case SelectionSource.Hand:
                HandleHandHeroSelection(player, index);
                break;
            case SelectionSource.Area:
                HandleAreaHeroSelection(player, index);
                break;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DiscardCardRpc(int index, RpcParams rpcParams = default)
    {
        if (is_game_over.Value) return;
        if (!setup_completed) return;
        if (IsAnySelectionActive()) return;
        
        var client_id = rpcParams.Receive.SenderClientId;

        if (!IsPlayerTurn(client_id)) return;
        if (current_phase.Value != TurnPhase.Discard) return;
        
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(client_id, out var client)) return;
        
        var player_object = client.PlayerObject;
        if (player_object == null) return;
        
        var player = player_object.GetComponent<PlayerScript>();
        if (player == null) return;
        
        if (index < 0 || index >= player.cards_in_hand.Count) return;
        
        var card_id =  player.cards_in_hand[index];
        var hand_count = player.cards_in_hand.Count;
        
        PlayActionAnimationRpc(client_id, card_id, index, hand_count);
        
        player.RemoveCardFromHand(index);
        
        var sequence = DOTween.Sequence();
        sequence.AppendInterval(0.3f);
        sequence.OnComplete(() =>
        {
            discard_pile.Add(card_id);
            
            if (player.cards_in_hand.Count <= 5) AdvanceTurn();
        });
    }

    [Rpc(SendTo.Everyone)]
    private void PlayHeroAnimationRpc(ulong client_id, int card_id, int index, int target_index, int count)
    {
        if (card_renderer == null) return;
        
        card_renderer.PlayHeroAnimation(client_id, card_id, index, target_index, count);
    }

    [Rpc(SendTo.Everyone)]
    private void PlayActionAnimationRpc(ulong client_id, int card_id, int index, int count)
    {
        if (card_renderer == null) return;
        
        card_renderer.PlayActionAnimation(client_id, card_id, index, count);
    }

    private static List<PlayerScript> GetTurnOrder()
    {
        if (NetworkManager.Singleton == null) return new List<PlayerScript>();
        
        return NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Where(o => o != null && o.IsPlayerObject).Select(o => o.GetComponent<PlayerScript>()).Where(p => p != null && p.IsSpawned).OrderBy(p => p.OwnerClientId).ToList();
    }

    public PlayerScript GetCurrentPlayer()
    {
        var players = GetTurnOrder();
        
        if (players.Count == 0) return null;
        if (current_turn_index.Value < 0 || current_turn_index.Value >= players.Count) return null;
        
        return players[current_turn_index.Value];
    }

    private bool IsPlayerTurn(ulong client_id)
    {
        var current_player = GetCurrentPlayer();
        
        return current_player != null && current_player.OwnerClientId == client_id;
    }

    private void AdvanceTurn()
    {
        if (!IsServer) return;
        
        var players =  GetTurnOrder();
        if (players.Count == 0) return;
        
        current_turn_index.Value = (current_turn_index.Value + 1) % players.Count;
        current_phase.Value = TurnPhase.Draw;
    }

    private bool ResolveHeroAbility(PlayerScript player, CardSO card)
    {
        if (player == null || card == null) return true;

        switch (card.GetCardAbilityType())
        {
            case CardAbilityType.None:
                break;
            case CardAbilityType.DrawCard:
                GiveCardToPlayerFromDeck(player);
                break;
            case CardAbilityType.TakeLastCardFromDiscardPile:
                GiveCardToPlayerHandFromDiscardPile(player);
                break;
            case CardAbilityType.TakeLastHeroCardFromDiscardPile:
                GiveHeroToPlayerHandFromDiscardPile(player);
                break;
            case CardAbilityType.UseLastHeroCardFromDiscardPile:
                GiveHeroToPlayerAreaFromDiscardPile(player);
                break;
            case CardAbilityType.BlockOthersFromPlayingFireHeroes:
            case CardAbilityType.BlockOthersFromPlayingAirHeroes:
            case CardAbilityType.BlockOthersFromPlayingEarthHeroes:
            case CardAbilityType.BlockOthersFromPlayingWaterHeroes:
                player.ActivateAbility(card.GetCardID());
                break;
            case CardAbilityType.AddAnotherHeroCard:
                return StartPlayerHeroSelection(player, SelectionSource.Hand, PlayerHeroSelectionMode.PickAnotherHero);
            case CardAbilityType.ReturnHeroCardToOpponentHand:
                return StartEnemyHeroSelection(player, EnemyHeroSelectionMode.ReturnHeroCardToOpponentHand);
            case CardAbilityType.StealHeroCardToYourHand:
                return StartEnemyHeroSelection(player, EnemyHeroSelectionMode.StealHeroCardToYourHand);
            case CardAbilityType.StealHeroCardToYourArea:
                return StartEnemyHeroSelection(player,  EnemyHeroSelectionMode.StealHeroCardToYourArea);
            case CardAbilityType.DestroyEnemyHeroCard:
                return StartEnemyHeroSelection(player, EnemyHeroSelectionMode.DestroyHeroCard);
            case CardAbilityType.BlockOthersFromUsingAbilities:
                player.ActivateAbility(card.GetCardID());
                break;
            case CardAbilityType.ProtectOtherHeroesFromDestruction:
                player.ActivateAbility(card.GetCardID());
                break;
        }

        return true;
    }

    private bool ResolveActionAbility(PlayerScript player, CardSO card)
    {
        if (player == null || card == null) return true;

        switch (card.GetCardAbilityType())
        {
            case CardAbilityType.None:
                break;
            case CardAbilityType.DestroyHeroActionEffect:
                return StartEnemyHeroSelection(player, EnemyHeroSelectionMode.DestroyHeroCard);
            case CardAbilityType.StealHeroActionEffect:
                return StartEnemyHeroSelection(player, EnemyHeroSelectionMode.StealHeroCardToYourArea);
            case CardAbilityType.DrawCardsActionEffect:
                GiveCardToPlayerFromDeck(player);
                GiveCardToPlayerFromDeck(player);
                break;
            case CardAbilityType.UseAbilityActionEffect:
                return StartPlayerHeroSelection(player, SelectionSource.Area, PlayerHeroSelectionMode.UseAbility);
            case CardAbilityType.RollADiceActionEffect:
                return StartPlayerHeroSelection(player, SelectionSource.Area, PlayerHeroSelectionMode.RollADiceForAbility);
        }

        return true;
    }

    private void GiveCardToPlayerFromDeck(PlayerScript player)
    {
        CheckDeckCount();
        if (database.deck.Count == 0) return;
        
        var card_id = database.deck[0];
        database.deck.RemoveAt(0);
        player.AddCardToHand(card_id);
    }

    private void GiveCardToPlayerHandFromDiscardPile(PlayerScript player)
    {
        if (discard_pile.Count == 0) return;
        
        var card_id = discard_pile[^1];
        discard_pile.RemoveAt(discard_pile.Count - 1);
        player.AddCardToHand(card_id);
    }

    private void GiveHeroToPlayerHandFromDiscardPile(PlayerScript player)
    {
        if (discard_pile.Count == 0) return;

        for (var i = discard_pile.Count - 1; i >= 0; i--)
        {
            var card_id = discard_pile[i];
            var card = database.GetCardByID(card_id);
            if (card == null) return;
            
            if (card.GetCardType() != CardType.Hero) continue;
            
            discard_pile.RemoveAt(i);
            player.AddCardToHand(card_id);

            return;
        }
    }

    private void GiveHeroToPlayerAreaFromDiscardPile(PlayerScript player)
    {
        if (discard_pile.Count == 0) return;

        for (var i = discard_pile.Count - 1; i >= 0; i--)
        {
            var card_id = discard_pile[i];
            var card = database.GetCardByID(card_id);
            if (card == null) return;
            
            if (card.GetCardType() != CardType.Hero) continue;
            
            discard_pile.RemoveAt(i);
            player.AddCardToArea(card_id);

            return;
        }
    }

    private bool CanPlayerPlayHeroCard(PlayerScript player, CardSO card)
    {
        return !IsElementBlocked(player, card.GetCardElement());
    }

    private bool IsElementBlocked(PlayerScript player, CardElement element)
    {
        var players = GetTurnOrder();

        foreach (var p in players)
        {
            if (p == null || p == player) continue;

            foreach (var card_id in p.active_abilities)
            {
                var card = database.GetCardByID(card_id);
                if (card == null) continue;

                switch (element)
                {
                    case CardElement.Earth:
                        if (card.GetCardAbilityType() == CardAbilityType.BlockOthersFromPlayingEarthHeroes) return true;
                        break;
                    case CardElement.Water:
                        if (card.GetCardAbilityType() == CardAbilityType.BlockOthersFromPlayingWaterHeroes) return true;
                        break;
                    case CardElement.Air:
                        if (card.GetCardAbilityType() == CardAbilityType.BlockOthersFromPlayingAirHeroes) return true;
                        break;
                    case CardElement.Fire:
                        if (card.GetCardAbilityType() == CardAbilityType.BlockOthersFromPlayingFireHeroes) return true;
                        break;
                }
            }
        }

        return false;
    }

    public bool IsIndexValid(int index, SelectionSource source)
    {
        switch (source)
        {
            case SelectionSource.None:
                break;
            case SelectionSource.Hand:
                foreach (var valid_index in player_hand_indices)
                {
                    if (valid_index == index) return true;
                }

                break;
            case SelectionSource.Area:
                foreach (var valid_index in player_area_indices)
                {
                    if  (valid_index == index) return true;
                }

                break;
        }

        return false;
    }

    private bool StartEnemyHeroSelection(PlayerScript player, EnemyHeroSelectionMode mode)
    {
        var players = GetTurnOrder();

        foreach (var p in players)
        {
            if (p == null || p == player) continue;

            for (var i = 0; i < p.cards_in_area.Count; i++)
            {
                var card_id = p.cards_in_area[i];
                var card = database.GetCardByID(card_id);
                if (card == null) continue;

                if (card.GetCardType() != CardType.Hero) continue;

                enemy_hero_target_mode.Value = mode;
                enemy_hero_selection_client_id.Value = player.OwnerClientId;

                return false;
            }
        }

        return true;
    }

    private void EndEnemyHeroTargetSelection()
    {
        enemy_hero_target_mode.Value = EnemyHeroSelectionMode.None;
        enemy_hero_selection_client_id.Value = ulong.MaxValue;
    }

    public bool IsEnemyHeroSelectionActive()
    {
        return enemy_hero_target_mode.Value !=  EnemyHeroSelectionMode.None;
    }

    public bool IsPlayerSelectingEnemyHeroTarget()
    {
        return IsEnemyHeroSelectionActive() && enemy_hero_selection_client_id.Value == NetworkManager.Singleton.LocalClientId;
    }

    public bool IsEnemyHeroSelectable(ulong target_id, int index)
    {
        if (!IsPlayerSelectingEnemyHeroTarget()) return false;
        if (target_id == NetworkManager.Singleton.LocalClientId) return false;
        
        var players = GetTurnOrder();
        PlayerScript target_player = null;

        foreach (var p in players)
        {
            if (p != null && p.OwnerClientId == target_id)
            {
                target_player = p;
                            
                break;
            }
        }
        
        if (target_player == null) return false;
        if (index < 0 || index >= target_player.cards_in_area.Count) return false;
        
        var card_id = target_player.cards_in_area[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return false;

        switch (enemy_hero_target_mode.Value)
        {
            case EnemyHeroSelectionMode.None:
                break;
            case EnemyHeroSelectionMode.ReturnHeroCardToOpponentHand:
                return true;
            case EnemyHeroSelectionMode.StealHeroCardToYourHand:
                return true;
            case EnemyHeroSelectionMode.StealHeroCardToYourArea:
                return true;
            case EnemyHeroSelectionMode.DestroyHeroCard:
                return CanHeroBeDestroyed(target_player, card_id);
        }

        return false;
    }

    private bool CanPlayerUseHeroAbility(PlayerScript player)
    {
        var players = GetTurnOrder();

        foreach (var p in players)
        {
            if (p == null || p == player) continue;

            foreach (var card_id in p.active_abilities)
            {
                if (database.GetCardByID(card_id).GetCardAbilityType() == CardAbilityType.BlockOthersFromUsingAbilities) return false;
            }
        }

        return true;
    }

    private bool CanAbilityBeUsed(int min_value)
    {
        return dice.GetDiceSum() >= min_value;
    }

    private bool RollADiceAndCheckAbility(PlayerScript player, CardSO card, int min_value)
    {
        if (player == null || card == null) return false;
        
        dice.RollDice(player.player_nickname.Value, card.GetCardName());
        
        var success = CanAbilityBeUsed(min_value);
        
        dice.SetRollResult(success);

        return success;
    }
    
    private void ResetPlayerHeroSelection()
    {
        player_selecting_his_hero_mode.Value = PlayerHeroSelectionMode.None;
        player_selecting_his_hero_client_id.Value = ulong.MaxValue;
        player_selecting_his_hero_source.Value = SelectionSource.None;
        player_hand_indices.Clear();
        player_area_indices.Clear();
    }
    
    private bool StartPlayerHeroSelection(PlayerScript player, SelectionSource source, PlayerHeroSelectionMode mode)
    {
        ResetPlayerHeroSelection();

        switch (source)
        {
            case SelectionSource.None:
                return true;
            case SelectionSource.Hand:
                for (var i = 0; i < player.cards_in_hand.Count; i++)
                {
                    var card_id = player.cards_in_hand[i];
                    var card = database.GetCardByID(card_id);
                    if (card == null) continue;

                    if (card.GetCardType() != CardType.Hero) continue;
                    if (!CanPlayerPlayHeroCard(player, card)) continue;
                    
                    player_hand_indices.Add(i);
                }

                if (player_hand_indices.Count == 0) return true;

                break;
            case SelectionSource.Area:
                for (var i = 0; i < player.cards_in_area.Count; i++)
                {
                    var card_id = player.cards_in_area[i];
                    var card =  database.GetCardByID(card_id);
                    if (card == null) continue;

                    if (card.GetCardType() != CardType.Hero) continue;
                    if (!CanPlayerUseHeroAbility(player)) continue;
                    
                    player_area_indices.Add(i);
                }

                if (player_area_indices.Count == 0) return true;

                break;
        }

        player_selecting_his_hero_client_id.Value = player.OwnerClientId;
        player_selecting_his_hero_source.Value = source;
        player_selecting_his_hero_mode.Value = mode;

        return false;
    }

    private void HandleHandHeroSelection(PlayerScript player, int index)
    {
        if (!IsIndexValid(index, SelectionSource.Hand)) return;
        if (index < 0 || index >= player.cards_in_hand.Count) return;
        
        var card_id = player.cards_in_hand[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return;

        if (card.GetCardType() != CardType.Hero) return;
        if (!CanPlayerPlayHeroCard(player, card)) return;

        switch (player_selecting_his_hero_mode.Value)
        {
            case PlayerHeroSelectionMode.None:
                break;
            case PlayerHeroSelectionMode.PickAnotherHero:
                player.RemoveCardFromHand(index);
                player.AddCardToArea(card_id);
                ResetPlayerHeroSelection();
                FinishTurnOrStartDiscardPhase(player);
                break;
        }
    }

    private void HandleAreaHeroSelection(PlayerScript player, int index)
    {
        if (!IsIndexValid(index, SelectionSource.Area)) return;
        if (index < 0 || index >= player.cards_in_area.Count) return;
        
        var card_id = player.cards_in_area[index];
        var card = database.GetCardByID(card_id);
        if (card == null) return;

        if (card.GetCardType() != CardType.Hero) return;

        switch (player_selecting_his_hero_mode.Value)
        {
            case PlayerHeroSelectionMode.None:
                break;
            case PlayerHeroSelectionMode.UseAbility:
                ResetPlayerHeroSelection();

                if (CanPlayerUseHeroAbility(player))
                {
                    if (ResolveHeroAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
                }
                
                break;
            case PlayerHeroSelectionMode.RollADiceForAbility:
                ResetPlayerHeroSelection();
                
                if (database.GetCardByID(player.main_card.Value).GetCardSign() == card.GetCardSign())
                {
                    if (CanPlayerUseHeroAbility(player))
                    {
                        if (RollADiceAndCheckAbility(player, card, card.GetUpgradedMinValue()))
                        {
                            if (ResolveHeroAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
                        }
                        else FinishTurnOrStartDiscardPhase(player);
                    }
                    else FinishTurnOrStartDiscardPhase(player);
                }
                else
                {
                    if (CanPlayerUseHeroAbility(player))
                    {
                        if (RollADiceAndCheckAbility(player, card, card.GetNormalMinValue()))
                        {
                            if (ResolveHeroAbility(player, card)) FinishTurnOrStartDiscardPhase(player);
                        }
                        else FinishTurnOrStartDiscardPhase(player);
                    }
                    else FinishTurnOrStartDiscardPhase(player);
                }

                break;
        }
    }
    
    public bool IsPlayerHeroSelectionActive()
    {
        return player_selecting_his_hero_mode.Value != PlayerHeroSelectionMode.None;
    }

    public bool IsPlayerSelectingOwnHeroCard()
    {
        return IsPlayerHeroSelectionActive() && player_selecting_his_hero_client_id.Value == NetworkManager.Singleton.LocalClientId;
    }

    public bool IsPlayerSelectingOwnHeroCardFromHand()
    {
        return IsPlayerSelectingOwnHeroCard() && player_selecting_his_hero_source.Value == SelectionSource.Hand;
    }

    public bool IsPlayerSelectingOwnHeroCardFromArea()
    {
        return IsPlayerSelectingOwnHeroCard() && player_selecting_his_hero_source.Value == SelectionSource.Area;
    }

    public bool IsAnySelectionActive()
    {
        return IsPlayerHeroSelectionActive() || IsEnemyHeroSelectionActive();
    }

    public SelectionSource GetCurrentSelectionSource()
    {
        return player_selecting_his_hero_source.Value;
    }

    private IEnumerator SetupGame()
    {
        yield return new WaitForSeconds(3);

        var players = GetTurnOrder();

        for(var i = 0; i < players.Count; i++)
        {
            players[i].SetMainCard(database.GetRandomMainCard());
        }

        for (var i = 0; i < 3; i++)
        {
            foreach (var player in players)
            {
                GiveCardToPlayerFromDeck(player);
            }
        }

        setup_completed = true;
    }

    private bool CanHeroBeDestroyed(PlayerScript player, int target_id)
    {
        if (player == null) return false;

        foreach (var card_id in player.active_abilities)
        {
            var card = database.GetCardByID(card_id);
            if (card == null) continue;

            if (card.GetCardAbilityType() != CardAbilityType.ProtectOtherHeroesFromDestruction) continue;

            if (card_id != target_id) return false;
        }

        return true;
    }

    private void FinishTurnOrStartDiscardPhase(PlayerScript player)
    {
        if (!IsServer) return;
        if (player == null) return;
        if (is_game_over.Value) return;

        if (HasPlayerWon(player))
        {
            EndGame(player);

            return;
        }

        if (player.cards_in_hand.Count > 5)
        {
            current_phase.Value = TurnPhase.Discard;

            return;
        }
        
        AdvanceTurn();
    }

    public bool IsLocalPlayerTurn()
    {
        if (NetworkManager.Singleton == null) return false;
        
        return IsPlayerTurn(NetworkManager.Singleton.LocalClientId);
    }

    public bool IsDiscardPhaseForLocalPlayer()
    {
        return IsLocalPlayerTurn() && current_phase.Value == TurnPhase.Discard;
    }

    private bool HasPlayerWon(PlayerScript player)
    {
        if (player == null) return false;
        if (player.main_card.Value == 0) return false;

        var main_card = database.GetCardByID(player.main_card.Value);
        if (main_card == null) return false;

        var required_signs = GetSignsForElement(main_card.GetCardElement());
        if (required_signs.Count == 0) return false;

        var signs_in_area = new HashSet<CardSign>();

        for (var i = 0; i < player.cards_in_area.Count; i++)
        {
            var card_id = player.cards_in_area[i];
            var card = database.GetCardByID(card_id);
            if (card == null) continue;

            signs_in_area.Add(card.GetCardSign());
        }

        foreach (var sign in required_signs)
        {
            if (!signs_in_area.Contains(sign)) return false;
        }

        return true;
    }

    private List<CardSign> GetSignsForElement(CardElement element)
    {
        switch (element)
        {
            case CardElement.None:
                break;
            case CardElement.Fire:
                return new List<CardSign> { CardSign.Aries, CardSign.Leo, CardSign.Sagittarius };
            case CardElement.Water:
                return new List<CardSign> { CardSign.Cancer, CardSign.Scorpio, CardSign.Pisces };
            case CardElement.Earth:
                return new List<CardSign> { CardSign.Taurus, CardSign.Virgo, CardSign.Capricornus };
            case CardElement.Air:
                return new List<CardSign> { CardSign.Gemini, CardSign.Libra, CardSign.Aquarius };
        }
        
        return new List<CardSign>();
    }

    private void EndGame(PlayerScript player)
    {
        if (!IsServer) return;
        if (player == null) return;
        if (is_game_over.Value) return;
        
        is_game_over.Value = true;
        winner_id.Value = player.OwnerClientId;
        winner_nickname.Value = player.player_nickname.Value;
        
        ResetPlayerHeroSelection();
        EndEnemyHeroTargetSelection();
    }

    private void CheckDeckCount()
    {
        if (!IsServer) return;
        if (database == null) return;
        if (database.deck.Count > 0) return;
        if (discard_pile.Count == 0) return;

        var cards_to_shuffle = new List<int>();

        for (var i = 0; i < discard_pile.Count; i++)
        {
            cards_to_shuffle.Add(discard_pile[i]);
        }
        
        discard_pile.Clear();

        while (cards_to_shuffle.Count > 0)
        {
            var random_index = Random.Range(0, cards_to_shuffle.Count);
            database.deck.Add(cards_to_shuffle[random_index]);
            cards_to_shuffle.RemoveAt(random_index);
        }
    }
}
