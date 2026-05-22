using System.Collections.Generic;
using UnityEngine;

namespace Cards
{
    public class CardDatabase : MonoBehaviour
    {
        [SerializeField] private List<CardSO> main_cards;
        [SerializeField] private List<CardSO> playable_cards;
        [SerializeField] private List<CardSO> removable_main_cards;
        [SerializeField] private CardSO rules_card;
    
        [SerializeField] public List<int> deck;

        private void Awake()
        {
            removable_main_cards = new  List<CardSO>(main_cards);
        }
        
        public int GetRandomMainCard()
        {
            var random_number = Random.Range(0, removable_main_cards.Count);
            var main_card = removable_main_cards[random_number];
            
            removable_main_cards.RemoveAt(random_number);

            return main_card.GetCardID();
        }
    
        public CardSO GetCardByID(int id)
        {
            for (var i = 0; i < playable_cards.Count; i++)
            {
                if (playable_cards[i].GetCardID() == id) return playable_cards[i];
            }
        
            for (var i = 0; i < main_cards.Count; i++)
            {
                if (main_cards[i].GetCardID() == id) return main_cards[i];
            }
            
            if (rules_card.GetCardID() == id) return rules_card;

            return null;
        }

        public void CreateDeck()
        {
            var count = playable_cards.Count;
            var help = new List<CardSO>(playable_cards);

            for (var i = 0; i < count; i++)
            {
                var index = Random.Range(0,  help.Count);
            
                deck.Add(help[index].GetCardID());
                help.RemoveAt(index);
            }
        }
    }
}
