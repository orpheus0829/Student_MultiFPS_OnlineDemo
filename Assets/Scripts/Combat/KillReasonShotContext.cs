public readonly struct KillReasonShotContext
{
    public WeaponCategory Category { get; }
    public bool IsGrounded { get; }
    public bool IsSliding { get; }
    public bool IsVaulting { get; }
    public bool IsAiming { get; }

    public KillReasonShotContext(WeaponCategory category, bool isGrounded,
        bool isSliding, bool isVaulting, bool isAiming)
    {
        Category = category;
        IsGrounded = isGrounded;
        IsSliding = isSliding;
        IsVaulting = isVaulting;
        IsAiming = isAiming;
    }
}
