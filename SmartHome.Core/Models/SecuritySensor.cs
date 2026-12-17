namespace SmartHome.Core.Models;

public enum SecuritySensorType
{
    WaterLeak,
    VoltageSpike,
    Intrusion
}

public sealed class SecuritySensor : SmartDevice
{
    public SecuritySensor(string name, SecuritySensorType sensorType) : base(name)
    {
        SensorType = sensorType;
    }

    public SecuritySensorType SensorType { get; }
    public bool IsTriggered { get; private set; }

    public void Trigger(string? details = null)
    {
        IsTriggered = true;
        string message = details ?? $"Сработал датчик: {Name}.";
        RaiseStateChanged(nameof(IsTriggered), false, true);
        RaiseEmergencyAlert(SensorType.ToString(), message);
    }

    public void Reset()
    {
        if (!IsTriggered)
        {
            return;
        }

        IsTriggered = false;
        RaiseStateChanged(nameof(IsTriggered), true, false);
    }

    public void RestoreTriggered(bool isTriggered)
    {
        IsTriggered = isTriggered;
    }
}
