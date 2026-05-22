using UnityEngine;

namespace Cards
{
    [CreateAssetMenu(fileName = "Card", menuName = "Scriptable Objects/Card")]
    public class CardSO : ScriptableObject
    {
        [SerializeField] private int card_id;
        [SerializeField] private string card_name;
        [SerializeField] private string normal_description;
        [SerializeField] private string effect_description;
        [SerializeField] private int normal_min_value;
        [SerializeField] private int upgraded_min_value;
        [SerializeField] private CardType type;
        [SerializeField] private CardElement element;
        [SerializeField] private CardSign sign;
        [SerializeField] private GameObject model;
        [SerializeField] private CardAbilityType ability_type;

        public int GetCardID()
        {
            return card_id;
        }

        public string GetCardName()
        {
            return card_name;
        }

        public string GetNormalDescription()
        {
            return normal_description;
        }

        public string GetEffectDescription()
        {
            return effect_description;
        }

        public int GetNormalMinValue()
        {
            return normal_min_value;
        }

        public int GetUpgradedMinValue()
        {
            return upgraded_min_value;
        }

        public CardType GetCardType()
        {
            return type;
        }

        public CardElement GetCardElement()
        {
            return element;
        }

        public CardSign GetCardSign()
        {
            return sign;
        }

        public GameObject GetModel()
        {
            return model;
        }

        public CardAbilityType GetCardAbilityType()
        {
            return ability_type;
        }
    }

    public enum CardType
    {
        ZodiacSign, Hero, Action, Modifier, None
    }

    public enum CardElement
    {
        None, Fire, Water, Earth, Air
    }

    public enum CardSign
    {
        Aries, Taurus, Gemini, Cancer, Leo, Virgo, Libra, Scorpio, Sagittarius, Capricornus, Aquarius, Pisces, None
    }

    public enum CardAbilityType
    {
        None, DrawCard, TakeLastCardFromDiscardPile, TakeLastHeroCardFromDiscardPile, UseLastHeroCardFromDiscardPile,
        BlockOthersFromPlayingEarthHeroes, BlockOthersFromPlayingWaterHeroes, BlockOthersFromPlayingAirHeroes, BlockOthersFromPlayingFireHeroes,
        AddAnotherHeroCard, ReturnHeroCardToOpponentHand, StealHeroCardToYourHand, StealHeroCardToYourArea, DestroyEnemyHeroCard,
        
        DestroyHeroActionEffect, StealHeroActionEffect, DrawCardsActionEffect, UseAbilityActionEffect, RollADiceActionEffect,
        
        BlockOthersFromUsingAbilities, ProtectOtherHeroesFromDestruction
    }
}