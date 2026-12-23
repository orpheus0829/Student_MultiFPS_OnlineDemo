using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public static class GameplayEventSystemUtility
{
    public static EventSystem Ensure()
    {
        EventSystem[] systems = Object.FindObjectsByType<EventSystem>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        EventSystem selected = EventSystem.current;
        if (!selected && systems.Length > 0)
        {
            selected = systems[0];
        }
        if (!selected)
        {
            selected = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(InputSystemUIInputModule)).GetComponent<EventSystem>();
        }

        if (!selected.gameObject.activeSelf)
        {
            selected.gameObject.SetActive(true);
        }
        if (!selected.TryGetComponent(out InputSystemUIInputModule _))
        {
            selected.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        for (int i = 0; i < systems.Length; i++)
        {
            EventSystem duplicate = systems[i];
            if (!duplicate || duplicate == selected)
            {
                continue;
            }
            duplicate.gameObject.SetActive(false);
            Object.Destroy(duplicate.gameObject);
        }
        return selected;
    }
}
