using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

public static class LocalAddressCollector
{
    private static readonly string[] VirtualKeywords =
    {
        "virtual", "vethernet", "hyper-v", "vmware", "virtualbox", "tap-", "tap ", "tun",
        "wintun", "radmin", "mihomo", "clash", "wireguard", "tailscale", "zerotier", "wsl",
        "docker", "npcap", "loopback", "bluetooth", "pseudo", "isatap", "teredo", "vpn",
        "hamachi", "sangfor", "easyconnect", "oray", "meta"
    };

    public static List<IPAddress> CollectPrivateAddresses()
    {
        List<IPAddress> preferred = new List<IPAddress>();
        List<IPAddress> others = new List<IPAddress>();
        NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
        for (int i = 0; i < interfaces.Length; i++)
        {
            NetworkInterface adapter = interfaces[i];
            if (!IsUsableAdapter(adapter))
            {
                continue;
            }

            UnicastIPAddressInformationCollection addresses = adapter.GetIPProperties().UnicastAddresses;
            for (int j = 0; j < addresses.Count; j++)
            {
                IPAddress address = addresses[j].Address;
                if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
                {
                    continue;
                }
                if (!IsUsableIPv4(address))
                {
                    continue;
                }
                if (IsPrivateIPv4(address))
                {
                    AddUnique(preferred, address);
                }
                else
                {
                    AddUnique(others, address);
                }
            }
        }

        preferred.AddRange(others);
        return preferred;
    }

    public static bool TrySelectPreferred(out IPAddress address)
    {
        address = null;
        List<IPAddress> candidates = CollectPrivateAddresses();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (IsPrivateIPv4(candidates[i]))
            {
                address = candidates[i];
                return true;
            }
        }
        if (candidates.Count > 0)
        {
            address = candidates[0];
            return true;
        }
        return false;
    }

    public static List<IPAddress> CollectBroadcastAddresses()
    {
        List<IPAddress> result = new List<IPAddress>();
        AddUnique(result, IPAddress.Broadcast);

        NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
        for (int i = 0; i < interfaces.Length; i++)
        {
            NetworkInterface adapter = interfaces[i];
            if (!IsUsableAdapter(adapter))
            {
                continue;
            }

            UnicastIPAddressInformationCollection addresses = adapter.GetIPProperties().UnicastAddresses;
            for (int j = 0; j < addresses.Count; j++)
            {
                UnicastIPAddressInformation info = addresses[j];
                if (info.Address == null || info.Address.AddressFamily != AddressFamily.InterNetwork)
                {
                    continue;
                }
                if (!IsUsableIPv4(info.Address) || info.IPv4Mask == null)
                {
                    continue;
                }
                IPAddress directed = ComputeDirectedBroadcast(info.Address, info.IPv4Mask);
                if (directed != null)
                {
                    AddUnique(result, directed);
                }
            }
        }
        return result;
    }

    public static IPAddress ComputeDirectedBroadcast(IPAddress address, IPAddress mask)
    {
        if (address == null || mask == null)
        {
            return null;
        }
        byte[] addressBytes = address.GetAddressBytes();
        byte[] maskBytes = mask.GetAddressBytes();
        if (addressBytes.Length != 4 || maskBytes.Length != 4)
        {
            return null;
        }

        byte[] broadcast = new byte[4];
        for (int i = 0; i < 4; i++)
        {
            broadcast[i] = (byte)((addressBytes[i] & maskBytes[i]) | (~maskBytes[i] & 0xFF));
        }
        return new IPAddress(broadcast);
    }

    public static bool IsPrivateIPv4(IPAddress address)
    {
        if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }
        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length != 4)
        {
            return false;
        }
        if (bytes[0] == 10)
        {
            return true;
        }
        if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
        {
            return true;
        }
        if (bytes[0] == 192 && bytes[1] == 168)
        {
            return true;
        }
        return false;
    }

    public static bool IsUsableIPv4(IPAddress address)
    {
        if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }
        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length != 4)
        {
            return false;
        }
        if (bytes[0] == 127)
        {
            return false;
        }
        if (bytes[0] == 169 && bytes[1] == 254)
        {
            return false;
        }
        if (bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0)
        {
            return false;
        }
        if (bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19))
        {
            return false;
        }
        return true;
    }

    public static bool IsVirtualInterfaceName(string name, string description)
    {
        string combined = ((name ?? string.Empty) + " " + (description ?? string.Empty)).ToLowerInvariant();
        for (int i = 0; i < VirtualKeywords.Length; i++)
        {
            if (combined.Contains(VirtualKeywords[i]))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsUsableAdapter(NetworkInterface adapter)
    {
        if (adapter == null)
        {
            return false;
        }
        if (adapter.OperationalStatus != OperationalStatus.Up)
        {
            return false;
        }
        if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
            adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
        {
            return false;
        }
        if (IsVirtualInterfaceName(adapter.Name, adapter.Description))
        {
            return false;
        }
        return true;
    }

    private static void AddUnique(List<IPAddress> list, IPAddress address)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Equals(address))
            {
                return;
            }
        }
        list.Add(address);
    }
}
