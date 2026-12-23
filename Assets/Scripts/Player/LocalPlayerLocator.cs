using UnityEngine;

public static class LocalPlayerLocator
{
    public static bool TryGet(out GameObject player)
    {
        if (PlayerControlAuthorityCtrl.TryGetLocal(
                out PlayerControlAuthorityCtrl authority))
        {
            player = authority.gameObject;
            return true;
        }

        player = null;
        return false;
    }
}
