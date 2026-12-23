using System;

public interface IThrowableEffect
{
    void Launch(ThrowableWeaponDefinitionSO definition, PlayerInfo instigator, UnityEngine.Vector3 velocity);
}
