using System;

[Flags]
public enum DamageKillReason
{
    None = 0,
    Headshot = 1,
    Airborne = 2,
    Sliding = 4,
    HipFirePrecision = 8
}
