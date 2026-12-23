using System;
using System.Collections.Generic;

public sealed class WeaponCharmEditSession
{
    private readonly AccountDataService _account;
    private readonly AccessoryMountSettingsSO _mounts;
    private readonly Dictionary<string, List<AccessoryEquipmentData>> _drafts =
        new Dictionary<string, List<AccessoryEquipmentData>>(StringComparer.Ordinal);
    private AccountAccessoryData _baseline;

    public bool IsDirty { get { return _drafts.Count > 0; } }
    public string AccountId { get { return _account.AccountId; } }

    public WeaponCharmEditSession(AccountDataService account, AccessoryMountSettingsSO mounts)
    {
        _account = account ?? throw new ArgumentNullException(nameof(account));
        if (!mounts)
        {
            throw new ArgumentNullException(nameof(mounts));
        }
        _mounts = mounts;
        Revert();
    }

    public List<AccessoryEquipmentData> GetBindings(string hostId)
    {
        if (!AccountAccessoryData.IsWeaponId(hostId))
        {
            return new List<AccessoryEquipmentData>();
        }
        hostId = hostId.Trim();
        if (!_drafts.TryGetValue(hostId, out List<AccessoryEquipmentData> draft))
        {
            return _baseline.GetEffectiveBindings(hostId);
        }
        List<AccessoryEquipmentData> result = new List<AccessoryEquipmentData>(draft.Count);
        foreach (AccessoryEquipmentData binding in draft)
        {
            result.Add(binding.Clone());
        }
        return result;
    }

    public string GetEquippedResourceId(string hostId, string mountId)
    {
        if (!TryResolveMount(hostId, mountId, out string resolvedId))
        {
            return string.Empty;
        }
        hostId = hostId.Trim();
        foreach (AccessoryEquipmentData binding in GetBindings(hostId))
        {
            if (string.Equals(ResolveMountId(hostId, binding.MountId), resolvedId, StringComparison.Ordinal))
            {
                return binding.DefinitionResourceId;
            }
        }
        return string.Empty;
    }

    public bool Equip(string hostId, string mountId, string definitionResourceId)
    {
        if (!TryResolveMount(hostId, mountId, out string resolvedId))
        {
            return false;
        }
        hostId = hostId.Trim();
        string resourceId = string.IsNullOrWhiteSpace(definitionResourceId)
            ? string.Empty : definitionResourceId.Trim();
        List<AccessoryEquipmentData> bindings = GetBindings(hostId);
        AccessoryEquipmentData previous = null;
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            AccessoryEquipmentData binding = bindings[i];
            if (string.Equals(ResolveMountId(hostId, binding.MountId), resolvedId, StringComparison.Ordinal))
            {
                previous = binding;
                bindings.RemoveAt(i);
            }
        }
        if (!string.IsNullOrEmpty(resourceId))
        {
            bindings.Add(new AccessoryEquipmentData
            {
                BindingId = previous == null ? Guid.NewGuid().ToString("N") : previous.BindingId,
                MountId = resolvedId,
                DefinitionResourceId = resourceId
            });
        }
        if (AreBindingsEquivalent(hostId, bindings, _baseline.GetEffectiveBindings(hostId)))
        {
            _drafts.Remove(hostId);
        }
        else
        {
            _drafts[hostId] = bindings;
        }
        return true;
    }

    public bool TrySave()
    {
        if (!_account.CanSave || !_mounts)
        {
            return false;
        }
        AccountAccessoryData latest = _account.Accessories;
        foreach (string hostId in _drafts.Keys)
        {
            if (!AreBindingsEquivalent(hostId, _baseline.GetEffectiveBindings(hostId),
                latest.GetEffectiveBindings(hostId)))
            {
                return false;
            }
        }
        foreach (KeyValuePair<string, List<AccessoryEquipmentData>> entry in _drafts)
        {
            for (int i = latest.Hosts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(latest.Hosts[i].HostId, entry.Key, StringComparison.Ordinal))
                {
                    latest.Hosts.RemoveAt(i);
                }
            }
            latest.Hosts.Add(new AccessoryHostEquipmentData
            {
                HostId = entry.Key,
                Bindings = entry.Value
            });
        }
        if (IsDirty && !_account.SetAccessories(latest))
        {
            return false;
        }
        Revert();
        return true;
    }

    public void Revert()
    {
        _baseline = _account.Accessories;
        _drafts.Clear();
    }

    private bool TryResolveMount(string hostId, string mountId, out string resolvedId)
    {
        resolvedId = null;
        if (!_mounts || !AccountAccessoryData.IsWeaponId(hostId))
        {
            return false;
        }
        hostId = hostId.Trim();
        resolvedId = ResolveMountId(hostId, mountId);
        return !string.IsNullOrEmpty(resolvedId) && _mounts.FindHostSlot(hostId, resolvedId) != null;
    }

    private string ResolveMountId(string hostId, string mountId)
    {
        if (!string.IsNullOrEmpty(mountId))
        {
            return mountId.Trim();
        }
        if (_mounts)
        {
            foreach (AccessoryMountSlot slot in _mounts.GetHostSlots(hostId))
            {
                if (slot != null)
                {
                    return slot.Id;
                }
            }
        }
        return string.Empty;
    }

    private bool AreBindingsEquivalent(string hostId, List<AccessoryEquipmentData> first,
        List<AccessoryEquipmentData> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }
        bool[] matched = new bool[second.Count];
        foreach (AccessoryEquipmentData binding in first)
        {
            string mountId = ResolveMountId(hostId, binding.MountId);
            bool found = false;
            for (int i = 0; i < second.Count; i++)
            {
                if (matched[i] ||
                    !string.Equals(mountId, ResolveMountId(hostId, second[i].MountId), StringComparison.Ordinal) ||
                    !string.Equals(binding.DefinitionResourceId, second[i].DefinitionResourceId, StringComparison.Ordinal))
                {
                    continue;
                }
                matched[i] = true;
                found = true;
                break;
            }
            if (!found)
            {
                return false;
            }
        }
        return true;
    }
}
