namespace SmartHome.Core.Contracts;

public interface ISwitchable
{
    bool IsOn { get; }
    void TurnOn();
    void TurnOff();
}
