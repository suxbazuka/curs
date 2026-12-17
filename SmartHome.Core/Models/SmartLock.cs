namespace SmartHome.Core.Models;

public sealed class SmartLock : SmartDevice
{
    private bool _isLocked;

    public SmartLock(string name) : base(name)
    {
    }

    public bool IsLocked
    {
        get => _isLocked;
        private set
        {
            if (_isLocked == value)
            {
                return;
            }

            bool oldValue = _isLocked;
            _isLocked = value;
            RaiseStateChanged(nameof(IsLocked), oldValue, value);
        }
    }

    public void Lock() => IsLocked = true;
    public void Unlock() => IsLocked = false;
}
