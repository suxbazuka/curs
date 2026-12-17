namespace SmartHome.Core.Events;

public sealed class StateChangedEventArgs : EventArgs
{
    public StateChangedEventArgs(string propertyName, object? oldValue, object? newValue)
    {
        PropertyName = propertyName;
        OldValue = oldValue;
        NewValue = newValue;
    }

    public string PropertyName { get; }
    public object? OldValue { get; }
    public object? NewValue { get; }
}

public sealed class EmergencyAlertEventArgs : EventArgs
{
    public EmergencyAlertEventArgs(string alertType, string message, DateTime occurredAt)
    {
        AlertType = alertType;
        Message = message;
        OccurredAt = occurredAt;
    }

    public string AlertType { get; }
    public string Message { get; }
    public DateTime OccurredAt { get; }
}
