using SmartHome.Core.Events;

namespace SmartHome.Core.Models;

public abstract class SmartDevice
{
    private string _name = string.Empty;
    private bool _isEnabled;

    protected SmartDevice(string name)
    {
        Name = name;
    }

    public event EventHandler<StateChangedEventArgs>? OnStateChanged;
    public event EventHandler<EmergencyAlertEventArgs>? OnEmergencyAlert;

    public Guid Id { get; private set; } = Guid.NewGuid();

    internal void RestoreId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("ID устройства не может быть пустым.", nameof(id));
        Id = id;
    }

    public string Name
    {
        get => _name;
        private set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Имя устройства не может быть пустым.", nameof(value));
            }

            _name = value.Trim();
        }
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Имя устройства не может быть пустым.", nameof(name));
        }

        string oldName = _name;
        _name = name.Trim();
        if (oldName != _name)
        {
            RaiseStateChanged(nameof(Name), oldName, _name);
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        protected set
        {
            if (_isEnabled == value)
            {
                return;
            }

            bool oldValue = _isEnabled;
            _isEnabled = value;
            RaiseStateChanged(nameof(IsEnabled), oldValue, value);
        }
    }

    public virtual void UpdateTick()
    {
    }

    protected void RaiseStateChanged(string propertyName, object? oldValue, object? newValue)
    {
        OnStateChanged?.Invoke(this, new StateChangedEventArgs(propertyName, oldValue, newValue));
    }

    protected void RaiseEmergencyAlert(string alertType, string message)
    {
        OnEmergencyAlert?.Invoke(this, new EmergencyAlertEventArgs(alertType, message, DateTime.Now));
    }
}
