using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class AccountAccessoryData
{
    public const int CurrentVersion = 2;
    public int Version = CurrentVersion;
    public List<AccessoryEquipmentData> Bindings = new List<AccessoryEquipmentData>();
    public List<AccessoryHostEquipmentData> Hosts = new List<AccessoryHostEquipmentData>();

    public AccountAccessoryData Clone()
    {
        AccountAccessoryData copy = new AccountAccessoryData { Version = Version };
        if (Bindings != null)
        {
            foreach (AccessoryEquipmentData binding in Bindings)
            {
                copy.Bindings.Add(binding == null ? null : binding.Clone());
            }
        }
        if (Hosts != null)
        {
            foreach (AccessoryHostEquipmentData host in Hosts)
            {
                copy.Hosts.Add(host == null ? null : host.Clone());
            }
        }
        return copy;
    }

    public List<AccessoryEquipmentData> GetEffectiveBindings(string hostId)
    {
        List<AccessoryEquipmentData> source = Bindings;
        if (Hosts != null && IsWeaponId(hostId))
        {
            foreach (AccessoryHostEquipmentData host in Hosts)
            {
                if (host != null && string.Equals(host.HostId, hostId.Trim(), StringComparison.Ordinal))
                {
                    source = host.Bindings;
                    break;
                }
            }
        }
        List<AccessoryEquipmentData> result = new List<AccessoryEquipmentData>();
        if (!IsWeaponId(hostId) || source == null)
        {
            return result;
        }
        foreach (AccessoryEquipmentData binding in source)
        {
            if (binding != null)
            {
                result.Add(binding.Clone());
            }
        }
        return result;
    }

    public static bool IsWeaponId(string hostId)
    {
        return !string.IsNullOrWhiteSpace(hostId) &&
            !hostId.Trim().StartsWith("character.", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryCreateEquipment(AccountAccessoryData source, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (source == null || source.Version != CurrentVersion || !TryCreate(source.Bindings, out AccountAccessoryData next))
        {
            return false;
        }
        if (source.Hosts != null)
        {
            HashSet<string> hostIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (AccessoryHostEquipmentData host in source.Hosts)
            {
                if (host == null || !IsWeaponId(host.HostId) || !hostIds.Add(host.HostId.Trim()) ||
                    !TryCreate(host.Bindings, out AccountAccessoryData bindings))
                {
                    return false;
                }
                next.Hosts.Add(new AccessoryHostEquipmentData
                {
                    HostId = host.HostId.Trim(), Bindings = bindings.Bindings
                });
            }
        }
        accessories = next;
        return true;
    }

    public static bool TryCreate(List<AccessoryEquipmentData> bindings, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (bindings == null)
        {
            return false;
        }
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> mounts = new HashSet<string>(StringComparer.Ordinal);
        AccountAccessoryData next = new AccountAccessoryData();
        foreach (AccessoryEquipmentData binding in bindings)
        {
            if (binding == null || string.IsNullOrWhiteSpace(binding.BindingId) ||
                string.IsNullOrWhiteSpace(binding.DefinitionResourceId) ||
                (!string.IsNullOrEmpty(binding.MountId) && string.IsNullOrWhiteSpace(binding.MountId)) ||
                !ids.Add(binding.BindingId.Trim()) ||
                (!string.IsNullOrWhiteSpace(binding.MountId) && !mounts.Add(binding.MountId.Trim())))
            {
                return false;
            }
            AccessoryEquipmentData copy = binding.Clone();
            copy.BindingId = copy.BindingId.Trim();
            copy.DefinitionResourceId = copy.DefinitionResourceId.Trim();
            copy.MountId = string.IsNullOrEmpty(copy.MountId) ? null : copy.MountId.Trim();
            next.Bindings.Add(copy);
        }
        accessories = next;
        return true;
    }

    public static bool TryReadJson(string json, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }
        try
        {
            LegacyEquipment legacy = new LegacyEquipment { Version = -1 };
            JsonUtility.FromJsonOverwrite(json, legacy);
            if (legacy.Version == CurrentVersion)
            {
                return TryCreateEquipment(JsonUtility.FromJson<AccountAccessoryData>(json), out accessories);
            }
            return legacy.Version == -1 && TryMigrate(legacy, out accessories);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static bool TryReadAccountJson(string json, out AccountAccessoryData accessories)
    {
        accessories = null;
        LegacyDocument legacy = new LegacyDocument { Accessories = new LegacyEquipment() };
        JsonUtility.FromJsonOverwrite(json, legacy);
        if (legacy.Accessories == null)
        {
            accessories = new AccountAccessoryData();
            return true;
        }
        if (legacy.Accessories.Version == CurrentVersion)
        {
            AccountDataDocument document = JsonUtility.FromJson<AccountDataDocument>(json);
            return TryCreateEquipment(document.Accessories, out accessories);
        }
        return legacy.Accessories.Version == -1 && TryMigrate(legacy.Accessories, out accessories);
    }

    private static bool TryMigrate(LegacyEquipment legacy, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (!TryMigrateBindings(legacy.Bindings, out List<AccessoryEquipmentData> bindings))
        {
            return false;
        }
        AccountAccessoryData next = new AccountAccessoryData { Bindings = bindings };
        if (legacy.Hosts != null)
        {
            foreach (LegacyHost host in legacy.Hosts)
            {
                if (host == null || (host.Target != 1 && host.Target != 2) ||
                    string.IsNullOrWhiteSpace(host.HostId) || !TryMigrateBindings(host.Bindings, out bindings))
                {
                    return false;
                }
                if (host.Target == 2)
                {
                    next.Hosts.Add(new AccessoryHostEquipmentData
                    {
                        HostId = host.HostId, Bindings = bindings
                    });
                }
            }
        }
        return TryCreateEquipment(next, out accessories);
    }

    private static bool TryMigrateBindings(List<LegacyBinding> bindings, out List<AccessoryEquipmentData> result)
    {
        result = new List<AccessoryEquipmentData>();
        if (bindings == null)
        {
            return true;
        }
        foreach (LegacyBinding binding in bindings)
        {
            if (binding == null || (binding.Target != 1 && binding.Target != 2) ||
                string.IsNullOrWhiteSpace(binding.BindingId) || string.IsNullOrWhiteSpace(binding.DefinitionResourceId))
            {
                return false;
            }
            bool wear = binding.MountId == "1aa0e15ef3454f8e915edb837e4f6470";
            if (binding.Target == 2 && !wear)
            {
                result.Add(new AccessoryEquipmentData
                {
                    BindingId = binding.BindingId, DefinitionResourceId = binding.DefinitionResourceId,
                    MountId = binding.MountId
                });
            }
        }
        return true;
    }

    [Serializable]
    private sealed class LegacyDocument
    {
        public LegacyEquipment Accessories;
    }

    [Serializable]
    private sealed class LegacyEquipment
    {
        public int Version = -1;
        public List<LegacyBinding> Bindings;
        public List<LegacyHost> Hosts;
    }

    [Serializable]
    private sealed class LegacyHost
    {
        public int Target;
        public string HostId;
        public List<LegacyBinding> Bindings;
    }

    [Serializable]
    private sealed class LegacyBinding
    {
        public string BindingId;
        public string DefinitionResourceId;
        public int Target;
        public string MountId;
    }
}

[Serializable]
public sealed class AccessoryHostEquipmentData
{
    public string HostId;
    public List<AccessoryEquipmentData> Bindings = new List<AccessoryEquipmentData>();

    public AccessoryHostEquipmentData Clone()
    {
        AccessoryHostEquipmentData copy = new AccessoryHostEquipmentData { HostId = HostId };
        if (Bindings != null)
        {
            foreach (AccessoryEquipmentData binding in Bindings)
            {
                copy.Bindings.Add(binding == null ? null : binding.Clone());
            }
        }
        return copy;
    }
}

[Serializable]
public sealed class AccessoryEquipmentData
{
    public string BindingId;
    public string DefinitionResourceId;
    public string MountId;

    public AccessoryEquipmentData Clone()
    {
        return new AccessoryEquipmentData
        {
            BindingId = BindingId, DefinitionResourceId = DefinitionResourceId, MountId = MountId
        };
    }
}
