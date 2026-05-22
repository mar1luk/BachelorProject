using UI;
using Unity.Collections;
using Unity.Netcode;

namespace Player
{
    public class PlayerScript : NetworkBehaviour
    {
        public NetworkVariable<FixedString32Bytes> player_nickname;
        public NetworkList<int> cards_in_hand;
        public NetworkList<int> cards_in_area;
        public NetworkList<int> active_abilities;
        public NetworkVariable<int> main_card;

        private void Awake()
        {
            cards_in_hand = new NetworkList<int>();
            cards_in_area = new NetworkList<int>();
            active_abilities = new NetworkList<int>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
        
            if (IsOwner) SetNicknameServerRpc(MainMenuController.local_nickname);
        }
    
        [ServerRpc]
        private void SetNicknameServerRpc(FixedString32Bytes nickname)
        {
            player_nickname.Value = nickname;
        }

        public void AddCardToHand(int id)
        {
            if (!IsServer) return;
        
            cards_in_hand.Add(id);
        }

        public void RemoveCardFromHand(int index)
        {
            if (!IsServer) return;
            if (index < 0 || index >= cards_in_hand.Count) return;
            
            var id = cards_in_hand[index];
            cards_in_hand.RemoveAt(index);
        }

        public void AddCardToArea(int id)
        {
            if (!IsServer) return;
        
            cards_in_area.Add(id);
        }

        public void ActivateAbility(int card_id)
        {
            if (!IsServer) return;

            if (active_abilities.Contains(card_id)) return;
        
            active_abilities.Add(card_id);
        }

        public void DeactivateAbility(int card_id)
        {
            if (!IsServer) return;
        
            if (active_abilities.Contains(card_id)) active_abilities.Remove(card_id);
        }

        public void SetMainCard(int card_id)
        {
            if (!IsServer) return;

            main_card.Value = card_id;
        }
    }
}