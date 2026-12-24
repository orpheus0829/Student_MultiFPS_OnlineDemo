using System;
using System.Collections.Generic;
using UnityEngine;

public static class NetworkBombView
{
    private static readonly Dictionary<int, int> Money = new Dictionary<int, int>();
    private static readonly Dictionary<int, NetEconomyUpdateMessage> Economy =
        new Dictionary<int, NetEconomyUpdateMessage>();

    public static event Action Updated;

    public static NetBombStateMessage Current { get; private set; }

    public static void Apply(NetBombStateMessage state)
    {
        Current = state;
        Money.Clear();
        if (state != null)
        {
            for (int i = 0; i < state.Money.Count; i++)
            {
                NetBombMoney entry = state.Money[i];
                Money[entry.Slot] = entry.Money;
            }
        }
        Updated?.Invoke();
    }

    public static bool TryGetMoney(int slot, out int money)
    {
        return Money.TryGetValue(slot, out money);
    }

    public static bool TryGetEconomy(int slot, out NetEconomyUpdateMessage economy)
    {
        return Economy.TryGetValue(slot, out economy);
    }

    public static void ApplyEconomy(NetEconomyUpdateMessage update)
    {
        if (update == null)
        {
            return;
        }
        Economy[update.Slot] = update;
        Money[update.Slot] = update.Money;
        Updated?.Invoke();
    }

    public static void Clear()
    {
        Current = null;
        Money.Clear();
        Economy.Clear();
    }

    public static bool IsActive
    {
        get { return Current != null && Current.State <= (byte)BombEntityState.Defused; }
    }
}
