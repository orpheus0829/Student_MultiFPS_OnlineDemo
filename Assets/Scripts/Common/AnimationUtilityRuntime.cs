using System.Collections.Generic;
using UnityEngine;

public static class AnimationUtilityRuntime
{
    public static string CalculatePath(Transform target, Transform root)
    {
        if (!target || !root || target == root)
        {
            return string.Empty;
        }
        List<string> names = new List<string>();
        Transform current = target;
        while (current && current != root)
        {
            names.Add(current.name);
            current = current.parent;
        }
        if (current != root)
        {
            return string.Empty;
        }
        names.Reverse();
        return string.Join("/", names);
    }
}
