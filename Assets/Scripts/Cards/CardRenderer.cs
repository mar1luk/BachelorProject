using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Splines;

namespace Cards
{
    public class CardRenderer : MonoBehaviour
    {
        [SerializeField] private GameObject prefab;
        [SerializeField] private PlayerSlots slot01;
        [SerializeField] private PlayerSlots slot02;
        [SerializeField] private PlayerSlots slot03;
        [SerializeField] private PlayerSlots slot04;
    
        [SerializeField] private Transform discard_pile;
        [SerializeField] private Transform rules;
        [SerializeField] private GameController controller;

        [SerializeField] private Transform deck;

        [SerializeField] private Transform animation_position;

        private readonly Dictionary<ulong, List<GameObject>> hand_cards = new();
        private readonly Dictionary<ulong, List<GameObject>> area_cards = new();
        private readonly Dictionary<ulong, GameObject> main_cards = new();
        private GameObject discard_pile_visual;
        private GameObject rules_visual;
        private int discard_pile_index = -1;

        private void Start()
        {
            InvokeRepeating(nameof(RenderAllCards), 0.1f, 0.2f);
        }

        private void RenderAllCards()
        {
            if (NetworkManager.Singleton == null) return;
            if (!NetworkManager.Singleton.IsListening) return;
        
            var players = NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Where(o => o != null && o.IsPlayerObject).Select(o => o.GetComponent<PlayerScript>()).Where(p => p != null && p.IsSpawned).OrderBy(p => p.OwnerClientId).ToList();
            if (players.Count == 0) return;
        
            var my_index = players.FindIndex(p => p.IsOwner);
            if (my_index < 0) return;
        
            var rotated = players.Skip(my_index).Concat(players.Take(my_index)).ToList();

            for (var i = 0; i < rotated.Count; i++)
            {
                var player = rotated[i];
                var slot = GetCorrectSlot(rotated.Count, i);
                if (slot == null || slot.GetHand() == null) continue;
            
                if (slot.GetHand() != null) RenderHand(player, slot.GetHand());
                if (slot.GetArea() != null) RenderArea(player, slot.GetArea());
                if (slot.GetMainCard() != null) RenderMainCards(player, slot.GetMainCard());
            }
        
            RenderDiscardPile();
            RenderRulesCard();
        }

        private PlayerSlots GetCorrectSlot(int player_count, int slot_index)
        {
            switch (player_count)
            {
                case 2:
                    if (slot_index == 0) return slot01;
                    if (slot_index == 1) return slot03;
                    break;
                case 3:
                    if (slot_index == 0) return slot01;
                    if (slot_index == 1) return slot02;
                    if (slot_index == 2) return slot04;
                    break;
                case 4:
                    if (slot_index == 0) return slot01;
                    if (slot_index == 1) return slot02;
                    if (slot_index == 2) return slot03;
                    if (slot_index == 3) return slot04;
                    break;
            }

            return null;
        }

        private void RenderHand(PlayerScript player, Transform hand)
        {
            if (!hand_cards.TryGetValue(player.OwnerClientId, out var visual))
            {
                visual = new List<GameObject>();
                hand_cards[player.OwnerClientId] = visual;
            }

            while (visual.Count < player.cards_in_hand.Count)
            {
                var next_card = Instantiate(prefab, hand);

                if (player.IsOwner && deck != null) next_card.transform.position = deck.position;
                else next_card.transform.position = hand.position;
                
                visual.Add(next_card);
            }

            while (visual.Count > player.cards_in_hand.Count)
            {
                var last_index = visual.Count - 1;
                var last_card = visual[last_index];
            
                visual.RemoveAt(last_index);

                if (last_card != null)
                {
                    last_card.transform.DOKill();
                    Destroy(last_card);
                }
            }

            var owner = player.IsOwner;
            var is_selecting_own_hand = owner && controller != null && controller.IsPlayerSelectingOwnHeroCardFromHand();

            for (var i = 0; i < visual.Count; i++)
            {
                var current_card = visual[i];
                if (current_card == null) continue;

                if (current_card.transform.parent != hand) current_card.transform.SetParent(hand);

                var card_data = current_card.GetComponent<CardPrefab>();
                if (card_data == null) continue;

                var is_selectable_own_hero = is_selecting_own_hand && controller.IsIndexValid(i, GameController.SelectionSource.Hand);
                var is_local_turn = owner && controller != null && controller.IsLocalPlayerTurn();
                var is_action_or_discard = controller != null && controller.current_phase.Value is GameController.TurnPhase.Action or GameController.TurnPhase.Discard;
                var can_drag = is_local_turn && is_action_or_discard && !controller.IsAnySelectionActive();
            
                card_data.SetCanHover(owner);
                card_data.SetCanDrag(can_drag);
                card_data.SetHoverType(CardPrefab.HoverType.Hand);
                card_data.SetHandIndex(i);
                card_data.SetOwnSelectionTarget(is_selectable_own_hero);
                card_data.SetCardData(player.cards_in_hand[i]);
            
                if (!card_data.GetIsHovered() && !card_data.GetIsDragging() && !card_data.GetAnimationInProgress()) SetPositionOfHandCard(current_card.transform, i, visual.Count, owner, is_selectable_own_hero);
            }
        }

        private void SetPositionOfHandCard(Transform card_transform, int index, int count, bool owner, bool lifted)
        {
            if (owner)
            {
                var spacing = 1f / count;
                var first_card_position = 0.5f - (count - 1) * spacing / 2;
                var spline_container = slot01.GetSpline();
                var spline = spline_container.Spline;

                var p = first_card_position + index * spacing;
                
                var local_spline_position = spline.EvaluatePosition(p);
                var local_forward = spline.EvaluateTangent(p);
                var local_up = spline.EvaluateUpVector(p);

                var world_position = spline_container.transform.TransformPoint(local_spline_position);
                var world_forward = spline_container.transform.TransformDirection(local_forward).normalized;
                var world_up = spline_container.transform.TransformDirection(local_up).normalized;
                
                var rotation = Quaternion.LookRotation(world_up, Vector3.Cross(world_up, world_forward));

                var depth = -spline_container.transform.forward * (index * 0.1f);
                
                world_position += depth;

                if (lifted) world_position += spline_container.transform.up * 0.5f;
                
                card_transform.DOKill();
                card_transform.DOMove(world_position, 0.25f);
                card_transform.DOLocalRotateQuaternion(rotation, 0.25f);
            }
            else
            {
                const float spacing = 1f;
                var start_x = -((count - 1) * spacing) * 0.5f;
                var start_z = -(count - 1) * spacing * 0.5f;

                card_transform.DOKill();
                card_transform.DOLocalMove(new Vector3(start_x + index * spacing, 0f, -(start_z + index * spacing)), 0.25f);
                card_transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
        }

        private void RenderArea(PlayerScript player, Transform area)
        {
            if (!area_cards.TryGetValue(player.OwnerClientId, out var visual))
            {
                visual = new List<GameObject>();
                area_cards[player.OwnerClientId] = visual;
            }
        
            while (visual.Count < player.cards_in_area.Count)
            {
                var next_card = Instantiate(prefab, area);
                visual.Add(next_card);
            }
        
            while (visual.Count > player.cards_in_area.Count)
            {
                var last_index = visual.Count - 1;
                var last_card = visual[last_index];
            
                visual.RemoveAt(last_index);

                if (last_card != null)
                {
                    last_card.transform.DOKill();
                    Destroy(last_card);
                }
            }

            var owner = player.IsOwner;
        
            for (var i = 0; i < visual.Count; i++)
            {
                var current_card = visual[i];
                if (current_card == null) continue;
            
                if (current_card.transform.parent != area) current_card.transform.SetParent(area);
            
                var card_data = current_card.GetComponent<CardPrefab>();
                if (card_data == null) continue;

                var is_enemy_target =  !owner && controller != null && controller.IsPlayerSelectingEnemyHeroTarget() && controller.IsEnemyHeroSelectable(player.OwnerClientId, i);
                var is_own_target = owner && controller != null && controller.IsPlayerSelectingOwnHeroCardFromArea() && controller.IsIndexValid(i, GameController.SelectionSource.Area);

                card_data.SetCanHover(true);
                card_data.SetCanDrag(false);
                card_data.SetHoverType(CardPrefab.HoverType.Area);
                card_data.SetCardData(player.cards_in_area[i]);
                card_data.SetEnemyOwnerClientId(player.OwnerClientId);
                card_data.SetAreaIndex(i);
                card_data.SetEnemyAreaTarget(is_enemy_target);
                card_data.SetOwnSelectionTarget(is_own_target);

                var card_is_active = player.active_abilities.Contains(card_data.GetCardID());
                
                if (!card_data.GetIsHovered() && !card_data.GetIsDragging() && !card_data.GetAnimationInProgress()) SetPositionOfAreaCard(current_card.transform, i, visual.Count, owner, is_enemy_target || is_own_target, card_is_active);
            }
        }

        private void SetPositionOfAreaCard(Transform card_transform, int index, int count, bool owner, bool lifted, bool active)
        {
            const float spacing = 1.1f;
            const float enemy_spacing = 0.9f;
            var start_x = -((count - 1) * spacing) * 0.5f;
            var lifting_offset = lifted ? -0.6f : 0f;

            if (active && !lifted)
            {
                if (owner)
                {
                    card_transform.localPosition = new Vector3(start_x + index * spacing, -1f + lifting_offset, 0f);
                    card_transform.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
                }
                else
                {
                    card_transform.localPosition = new Vector3(start_x + index * enemy_spacing, -1f + lifting_offset, 0f);
                    card_transform.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                }
                
                card_transform.DOKill();
                card_transform.DOLocalRotate(new Vector3(0f, 360f, 0f), 10f, RotateMode.LocalAxisAdd);
            }
            else if (owner)
            {
                card_transform.DOKill();
                card_transform.localPosition = new Vector3(start_x + index * spacing, -1f + lifting_offset, 0f);
                card_transform.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
                card_transform.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            }
            else
            {
                card_transform.DOKill();
                card_transform.localPosition = new Vector3(start_x + index * enemy_spacing, -1f + lifting_offset, 0f);
                card_transform.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                card_transform.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            }
        }

        private void RenderDiscardPile()
        {
            if (controller == null || discard_pile == null || controller.discard_pile == null) return;
        
            if (controller.discard_pile.Count == 0)
            {
                if (discard_pile_visual != null)
                {
                    discard_pile_visual.transform.DOKill();
                    Destroy(discard_pile_visual);
                    discard_pile_visual = null;
                    discard_pile_index = -1;
                }

                return;
            }

            var top_card_index = controller.discard_pile[^1];
        
            if (discard_pile_visual == null) discard_pile_visual = Instantiate(prefab, discard_pile);
        
            if (discard_pile_visual.transform.parent != discard_pile) discard_pile_visual.transform.SetParent(discard_pile);

            if (discard_pile_index == top_card_index) return;
        
            var card_data = discard_pile_visual.GetComponent<CardPrefab>();
            if (card_data == null) return;

            card_data.transform.localPosition = new Vector3(0f, -1.2f, 0f);
        
            card_data.SetCanHover(true);
            card_data.SetCanDrag(false);
            card_data.SetHoverType(CardPrefab.HoverType.DiscardPile);
            card_data.SetCardData(top_card_index);
        
            discard_pile_index = top_card_index;
        }

        private void RenderMainCards(PlayerScript player, Transform slot)
        {
            if (player.main_card.Value == 0) return;

            if (!main_cards.TryGetValue(player.OwnerClientId, out var visual) || visual == null)
            {
                visual = Instantiate(prefab, slot);
                main_cards[player.OwnerClientId] = visual;
            }
            
            if (visual.transform.parent != slot) visual.transform.SetParent(slot);
            
            var card_data = visual.GetComponent<CardPrefab>();
            if (card_data == null) return;
            
            var owner = player.IsOwner;
            
            card_data.SetCanHover(true);
            card_data.SetCanDrag(false);
            if (owner) card_data.SetHoverType(CardPrefab.HoverType.PlayerMainCard);
            else  card_data.SetHoverType(CardPrefab.HoverType.EnemyMainCard);
            card_data.SetOwnSelectionTarget(false);
            card_data.SetEnemyAreaTarget(false);
            card_data.SetCardData(player.main_card.Value);
        }

        private void RenderRulesCard()
        {
            if (rules_visual == null) rules_visual = Instantiate(prefab, rules);
            if (rules_visual.transform.parent != rules) rules_visual.transform.SetParent(rules);
            
            var card_data = rules_visual.GetComponent<CardPrefab>();
            if (card_data == null) return;

            card_data.SetCanHover(true);
            card_data.SetCanDrag(false);
            card_data.SetHoverType(CardPrefab.HoverType.Rules);
            card_data.SetCardData(99);
        }

        public void PlayHeroAnimation(ulong client_id, int card_id, int index, int target_index, int count)
        {
            StartCoroutine(PlayHeroAnimationCoroutine(client_id, card_id, index, target_index, count));
        }

        private PlayerSlots GetSlotForPlayer(ulong client_id)
        {
            if (NetworkManager.Singleton == null) return null;
            
            var players = NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Where(o => o != null && o.IsPlayerObject).Select(o => o.GetComponent<PlayerScript>()).Where(p => p != null && p.IsSpawned).OrderBy(p => p.OwnerClientId).ToList();
            var my_index = players.FindIndex(p => p.IsOwner);
            if (my_index < 0) return null;

            var rotated = players.Skip(my_index).Concat(players.Take(my_index)).ToList();

            for (var i = 0; i < rotated.Count; i++)
            {
                if (rotated[i].OwnerClientId == client_id) return GetCorrectSlot(rotated.Count, i);
            }

            return null;
        }

        private IEnumerator PlayHeroAnimationCoroutine(ulong client_id, int card_id, int index, int target_index, int count)
        {
            var slot = GetSlotForPlayer(client_id);
            if (slot == null || slot.GetHand() == null || slot.GetArea() == null) yield break;

            var ghost = Instantiate(prefab, transform);
            var ghost_card = ghost.GetComponent<CardPrefab>();
            if (ghost_card == null)
            {
                Destroy(ghost);
                
                yield break;
            }
            
            ghost_card.SetCardData(card_id);
            ghost_card.SetCanHover(false);
            ghost_card.SetCanDrag(false);
            ghost_card.SetHoverType(CardPrefab.HoverType.None);

            yield return null;

            var start_position = GetHandPositionForAnimation(slot, index, client_id, count);
            var center_position = animation_position.position;
            var end_position = GetAreaPositionForAnimation(slot, target_index, client_id) - new Vector3(0f, 2f, 0f);

            ghost.transform.position = start_position;
            ghost.transform.rotation = Quaternion.identity;
            ghost.transform.localScale = Vector3.one * 0.8f;
            
            var sequence = DOTween.Sequence();
            sequence.Append(ghost.transform.DOMove(center_position, 0.35f).SetEase(Ease.OutQuad));
            sequence.Join(ghost.transform.DOScale(Vector3.one * 1.2f, 0.35f).SetEase(Ease.OutQuad));
            sequence.AppendCallback(ghost_card.PlayHeroUsedAnimation);
            sequence.AppendInterval(3.5f);
            sequence.Append(ghost.transform.DOMove(end_position, 0.35f).SetEase(Ease.InOutQuad));
            sequence.Join(ghost.transform.DOScale(Vector3.one * 0.8f, 0.35f).SetEase(Ease.InOutQuad));
            sequence.OnComplete(() =>
            {
                if (ghost != null) Destroy(ghost);
            });
        }

        private Vector3 GetHandPositionForAnimation(PlayerSlots slot, int index, ulong client_id, int count)
        {
            var is_owner_slot = NetworkManager.Singleton.LocalClientId == client_id;

            if (is_owner_slot && slot.GetSpline() != null)
            {
                var spline_container = slot.GetSpline();
                var spline = spline_container.Spline;
                
                var spacing = 1f / count;
                var first_card_position = 0.5f - (count - 1) * spacing / 2f;
                var p = first_card_position + Mathf.Clamp(index, 0, count - 1) * spacing;

                var local_spline_position = spline.EvaluatePosition(p);
                var world_position = spline_container.transform.TransformPoint(local_spline_position);

                var depth = -spline_container.transform.forward * (index * 0.1f);
                world_position += depth;

                return world_position;
            }
            
            var hand = slot.GetHand();
            return hand.position + new Vector3(index * 0.4f, 0f, -index * 0.4f);
        }

        private Vector3 GetAreaPositionForAnimation(PlayerSlots slot, int index, ulong client_id)
        {
            var is_owner_slot = NetworkManager.Singleton.LocalClientId == client_id;
            
            const float spacing = 1.1f;
            const float enemySpacing = 0.9f;

            var area = slot.GetArea();
            var used_spacing = is_owner_slot ? spacing : enemySpacing;

            if (is_owner_slot) return area.position + new Vector3(index * used_spacing, 1.5f, 0f);
            
            return area.position + new Vector3(index * used_spacing, 0.5f, 0f);
        }

        public void PlayActionAnimation(ulong client_id, int card_id, int index, int count)
        {
            StartCoroutine(PlayActionAnimationCoroutine(client_id, card_id, index, count));
        }

        private IEnumerator PlayActionAnimationCoroutine(ulong client_id, int card_id, int index, int count)
        {
            var slot = GetSlotForPlayer(client_id);
            if (slot == null || slot.GetHand() == null || discard_pile == null) yield break;
            
            var ghost = Instantiate(prefab, transform);
            var ghost_card = ghost.GetComponent<CardPrefab>();
            if (ghost_card == null)
            {
                Destroy(ghost);
                
                yield break;
            }
            
            ghost_card.SetCardData(card_id);
            ghost_card.SetCanHover(false);
            ghost_card.SetCanDrag(false);
            ghost_card.SetHoverType(CardPrefab.HoverType.None);

            yield return null;
            
            var start_position = GetHandPositionForAnimation(slot, index, client_id, count);
            var end_position = discard_pile.position - new Vector3(0f, 1.5f, 1f);
            
            ghost.transform.position = start_position;
            ghost.transform.rotation = Quaternion.identity;
            ghost.transform.localScale = Vector3.one * 0.8f;
            
            var sequence = DOTween.Sequence();
            sequence.Append(ghost.transform.DOMove(end_position, 0.5f).SetEase(Ease.OutQuad));
            sequence.Join(ghost.transform.DOScale(Vector3.one * 0.8f, 0.5f).SetEase(Ease.OutQuad));
            sequence.OnComplete(() =>
            {
                if (ghost != null) Destroy(ghost);
            });
        }
    }
}
