using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AccessoryPreviewStage : MonoBehaviour
{
    private static readonly HashSet<int> OccupiedSlots = new HashSet<int>();
    private int _slot = -1;

    public void Prepare()
    {
        if (_slot < 0)
        {
            _slot = 0;
            while (!OccupiedSlots.Add(_slot))
            {
                _slot++;
            }
        }
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(new Vector3(5000f + _slot * 128f, 5000f, 5000f), Quaternion.identity);
        transform.localScale = Vector3.one;
    }

    private void OnDestroy()
    {
        if (_slot >= 0)
        {
            OccupiedSlots.Remove(_slot);
        }
    }
}
