using UnityEngine;

namespace Cards
{
    public class CardDropZone : MonoBehaviour
    {
        [SerializeField] private DropZoneType type;

        public DropZoneType GetDropZoneType()
        {
            return type;
        }
    
        public enum DropZoneType
        {
            PlayerArea, DiscardPile
        }
    }
}
