using UnityEngine;

[DisallowMultipleComponent]
public sealed class CharacterSelectionInteraction : MonoBehaviour, IWorldInteraction
{
    [SerializeField, InspectorName("角色选择管理器")] private CharacterSelectionManager _manager;
    [SerializeField, InspectorName("对应角色")] private CharacterSelectionOption _option;

    public bool CanInteract(GameObject interactor)
    {
        return _manager && _option && _manager.CanOpen(interactor);
    }

    public void Interact(GameObject interactor)
    {
        if (CanInteract(interactor)) _manager.Open(interactor, _option);
    }

    public void Configure(CharacterSelectionManager manager, CharacterSelectionOption option)
    {
        _manager = manager;
        _option = option;
    }
}
