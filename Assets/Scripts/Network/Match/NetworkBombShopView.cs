using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public static class NetworkBombShopView
{
    private const string CatalogResourceId = "economy.bomb.shop_catalog";

    private static readonly List<BombEconomyService.ShopItem> Items =
        new List<BombEconomyService.ShopItem>();
    private static Task _loadTask;

    public static event Action CatalogReady;

    public static IReadOnlyList<BombEconomyService.ShopItem> ShopItems
    {
        get { return Items; }
    }

    public static bool IsReady
    {
        get { return _loadTask != null && _loadTask.IsCompleted; }
    }

    public static Task EnsureAsync()
    {
        if (_loadTask != null)
        {
            return _loadTask;
        }
        _loadTask = LoadAsync();
        return _loadTask;
    }

    private static async Task LoadAsync()
    {
        try
        {
            ResourceMgr resources = ResourceMgr.instance;
            BombShopCatalogSO catalog =
                await resources.LoadAsync<BombShopCatalogSO>(CatalogResourceId);
            if (catalog == null)
            {
                return;
            }
            Items.Clear();
            for (int i = 0; i < catalog.Items.Count; i++)
            {
                BombShopItemConfig configured = catalog.Items[i];
                Items.Add(new BombEconomyService.ShopItem(
                    configured.ItemId,
                    configured.DisplayName,
                    configured.ResourceId,
                    configured.Price,
                    configured.Kind,
                    configured.Column));
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("联机商店目录加载失败：" + exception.Message);
        }
        finally
        {
            CatalogReady?.Invoke();
        }
    }

    public static void Clear()
    {
        Items.Clear();
        _loadTask = null;
    }
}
