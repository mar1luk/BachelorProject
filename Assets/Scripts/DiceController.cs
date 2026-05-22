using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class DiceController : NetworkBehaviour
{
    private NetworkVariable<int> first_dice_value = new();
    private NetworkVariable<int> second_dice_value = new();
    private NetworkVariable<FixedString32Bytes> last_rolling_player = new();
    private NetworkVariable<FixedString32Bytes> card_name = new();
    private NetworkVariable<bool> roll_success = new();

    public System.Action OnDataChanged;

    private void OnEnable()
    {
        first_dice_value.OnValueChanged += OnDiceRoll;
        second_dice_value.OnValueChanged += OnDiceRoll;
        last_rolling_player.OnValueChanged += OnPlayerAndCardChanged;
        card_name.OnValueChanged += OnPlayerAndCardChanged;
        roll_success.OnValueChanged += OnRollResultChanged;
    }

    private void OnDisable()
    {
        first_dice_value.OnValueChanged -= OnDiceRoll;
        second_dice_value.OnValueChanged -= OnDiceRoll;
        last_rolling_player.OnValueChanged -= OnPlayerAndCardChanged;
        card_name.OnValueChanged -= OnPlayerAndCardChanged;
        roll_success.OnValueChanged -= OnRollResultChanged;
    }

    private void OnDiceRoll(int old_value, int new_value)
    {
        OnDataChanged?.Invoke();
    }

    private void OnPlayerAndCardChanged(FixedString32Bytes old_value, FixedString32Bytes new_value)
    {
        OnDataChanged?.Invoke();
    }

    private void OnRollResultChanged(bool old_value, bool new_value)
    {
        OnDataChanged?.Invoke();
    }

    public void RollDice(FixedString32Bytes nickname, FixedString32Bytes n)
    {
        if (!IsServer) return;

        first_dice_value.Value = Random.Range(1, 7);
        second_dice_value.Value = Random.Range(1, 7);
        last_rolling_player.Value = nickname;
        card_name.Value = n;
    }

    public int GetDiceSum()
    {
        return first_dice_value.Value + second_dice_value.Value;
    }

    public FixedString32Bytes GetNickname()
    {
        return last_rolling_player.Value;
    }

    public FixedString32Bytes GetCardName()
    {
        return card_name.Value;
    }

    public int GetFirstDiceValue()
    {
        return first_dice_value.Value;
    }

    public int GetSecondDiceValue()
    {
        return second_dice_value.Value;
    }

    public void SetRollResult(bool value)
    {
        if (!IsServer) return;

        roll_success.Value = value;
    }

    public bool GetRollResult()
    {
        return roll_success.Value;
    }
}
