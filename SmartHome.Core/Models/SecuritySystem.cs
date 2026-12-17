namespace SmartHome.Core.Models;

public sealed class SecuritySystem : SmartDevice
{
    public SecuritySystem(string name) : base(name)
    {
    }

    public bool IsArmed => IsEnabled;

    public void Arm() => IsEnabled = true;
    public void Disarm() => IsEnabled = false;
}
