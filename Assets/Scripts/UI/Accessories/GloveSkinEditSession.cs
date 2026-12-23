using System;

public sealed class GloveSkinEditSession
{
    private readonly AccountDataService _account;
    private string _baseline;
    private string _selectedResourceId;

    public string AccountId { get { return _account.AccountId; } }
    public string SelectedResourceId { get { return _selectedResourceId; } }
    public bool IsDirty { get { return _selectedResourceId != _baseline; } }

    public GloveSkinEditSession(AccountDataService account)
    {
        _account = account ?? throw new ArgumentNullException(nameof(account));
        Revert();
    }

    public void Select(string resourceId)
    {
        _selectedResourceId = GloveSkinDefinitionSO.NormalizeResourceId(resourceId);
    }

    public bool TrySave()
    {
        if (!_account.CanSave || _account.GloveSkinResourceId != _baseline)
        {
            return false;
        }
        if (IsDirty && !_account.SetGloveSkin(_selectedResourceId))
        {
            return false;
        }
        Revert();
        return true;
    }

    public void Revert()
    {
        _baseline = _account.GloveSkinResourceId;
        _selectedResourceId = _baseline;
    }
}
