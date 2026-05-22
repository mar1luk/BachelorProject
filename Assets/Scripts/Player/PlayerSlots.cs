using UnityEngine;
using UnityEngine.Splines;

namespace Player
{
    public class PlayerSlots : MonoBehaviour
    {
        [SerializeField] private Transform main_card;
        [SerializeField] private Transform hand;
        [SerializeField] private SplineContainer spline;
        [SerializeField] private Transform area;

        public Transform GetMainCard()
        {
            return main_card;
        }

        public Transform GetHand()
        {
            return hand;
        }

        public Transform GetArea()
        {
            return area;
        }

        public SplineContainer GetSpline()
        {
            return spline;
        }
    }
}
