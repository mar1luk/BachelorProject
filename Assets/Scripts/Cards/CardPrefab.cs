using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Cards
{
    public class CardPrefab : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        [SerializeField] private TextMeshPro name_text;
        [SerializeField] private TextMeshPro normal_description_text;
        [SerializeField] private TextMeshPro effect_description_text;
        [SerializeField] private TextMeshPro normal_min_value;
        [SerializeField] private TextMeshPro upgraded_min_value;
        [SerializeField] private Transform model;
        
        private Animator animator;

        private GameController controller;
        private CardDatabase database;
        private CardSO card_data;
        private GameObject spawned_model;
        private int current_card_id = -1;
        private int current_hand_index = -1;
        private HoverType hover_type =  HoverType.None;

        /* Variables for hovering effect: */
        private Vector3 base_scale;
        private Vector3 hover_scale;
        private Vector3 base_position;
        private Vector3 hover_position;
        private bool can_hover;
        private bool is_hovered;

        /* Variables for dragging effect: */
        private bool is_dragging;
        private bool can_drag;
        private Transform original_parent; 
        private Vector3 original_position;
        private int original_sibling_index;
        private new Camera camera;
        private Plane drag_plane;
    
        /* Variables for targeting enemy hero in area: */
        private bool is_enemy_area_target;
        private ulong enemy_owner_client_id;
        private int current_area_index;

        /* Variable for selecting player hero: */
        private bool is_own_selection_target;

        /* Variable for card animations: */
        private bool animation_in_progress;
        private Vector3 main_card_root_position;

        private void Awake()
        {
            controller = FindAnyObjectByType<GameController>();
            database = FindAnyObjectByType<CardDatabase>();
            camera = Camera.main;
        
            if (database == null)
            { 
                Debug.Log("CardPrefab script didnt find CardDatabase object!");

                return;
            }

            base_scale = transform.localScale;
            hover_scale = base_scale * 2f;
            main_card_root_position = transform.localPosition;
        }
    
        public void SetCardData(int id)
        {
            if (current_card_id == id) return;
        
            current_card_id = id;
            card_data = database.GetCardByID(id);
            if (card_data == null)
            {
                Debug.Log("Didnt find card in database!");

                return;
            }

            name_text.text = card_data.GetCardName();
            normal_description_text.text = card_data.GetNormalDescription();
            effect_description_text.text = card_data.GetEffectDescription();
            if (card_data.GetNormalMinValue().ToString() == "0" && card_data.GetUpgradedMinValue().ToString() == "0")
            {
                normal_min_value.text = "";
                upgraded_min_value.text = "";
            }
            else
            {
                normal_min_value.text = card_data.GetNormalMinValue().ToString();
                upgraded_min_value.text = card_data.GetUpgradedMinValue().ToString();
            }

            if (spawned_model != null)
            {
                transform.DOKill();
                Destroy(spawned_model);
            }

            if (card_data.GetModel() == null) return;
        
            spawned_model = Instantiate(card_data.GetModel(), model);
            spawned_model.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // Model needs to turn around Y-axe by -90 degrees.
            animator = spawned_model.GetComponentInChildren<Animator>();

            switch (card_data.GetCardSign())
            {
                case CardSign.Virgo:
                case CardSign.Pisces:
                case CardSign.Libra:
                case CardSign.Leo:
                case CardSign.Capricornus:
                case CardSign.Aquarius:
                    normal_min_value.color = Color.black;
                    upgraded_min_value.color = Color.black;
                    break;
                case CardSign.Taurus:
                case CardSign.Scorpio:
                case CardSign.Sagittarius:
                case CardSign.Gemini:
                case CardSign.Cancer:
                case CardSign.Aries:
                    normal_min_value.color = Color.white;
                    upgraded_min_value.color = Color.white;
                    break;
            }
        }

        public int GetCardID()
        {
            return card_data.GetCardID();
        }

        public void SetCanHover(bool value)
        {
            can_hover = value;
        }

        public void SetHandIndex(int index)
        {
            current_hand_index = index;
        }

        public bool GetIsHovered()
        {
            return is_hovered;
        }

        public bool GetIsDragging()
        {
            return is_dragging;
        }

        public void SetCanDrag(bool value)
        {
            can_drag = value;
        }

        public void SetHoverType(HoverType value)
        {
            hover_type = value;
        }

        public void SetEnemyAreaTarget(bool value)
        {
            is_enemy_area_target = value;
        }

        public void SetEnemyOwnerClientId(ulong value)
        {
            enemy_owner_client_id = value;
        }

        public void SetAreaIndex(int value)
        {
            current_area_index = value;
        }

        public void SetOwnSelectionTarget(bool value)
        {
            is_own_selection_target = value;
        }

        public bool GetAnimationInProgress()
        {
            return animation_in_progress;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!can_hover || is_dragging || animation_in_progress) return;

            is_hovered = true;

            base_position = transform.localPosition;
            var position = Vector3.zero;
            
            switch (hover_type)
            {
                case HoverType.Hand:
                    position = new Vector3(base_position.x, base_position.y, base_position.z - 5f);
                    break;
                case HoverType.Area:
                    position = new Vector3(base_position.x, base_position.y - 1.5f, base_position.z - 5f);
                    break;
                case HoverType.DiscardPile:
                    position = new Vector3(base_position.x, base_position.y - 1.2f, base_position.z - 5f);
                    break;
                case HoverType.PlayerMainCard:
                    position = new Vector3(base_position.x, base_position.y + 0.5f, base_position.z - 5f);
                    break;
                case HoverType.EnemyMainCard:
                    position = new Vector3(main_card_root_position.x, main_card_root_position.y - 3.5f, main_card_root_position.z - 5f);
                    break;
                case HoverType.Rules:
                    transform.localPosition = new Vector3(base_position.x, base_position.y - 1.5f, base_position.z - 5f);
                    transform.localScale = hover_scale;
                    return;
            }
            
            transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            
            transform.DOKill();
            transform.DOLocalMove(position, 0.25f);
            transform.DOScale(hover_scale, 0.25f);
            transform.SetAsLastSibling();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!can_hover || is_dragging || animation_in_progress) return;
        
            is_hovered = false;
            
            transform.DOKill();

            switch (hover_type)
            {
                case HoverType.EnemyMainCard:
                    transform.DOLocalMove(main_card_root_position, 0.05f);
                    transform.DOScale(base_scale, 0.05f);
                    break;
                default:
                    transform.localPosition = base_position;
                    transform.localScale = base_scale;
                    break;
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!can_drag || animation_in_progress) return;
        
            is_dragging = true;
            is_hovered = false;
        
            original_parent = transform.parent;
            original_position = transform.localPosition;
            original_sibling_index = transform.GetSiblingIndex();
            drag_plane = new Plane(-camera.transform.forward, transform.position);
            transform.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!can_drag || !is_dragging || animation_in_progress) return;
            if (camera == null) return;
        
            var ray = camera.ScreenPointToRay(eventData.position);

            transform.localScale = base_scale;
            
            if (drag_plane.Raycast(ray, out var enter))
            {
                var world_point = ray.GetPoint(enter);
                transform.position = world_point - camera.transform.up * 2.3f;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!can_drag || !is_dragging || animation_in_progress) return;
        
            is_dragging = false;
            
            var ray = camera.ScreenPointToRay(eventData.position);
        
            if (Physics.Raycast(ray, out var hit, 100f))
            {
                var drop_zone = hit.collider.GetComponent<CardDropZone>();
                if (drop_zone == null) return;
            
                switch (drop_zone.GetDropZoneType())
                {
                    case CardDropZone.DropZoneType.PlayerArea:
                        if (controller != null && current_hand_index >= 0) controller.PlayHeroCardRpc(current_hand_index);
                        else ReturnCardToOriginalPosition();
                        
                        return;
                    case CardDropZone.DropZoneType.DiscardPile:
                        if (controller != null && current_hand_index >= 0)
                        {
                            if (controller.IsDiscardPhaseForLocalPlayer()) controller.DiscardCardRpc(current_hand_index);
                            else
                            {
                                if (card_data != null && card_data.GetCardType() == CardType.Action) controller.PlayActionCardRpc(current_hand_index);
                                else ReturnCardToOriginalPosition();
                            }
                        }
                        else ReturnCardToOriginalPosition();

                        return;
                }
            }
        
            ReturnCardToOriginalPosition();
        }
    
        public void OnPointerClick(PointerEventData eventData)
        {
            if (controller.IsPlayerSelectingOwnHeroCard())
            {
                if (!is_own_selection_target) return;

                if (current_hand_index >= 0 && controller.GetCurrentSelectionSource() == GameController.SelectionSource.Hand)
                {
                    controller.SelectOwnHeroRpc(current_hand_index);

                    return;
                }

                if (current_area_index >= 0 &&
                    controller.GetCurrentSelectionSource() == GameController.SelectionSource.Area)
                {
                    controller.SelectOwnHeroRpc(current_area_index);

                    return;
                }
            }
            
            if (controller.IsPlayerSelectingEnemyHeroTarget())
            {
                if (!is_enemy_area_target) return;
                if (enemy_owner_client_id == ulong.MaxValue) return;
                if (current_area_index < 0) return;
            
                controller.SelectEnemyHeroTargetRpc(current_area_index, enemy_owner_client_id);
            }
        }
    
        public enum HoverType
        {
            None, Hand, Area, DiscardPile, PlayerMainCard, EnemyMainCard, Rules
        }
        
        private void ReturnCardToOriginalPosition()
        {
            transform.DOKill();
            transform.SetParent(original_parent);
            transform.SetSiblingIndex(original_sibling_index);
            transform.DOLocalMove(original_position, 0.2f).SetEase(Ease.OutQuad);
            transform.DOScale(base_scale, 0.2f).SetEase(Ease.OutQuad);

            can_hover = true;
            animation_in_progress = false;
        }

        public void PlayHeroUsedAnimation()
        {
            if (animator == null) return;
            
            animator.ResetTrigger("HeroUsedTrigger");
            animator.SetTrigger("HeroUsedTrigger");
        }
    }
}
