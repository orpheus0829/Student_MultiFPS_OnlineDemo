using System;
using UnityEngine;

[Serializable]
public sealed class FootstepSoundSet
{
    [SerializeField] private string _displayName;
    [SerializeField, ResourceId(typeof(AudioClip))] private string _walkResourceId;
    [SerializeField, ResourceId(typeof(AudioClip))] private string _sprintResourceId;
    [SerializeField, ResourceId(typeof(AudioClip))] private string _crouchResourceId;

    public string DisplayName => _displayName;

    public string GetResourceId(bool running)
    {
        return running ? _sprintResourceId : _walkResourceId;
    }

    public string GetResourceId(bool running, bool crouching)
    {
        if (crouching && !string.IsNullOrWhiteSpace(_crouchResourceId))
        {
            return _crouchResourceId;
        }
        return GetResourceId(running);
    }
}
